using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HsrStudio.Core;

/// <summary>
/// 热更下发用的极简 HTTP/1.1 服务（TcpListener，127.0.0.1:port，单连接一请求一响应 Connection: close）。
/// 根目录是热更目录（含 design\client\Windows\...）；支持单段 Range（206）、HEAD、路径穿越拒绝（403）、
/// 404/416/400/500；请求日志追加到 &lt;root&gt;\requests.log。
/// 不用 HttpListener：后者在非交互进程/无 URL ACL 时会报 "句柄无效"。
/// </summary>
public sealed class HotfixServer : IDisposable
{
    private readonly string _rootFull;
    private readonly string _logPath;
    private readonly object _logGate = new();
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public int Port { get; }
    public string Root { get; }
    public bool Running => _listener != null && _cts != null && !_cts.IsCancellationRequested;

    public HotfixServer(string root, int port)
    {
        Root = root;
        Port = port;
        _rootFull = Path.GetFullPath(root);
        _logPath = Path.Combine(_rootFull, "requests.log");
    }

    public void Start()
    {
        if (Running) return;
        var l = new TcpListener(IPAddress.Loopback, Port);
        try
        {
            l.Start();
        }
        catch (SocketException ex)
        {
            throw new InvalidOperationException($"端口 {Port} 无法监听：{ex.Message}", ex);
        }
        _listener = l;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _loop = Task.Run(() => AcceptLoop(l, token));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _listener = null;
        _cts = null;
    }

    public void Dispose() => Stop();

    private async Task AcceptLoop(TcpListener listener, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false); }
            catch { break; }
            _ = Task.Run(() => Handle(client), token);
        }
    }

    private void Handle(TcpClient client)
    {
        string path = "-", ua = "-", range = "-", method = "-";
        try
        {
            using (client)
            {
                client.ReceiveTimeout = 10000;
                client.SendTimeout = 30000;
                var ns = client.GetStream();
                var head = ReadHead(ns);
                if (head == null)
                {
                    SendStatus(ns, 400, "Bad Request");
                    return;
                }
                var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                var parts = lines[0].Split(' ');
                if (parts.Length < 3)
                {
                    SendStatus(ns, 400, "Bad Request");
                    return;
                }
                method = parts[0].ToUpperInvariant();
                string rawTarget = parts[1];
                for (int i = 1; i < lines.Length; i++)
                {
                    int c = lines[i].IndexOf(':');
                    if (c <= 0) continue;
                    string k = lines[i][..c].Trim().ToLowerInvariant();
                    string v = lines[i][(c + 1)..].Trim();
                    if (k == "user-agent") ua = v;
                    else if (k == "range") range = v;
                }

                // 去掉 query，解 %xx
                int q = rawTarget.IndexOf('?');
                if (q >= 0) rawTarget = rawTarget[..q];
                try { path = Uri.UnescapeDataString(rawTarget); }
                catch { SendStatus(ns, 400, "Bad Request"); return; }

                if (method != "GET" && method != "HEAD")
                {
                    SendStatus(ns, 405, "Method Not Allowed");
                    return;
                }

                string rel = path.TrimStart('/').Replace('/', '\\');
                string full = Path.GetFullPath(Path.Combine(_rootFull, rel));
                if (!full.StartsWith(_rootFull + "\\", StringComparison.OrdinalIgnoreCase) &&
                    !full.Equals(_rootFull, StringComparison.OrdinalIgnoreCase))
                {
                    SendStatus(ns, 403, "Forbidden");
                    return;
                }
                if (!File.Exists(full))
                {
                    SendStatus(ns, 404, "Not Found");
                    return;
                }
                using var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                WriteBody(ns, fs, range, method == "HEAD");
            }
        }
        catch
        {
            try { SendStatus(client.GetStream(), 500, "Internal Server Error"); } catch { }
        }
        finally
        {
            try { client.Close(); } catch { }
            AppendLog($"{DateTime.Now:HH:mm:ss} {method} {path} | UA={Trunc(ua, 80)} | Range={Trunc(range, 60)}");
        }
    }

    /// <summary>读到空行为止，上限 16KB。</summary>
    private static string? ReadHead(NetworkStream ns)
    {
        var buf = new List<byte>(1024);
        var one = new byte[1];
        while (buf.Count < 16384)
        {
            int n;
            try { n = ns.Read(one, 0, 1); } catch { return null; }
            if (n <= 0) return buf.Count == 0 ? null : Encoding.ASCII.GetString(buf.ToArray());
            buf.Add(one[0]);
            int c = buf.Count;
            if (c >= 4 && buf[c - 4] == (byte)'\r' && buf[c - 3] == (byte)'\n' &&
                buf[c - 2] == (byte)'\r' && buf[c - 1] == (byte)'\n')
                return Encoding.ASCII.GetString(buf.ToArray(), 0, c - 4);
        }
        return null;
    }

    private static void SendStatus(NetworkStream ns, int code, string reason)
    {
        byte[] body = Encoding.ASCII.GetBytes($"{code} {reason}\n");
        string head = $"HTTP/1.1 {code} {reason}\r\nContent-Type: text/plain\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        byte[] hb = Encoding.ASCII.GetBytes(head);
        ns.Write(hb, 0, hb.Length);
        ns.Write(body, 0, body.Length);
    }

    private static void WriteBody(NetworkStream ns, FileStream fs, string? range, bool headOnly)
    {
        long total = fs.Length;
        long start = 0, end = total - 1;
        bool partial = false;
        bool badRange = false;
        if (!string.IsNullOrEmpty(range) && range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            string spec = range["bytes=".Length..].Split(',')[0].Trim();
            string[] parts = spec.Split('-');
            if (parts.Length == 2)
            {
                if (parts[0].Length == 0 && long.TryParse(parts[1], out long suffix) && suffix > 0)
                    start = Math.Max(0, total - suffix);
                else if (long.TryParse(parts[0], out long s))
                {
                    start = s;
                    if (parts[1].Length > 0 && long.TryParse(parts[1], out long e))
                        end = Math.Min(e, total - 1);
                }
                else badRange = true;
                partial = true;
            }
            else badRange = true;
        }
        if (total == 0 || start < 0 || start >= total || start > end || badRange)
        {
            string cr = $"bytes */{total}";
            string rh = $"HTTP/1.1 416 Range Not Satisfiable\r\nContent-Range: {cr}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
            byte[] rhb = Encoding.ASCII.GetBytes(rh);
            ns.Write(rhb, 0, rhb.Length);
            return;
        }
        long len = end - start + 1;
        var sb = new StringBuilder();
        sb.Append(partial ? "HTTP/1.1 206 Partial Content\r\n" : "HTTP/1.1 200 OK\r\n");
        sb.Append("Content-Type: application/octet-stream\r\n");
        sb.Append($"Content-Length: {len}\r\n");
        sb.Append("Accept-Ranges: bytes\r\n");
        if (partial) sb.Append($"Content-Range: bytes {start}-{end}/{total}\r\n");
        sb.Append("Connection: close\r\n\r\n");
        byte[] hb = Encoding.ASCII.GetBytes(sb.ToString());
        ns.Write(hb, 0, hb.Length);
        if (headOnly) return;
        fs.Seek(start, SeekOrigin.Begin);
        byte[] buf = new byte[64 * 1024];
        long remain = len;
        while (remain > 0)
        {
            int n = fs.Read(buf, 0, (int)Math.Min(buf.Length, remain));
            if (n <= 0) break;
            ns.Write(buf, 0, n);
            remain -= n;
        }
    }

    private static string Trunc(string s, int n) => s.Length <= n ? s : s[..n];

    private void AppendLog(string line)
    {
        try
        {
            lock (_logGate)
                File.AppendAllText(_logPath, line + "\n", new UTF8Encoding(false));
        }
        catch { }
    }

    /// <summary>读 requests.log 最后 n 行（共享读，文件被占用也能读）。</summary>
    public string ReadLogTail(int n = 40) => ReadLogTail(Root, n);

    public static string ReadLogTail(string root, int n = 40)
    {
        try
        {
            string logPath = Path.Combine(Path.GetFullPath(root), "requests.log");
            if (!File.Exists(logPath)) return "";
            using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            var all = new List<string>();
            string? ln;
            while ((ln = sr.ReadLine()) != null) all.Add(ln);
            int take = Math.Min(n, all.Count);
            return string.Join("\n", all.GetRange(all.Count - take, take));
        }
        catch
        {
            return "";
        }
    }
}
