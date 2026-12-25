using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace HsrStudio.Core;

/// <summary>一次 Lua 下发的结果（回执原文 + 解析后的行 + 是否成功）。</summary>
public sealed class LuaRunResult
{
    public bool Ok { get; init; }
    public string Receipt { get; init; } = "";
    public string Reply { get; init; } = "";
    public List<ReceiptLine> Lines { get; init; } = new();
    public string? Error { get; init; }
    public string? Note { get; init; }
}

/// <summary>
/// 非 UI 的 Lua 执行器：生成 bare 脚本 → 写服务端 Lua 目录 → MUIP /windy load → 等回执 → 解析。
/// 旧页面（LuaPageBase）与工作台共用这一套逻辑。
/// </summary>
public sealed class LuaRunner
{
    public LuaConfig Cfg { get; private set; } = new();
    public Action<string>? OnLog { get; set; }
    public Action<string, bool>? OnStatus { get; set; }
    public Action<bool>? OnBusy { get; set; }

    public LuaRunner()
    {
        Cfg = LuaBridge.LoadConfig();
    }

    public void ReloadConfig() => Cfg = LuaBridge.LoadConfig();

    public void SaveConfig(LuaConfig cfg)
    {
        Cfg = cfg;
        LuaBridge.SaveConfig(cfg);
    }

    /// <summary>检查服务端目录是否可用（Config.json + Lua 目录）。</summary>
    public bool EnsureServerDir(out string error)
    {
        error = "";
        string srv = string.IsNullOrWhiteSpace(Cfg.ServerDir) ? LuaBridge.ResolveServerDir() : Cfg.ServerDir;
        if (string.IsNullOrEmpty(srv) || !File.Exists(Path.Combine(srv, "Config.json")))
        {
            error = $"服务端目录不对：找不到 {Path.Combine(srv ?? "", "Config.json")}（在设置里改服务端目录）";
            return false;
        }
        if (!Directory.Exists(LuaBridge.LuaDir(srv)))
        {
            error = $"服务端 Lua 目录不存在：{LuaBridge.LuaDir(srv)}";
            return false;
        }
        return true;
    }

    /// <summary>发送 bare 脚本并等回执。回执里带 error 行时 Ok=false。</summary>
    public async Task<LuaRunResult> SendAsync(string scriptName, string script, string receipt, int timeoutMs = 4000)
    {
        if (!EnsureServerDir(out string dirErr))
        {
            OnLog?.Invoke($"[失败] {dirErr}");
            OnStatus?.Invoke("服务端目录不对", false);
            return new LuaRunResult { Ok = false, Error = dirErr };
        }
        if (!LuaScripts.IsBare(script))
        {
            const string msg = "脚本里含 `--#hoyotoonlua` 引导标记，会被服务端当打包脚本静默跳过";
            OnLog?.Invoke($"[失败] {msg}");
            OnStatus?.Invoke("脚本含引导标记", false);
            return new LuaRunResult { Ok = false, Error = msg };
        }

        var cfg = new LuaConfig
        {
            ServerDir = Cfg.ServerDir,
            MuipUrl = Cfg.MuipUrl,
            Uid = Cfg.Uid,
            Receipt = receipt,
        };

        OnBusy?.Invoke(true);
        try
        {
            await Task.Run(() => LuaBridge.WriteScript(cfg.ServerDir, scriptName, script));
            string reply;
            string? rec;
            bool retried;
            try
            {
                var r = await LuaBridge.LoadAndWaitAsync(cfg, scriptName, timeoutMs);
                reply = r.Reply;
                rec = r.Receipt;
                retried = r.Retried;
            }
            catch (Exception ex)
            {
                string msg = $"MUIP 调用失败：{ex.Message}（服务端起了吗？{cfg.MuipUrl}）";
                OnLog?.Invoke($"$ /windy load {scriptName}\n[失败] {ex.Message}");
                OnStatus?.Invoke("MUIP 调用失败", false);
                return new LuaRunResult { Ok = false, Error = msg, Reply = "" };
            }

            var sb = new StringBuilder();
            sb.Append($"$ /windy load {scriptName}\n");
            sb.Append(string.IsNullOrWhiteSpace(reply) ? "（MUIP 返回空文本）" : reply.Trim());
            sb.Append('\n');
            if (retried) sb.Append("（第一次没回执，已自动重发一次）\n");
            if (rec != null)
            {
                sb.Append($"--- 回执 {LuaBridge.ReceiptPath(receipt)} ---\n");
                sb.Append(rec.TrimEnd());
                OnLog?.Invoke(sb.ToString());
                var lines = LuaReceipt.Parse(rec);
                string? err = LuaReceipt.ErrorOf(lines);
                if (err != null)
                {
                    OnStatus?.Invoke("脚本执行出错", false);
                    return new LuaRunResult { Ok = false, Receipt = rec, Reply = reply, Lines = lines, Error = err };
                }
                OnStatus?.Invoke($"已执行 {scriptName}", true);
                return new LuaRunResult { Ok = true, Receipt = rec, Reply = reply, Lines = lines };
            }

            sb.Append($"--- 等 {timeoutMs / 1000.0:0.#} 秒没收到回执 {LuaBridge.ReceiptPath(receipt)}（游戏没登录/离线、UID 不对，或脚本没被执行）---");
            OnLog?.Invoke(sb.ToString());
            OnStatus?.Invoke("没收到回执", false);
            return new LuaRunResult
            {
                Ok = false,
                Reply = reply,
                Error = "没收到回执：确认游戏已登录、UID 正确、服务端日志里 /windy 有输出。",
            };
        }
        finally
        {
            OnBusy?.Invoke(false);
        }
    }

    /// <summary>生成写入脚本并下发（LuaScripts.Apply）。</summary>
    public Task<LuaRunResult> ApplyAsync(IReadOnlyList<LuaOp> ops, string receipt,
        string scriptName = "studio_wb_apply.lua", int timeoutMs = 6000)
    {
        string script = LuaScripts.Apply(ops, receipt);
        return SendAsync(scriptName, script, receipt, timeoutMs);
    }

    /// <summary>把脚本写进服务端 Lua 目录（不发送），返回完整路径。</summary>
    public async Task<string> GenerateScriptAsync(string scriptName, string script)
    {
        if (!EnsureServerDir(out string dirErr)) throw new InvalidOperationException(dirErr);
        if (!LuaScripts.IsBare(script))
            throw new InvalidOperationException("脚本里含 `--#hoyotoonlua` 引导标记");
        string full = await Task.Run(() => LuaBridge.WriteScript(Cfg.ServerDir, scriptName, script));
        OnLog?.Invoke($"# 已写入 {full}\n{script}");
        return full;
    }

    /// <summary>取回执里第 opIndex 条 set 行（没有返回 null）。</summary>
    public static ReceiptLine? SetLine(LuaRunResult r, int opIndex = 0)
    {
        ReceiptLine? first = null;
        foreach (var line in r.Lines)
        {
            if (line.Kind != "set") continue;
            if (line.Get("op") == opIndex.ToString()) return line;
            first ??= line;
        }
        return first;
    }
}
