using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace HsrStudio.Core;

/// <summary>Lua 控制台配置（exe 旁 lua.config.json）。</summary>
public sealed class LuaConfig
{
    public string ServerDir { get; set; } = "";
    public string MuipUrl { get; set; } = LuaBridge.DefaultMuipBase;
    public int Uid { get; set; } = LuaBridge.DefaultUid;
    public string Receipt { get; set; } = LuaBridge.DefaultReceipt;
}

/// <summary>脚本/回执条目（列表显示用）。</summary>
public sealed record LuaFileInfo(string Name, string FullPath, long Size, DateTime Modified);

/// <summary>
/// 客户端 Lua 下发桥：配置文件、服务端 Lua 目录、MUIP 三接口、回执读写。
/// 只负责传输与文件，不生成脚本（见 LuaScripts）。
/// </summary>
public static class LuaBridge
{
    public const string DefaultServerDir = @"D:\01sr\win-x64\server_prod";
    public const string DefaultMuipBase = "http://127.0.0.1:21000";
    public const int DefaultUid = 10001;
    public const string DefaultReceipt = "htl_studio_lua.txt";

    // ---------- 配置 ----------

    public static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "lua.config.json");

    public static LuaConfig LoadConfig()
    {
        var cfg = new LuaConfig { ServerDir = ResolveServerDir() };
        try
        {
            if (File.Exists(ConfigPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(ConfigPath));
                var r = doc.RootElement;
                if (r.TryGetProperty("server_dir", out var p) && p.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.GetString()))
                    cfg.ServerDir = p.GetString()!;
                if (r.TryGetProperty("muip_url", out p) && p.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.GetString()))
                    cfg.MuipUrl = p.GetString()!;
                if (r.TryGetProperty("uid", out p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int u) && u > 0)
                    cfg.Uid = u;
                if (r.TryGetProperty("receipt", out p) && p.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.GetString()))
                    cfg.Receipt = p.GetString()!;
            }
        }
        catch
        {
            // 配置坏了用默认值
        }
        return cfg;
    }

    public static void SaveConfig(LuaConfig cfg)
    {
        try
        {
            string json = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["server_dir"] = cfg.ServerDir,
                ["muip_url"] = cfg.MuipUrl,
                ["uid"] = cfg.Uid,
                ["receipt"] = cfg.Receipt,
            }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json, new UTF8Encoding(false));
        }
        catch
        {
            // 写不了配置不影响使用
        }
    }

    /// <summary>优先读程序旁 hotfix.config.json 的 server_dir，缺省 D:\01sr\win-x64\server_prod。</summary>
    public static string ResolveServerDir()
    {
        try
        {
            string cfg = Path.Combine(AppContext.BaseDirectory, "hotfix.config.json");
            if (File.Exists(cfg))
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(cfg));
                if (doc.RootElement.TryGetProperty("server_dir", out var p) && p.ValueKind == JsonValueKind.String)
                {
                    string? d = p.GetString();
                    if (!string.IsNullOrWhiteSpace(d)) return d!;
                }
            }
        }
        catch
        {
            // 配置读不了就用默认目录
        }
        return DefaultServerDir;
    }

    // ---------- 路径 ----------

    public static string LuaDir(string serverDir) => Path.Combine(serverDir, "Lua");

    /// <summary>客户端回执目录：C:\Users\&lt;user&gt;\AppData\LocalLow\miHoYo\崩坏：星穹铁道。</summary>
    public static string ReceiptDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "AppData", "LocalLow", "miHoYo", "崩坏：星穹铁道");

    public static string ReceiptPath(string receipt) => Path.Combine(ReceiptDir, SafeFileName(receipt));

    public static string SafeFileName(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new ArgumentException("文件名不能为空");
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains('/') || name.Contains('\\') || name.Contains(".."))
            throw new ArgumentException($"文件名不合法：{name}");
        return name;
    }

    /// <summary>脚本名只允许英文、数字、下划线、点、连字符；自动补 .lua。</summary>
    public static string NormalizeScriptName(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new ArgumentException("脚本名不能为空");
        foreach (char c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-' || c == '.'))
                throw new ArgumentException($"脚本名只能用英文、数字、下划线、点、连字符：{name}");
        }
        if (name.StartsWith('.') || name.Contains("..")) throw new ArgumentException($"脚本名不合法：{name}");
        if (!name.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)) name += ".lua";
        return name;
    }

    public static string WriteScript(string serverDir, string name, string content)
    {
        name = NormalizeScriptName(name);
        string luaDir = LuaDir(serverDir);
        if (!Directory.Exists(luaDir)) throw new DirectoryNotFoundException($"服务端 Lua 目录不存在：{luaDir}");
        string full = Path.Combine(luaDir, name);
        File.WriteAllText(full, content, new UTF8Encoding(false));
        return full;
    }

    /// <summary>按相对路径写脚本（允许子目录，如 Auto/default.lua）；越界拒绝。</summary>
    public static string WriteScriptAt(string serverDir, string relName, string content)
    {
        string luaDir = Path.GetFullPath(LuaDir(serverDir));
        string full = Path.GetFullPath(Path.Combine(luaDir, relName.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(luaDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"脚本路径越界：{relName}");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
        return full;
    }
    public static string DeleteScript(string serverDir, string name)
    {
        string luaDir = Path.GetFullPath(LuaDir(serverDir));
        string full = Path.GetFullPath(Path.Combine(luaDir, name.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(luaDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"脚本路径越界：{name}");
        if (File.Exists(full)) File.Delete(full);
        return full;
    }

    public static string ReadScript(string serverDir, string name)
    {
        string luaDir = Path.GetFullPath(LuaDir(serverDir));
        string full = Path.GetFullPath(Path.Combine(luaDir, name.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(luaDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"脚本路径越界：{name}");
        return File.ReadAllText(full, Encoding.UTF8);
    }

    /// <summary>列出服务端 Lua 目录（含子目录）的 .lua 文件。</summary>
    public static List<LuaFileInfo> ListScripts(string serverDir)
    {
        var list = new List<LuaFileInfo>();
        string luaDir = LuaDir(serverDir);
        if (!Directory.Exists(luaDir)) return list;
        foreach (var f in Directory.EnumerateFiles(luaDir, "*.lua", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(luaDir, f).Replace('\\', '/');
            var fi = new FileInfo(f);
            list.Add(new LuaFileInfo(rel, f, fi.Length, fi.LastWriteTime));
        }
        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    // ---------- MUIP ----------

    private static string ReadAdminKey(string serverDir)
    {
        string cfgPath = Path.Combine(serverDir, "Config.json");
        if (!File.Exists(cfgPath)) throw new FileNotFoundException($"找不到服务端配置：{cfgPath}");
        using var doc = JsonDocument.Parse(File.ReadAllBytes(cfgPath));
        if (!doc.RootElement.TryGetProperty("MuipServer", out var ms) || !ms.TryGetProperty("AdminKey", out var k))
            throw new InvalidOperationException("Config.json 里没有 MuipServer.AdminKey");
        string adminKey = k.GetString() ?? "";
        if (adminKey.Length == 0) throw new InvalidOperationException("Config.json 的 MuipServer.AdminKey 为空");
        return adminKey;
    }

    /// <summary>调 MUIP 执行一条服务端命令（如 /windy load x.lua），返回解码后的文本。</summary>
    public static async Task<string> ExecCommandAsync(LuaConfig cfg, string command, CancellationToken ct = default)
    {
        string adminKey = ReadAdminKey(cfg.ServerDir);
        using var http = new HttpClient { BaseAddress = new Uri(cfg.MuipUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(20) };
        var s = await PostAsync(http, "/muip/create_session",
            new Dictionary<string, object?> { ["key_type"] = "admin" }, ct);
        string sessionId = s.GetProperty("data").GetProperty("sessionId").GetString()
            ?? throw new InvalidOperationException("MUIP create_session 没返回 sessionId");
        await PostAsync(http, "/muip/auth_admin",
            new Dictionary<string, object?> { ["session_id"] = sessionId, ["admin_key"] = adminKey }, ct);
        var r = await PostAsync(http, "/muip/exec_cmd",
            new Dictionary<string, object?> { ["SessionId"] = sessionId, ["Command"] = command, ["TargetUid"] = cfg.Uid }, ct);
        string b64 = r.TryGetProperty("data", out var d) && d.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
        return b64.Length == 0 ? "" : Encoding.UTF8.GetString(Convert.FromBase64String(b64));
    }

    private static async Task<JsonElement> PostAsync(HttpClient http, string path, Dictionary<string, object?> body, CancellationToken ct)
    {
        string json = JsonSerializer.Serialize(body);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        HttpResponseMessage resp;
        try
        {
            resp = await http.PostAsync(path, content, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"连不上 MUIP（{http.BaseAddress}）：{ex.Message}（确认 March7thHoney 已启动、端口正确）");
        }
        catch (TaskCanceledException)
        {
            throw new InvalidOperationException($"MUIP {path} 超时（{http.Timeout.TotalSeconds:0} 秒）");
        }
        using (resp)
        {
            string text = await resp.Content.ReadAsStringAsync(ct);
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(text);
            }
            catch (JsonException)
            {
                throw new InvalidOperationException($"MUIP {path} 返回的不是 JSON（HTTP {(int)resp.StatusCode}）");
            }
            using (doc)
            {
                var root = doc.RootElement;
                if (root.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.Number && code.GetInt32() != 0)
                {
                    string msg = root.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
                    throw new InvalidOperationException($"MUIP {path} 失败：code={code.GetInt32()} {msg}");
                }
                if (!resp.IsSuccessStatusCode)
                    throw new InvalidOperationException($"MUIP {path} HTTP {(int)resp.StatusCode}");
                return root.Clone();
            }
        }
    }

    // ---------- 回执 ----------

    public static void DeleteReceipt(string receipt)
    {
        try
        {
            string p = ReceiptPath(receipt);
            if (File.Exists(p)) File.Delete(p);
        }
        catch
        {
            // 删不掉就让等待逻辑读旧内容
        }
    }

    public static string? TryReadReceipt(string receipt)
    {
        try
        {
            string p = ReceiptPath(receipt);
            if (!File.Exists(p)) return null;
            string t = File.ReadAllText(p, Encoding.UTF8);
            return t.Trim().Length == 0 ? null : t;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>等回执文件出现且含 done 行（脚本写完才写文件，出现即完整）。</summary>
    public static async Task<string?> WaitReceiptAsync(string receipt, int timeoutMs = 4000, CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            string? t = TryReadReceipt(receipt);
            if (t != null && LuaReceipt.HasDone(t)) return t;
            await Task.Delay(120, ct);
        }
        string? last = TryReadReceipt(receipt);
        return last != null && LuaReceipt.HasDone(last) ? last : null;
    }

    /// <summary>
    /// 发送脚本并等回执。1 秒内连续 /windy load 时客户端会丢弃中间一次（不回执、不报错），
    /// 所以等不到回执时自动重发一次；回复「未找到目标」说明游戏离线，不重发。
    /// </summary>
    public static async Task<(string Reply, string? Receipt, bool Retried)> LoadAndWaitAsync(
        LuaConfig cfg, string scriptName, int timeoutMs = 4000, CancellationToken ct = default)
    {
        DeleteReceipt(cfg.Receipt);
        string command = "/windy load " + scriptName;
        string reply = (await ExecCommandAsync(cfg, command, ct)).Trim();
        string? rec = await WaitReceiptAsync(cfg.Receipt, timeoutMs, ct);
        if (rec != null) return (reply, rec, false);
        if (reply.Contains("未找到目标", StringComparison.Ordinal)) return (reply, null, false);
        // 回执可能刚好在超时边界写完，重发前再读一次，避免把已成功的回执删掉
        rec = TryReadReceipt(cfg.Receipt);
        if (rec != null && LuaReceipt.HasDone(rec)) return (reply, rec, false);
        DeleteReceipt(cfg.Receipt);
        reply = (await ExecCommandAsync(cfg, command, ct)).Trim();
        rec = await WaitReceiptAsync(cfg.Receipt, timeoutMs, ct);
        return (reply, rec, true);
    }

    // ---------- 回执列表 ----------

    public static List<LuaFileInfo> ListReceipts()
    {
        var list = new List<LuaFileInfo>();
        string dir = ReceiptDir;
        if (!Directory.Exists(dir)) return list;
        foreach (var f in Directory.EnumerateFiles(dir, "htl_*.txt"))
        {
            var fi = new FileInfo(f);
            list.Add(new LuaFileInfo(fi.Name, f, fi.Length, fi.LastWriteTime));
        }
        list.Sort((a, b) => b.Modified.CompareTo(a.Modified));
        return list;
    }

    public static string ReadReceiptFile(string name)
    {
        string p = ReceiptPath(name);
        return File.Exists(p) ? File.ReadAllText(p, Encoding.UTF8) : "";
    }

    public static void DeleteReceiptFile(string name)
    {
        string p = ReceiptPath(name);
        if (File.Exists(p)) File.Delete(p);
    }
}
