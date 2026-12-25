using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace HsrStudio.Core;

/// <summary>
/// 客户端 Lua 技能数值修改（March7thHoney /windy 路线，见 D:\DSH\4\Lua客户端技能数值修改复现指南.md）。
/// 流程：effect_inventory.json 选技能参数 → 生成 bare 脚本写入 server_prod\Lua → MUIP 发 /windy load →
/// 客户端 Lua 改内存里的 AvatarSkillExcelTable.ParamList 并写回执 → 读 persistentDataPath 回执确认。
/// 只改客户端内存，不写盘；重开游戏即还原。
/// </summary>
public static class LuaPatch
{
    public sealed record ParamInfo(int Index, double Value, string Locator)
    {
        public bool Editable => Locator == "row";
        public string ValueText => FormatValue(Value);
    }

    public sealed record LevelInfo(int Level, string Locator, IReadOnlyList<ParamInfo> Params)
    {
        public bool Editable => Locator == "row";
    }

    public sealed record SkillInfo(int Id, string Name, string Cat, int Max, IReadOnlyList<LevelInfo> Levels);

    public sealed record AvatarInfo(int Id, string Zh, string En, string Variant, IReadOnlyList<SkillInfo> Skills)
    {
        public string Label => string.IsNullOrEmpty(Zh) ? $"{Id} {En}" : $"{Id} {Zh} ({En})";
    }

    public const string DefaultInventoryPath = @"D:\DSH\4\diag\inventory\effect_inventory.json";
    public const string DefaultServerDir = @"D:\01sr\win-x64\server_prod";
    public const int DefaultUid = 10001;
    public const string DefaultReceipt = "htl_studio_lua.txt";
    public const string MuipBase = "http://127.0.0.1:21000";

    // ---------- 路径 ----------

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

    public static string LuaDir(string serverDir) => Path.Combine(serverDir, "Lua");

    /// <summary>客户端回执目录：C:\Users\&lt;user&gt;\AppData\LocalLow\miHoYo\崩坏：星穹铁道\&lt;receipt&gt;。</summary>
    public static string ReceiptPath(string receipt) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "AppData", "LocalLow", "miHoYo", "崩坏：星穹铁道", receipt);

    // ---------- 数值格式 ----------

    /// <summary>按 float 的短格式输出（0.3600000003352761 → 0.36，9.0 → 9），与游戏里 FixPoint 的原始十进制一致。</summary>
    public static string FormatValue(double v) => ((float)v).ToString("G", CultureInfo.InvariantCulture);

    // ---------- 清单（effect_inventory.json） ----------

    public static IReadOnlyList<AvatarInfo> LoadInventory(string path)
    {
        using var fs = File.OpenRead(path);
        using var doc = JsonDocument.Parse(fs);
        var list = new List<AvatarInfo>();
        foreach (var a in doc.RootElement.GetProperty("avatars").EnumerateArray())
        {
            var skills = new List<SkillInfo>();
            foreach (var s in a.GetProperty("skills").EnumerateArray())
            {
                var levels = new List<LevelInfo>();
                foreach (var lv in s.GetProperty("levels").EnumerateArray())
                {
                    var pars = new List<ParamInfo>();
                    foreach (var p in lv.GetProperty("params").EnumerateArray())
                    {
                        pars.Add(new ParamInfo(
                            p.GetProperty("index").GetInt32(),
                            p.GetProperty("value").GetDouble(),
                            p.TryGetProperty("locator", out var pl) ? pl.GetString() ?? "" : ""));
                    }
                    levels.Add(new LevelInfo(
                        lv.GetProperty("level").GetInt32(),
                        lv.TryGetProperty("locator", out var ll) ? ll.GetString() ?? "" : "",
                        pars));
                }
                skills.Add(new SkillInfo(
                    s.GetProperty("id").GetInt32(),
                    s.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "",
                    s.TryGetProperty("cat", out var ct) ? ct.GetString() ?? "" : "",
                    s.TryGetProperty("max", out var mx) ? mx.GetInt32() : 15,
                    levels));
            }
            list.Add(new AvatarInfo(
                a.GetProperty("id").GetInt32(),
                a.TryGetProperty("zh", out var zh) ? zh.GetString() ?? "" : "",
                a.TryGetProperty("en", out var en) ? en.GetString() ?? "" : "",
                a.TryGetProperty("variant", out var vr) ? vr.GetString() ?? "" : "",
                skills));
        }
        return list;
    }

    // ---------- 脚本模板（照抄复现指南 T1 / T3，只替换参数） ----------

    private const string T1Template = """
-- bare 脚本：全文不要出现 hoyotoonlua 引导头（含它会被服务端打包器当启动脚本，__booted 后静默跳过、不回执）；原样下发。
-- 用法：/windy load __NAME__
-- 生成：HSR Studio · Lua 技能数值（改客户端内存里的 AvatarSkillExcelTable.ParamList；不写盘，重开游戏即还原）
local SKILL_ID    = __SKILL_ID__   -- 技能 ID（来自 effect_inventory）
local PARAM_INDEX = __PARAM_INDEX__        -- ParamList 下标，0 对应文案 #1
local NEW_VALUE   = "__NEW_VALUE__"      -- 字符串，交给 FixPoint.Parse
local LEVELS      = __LEVELS__    -- "all" 或单个数字（如 1）
local RECEIPT     = "__RECEIPT__"

local T  = CS.RPG.GameCore.AvatarSkillExcelTable
local fp = CS.RPG.GameCore.FixPoint.Parse(NEW_VALUE)
local L  = {}
local changed = 0

local function get_levels()
    if LEVELS ~= "all" then return { LEVELS } end
    local first = T.GetData(SKILL_ID, 1)
    local maxLv = 15
    if first ~= nil then
        local m = tonumber(tostring(first.MaxLevel))
        if m ~= nil and m > 0 then maxLv = m end
    end
    local t = {}
    for lv = 1, maxLv do t[#t + 1] = lv end
    return t
end

for _, lv in ipairs(get_levels()) do
    local row = T.GetData(SKILL_ID, lv)        -- 点号！取正式行
    if row == nil then
        L[#L + 1] = string.format("Lv%d row=nil", lv)
    else
        local before = tostring(row.ParamList[PARAM_INDEX])
        local ok, err = pcall(function()
            row.ParamList[PARAM_INDEX] = fp
        end)
        local row2 = T.GetData(SKILL_ID, lv)   -- 重新取正式行确认持久生效
        local after = row2 and tostring(row2.ParamList[PARAM_INDEX]) or "nil"
        if ok then changed = changed + 1 end
        L[#L + 1] = string.format(
            "Lv%d ok=%s before=%s after=%s%s",
            lv, tostring(ok), before, after,
            ok and "" or (" err=" .. tostring(err)))
    end
end

L[#L + 1] = "changed=" .. tostring(changed)
local path = CS.UnityEngine.Application.persistentDataPath .. "/" .. RECEIPT
local okw, ew = pcall(function()
    CS.System.IO.File.WriteAllText(path, table.concat(L, "\n") .. "\n")
end)
if not okw then
    pcall(function() HTL.log("[patch] receipt write failed: " .. tostring(ew)) end)
end
""";

    private const string T3Template = """
-- bare：只读诊断，不改任何值；用法 /windy load __NAME__
local SKILL_ID = __SKILL_ID__
local LEVELS   = __LEVELS__
local RECEIPT  = "__RECEIPT__"

local OUT = {}
local function add(s) OUT[#OUT + 1] = s end
add("HoyoToonLua=" .. tostring(_G.HoyoToonLua ~= nil) ..
    " booted=" .. tostring(_G.HoyoToonLua and _G.HoyoToonLua.__booted))

local T = CS.RPG.GameCore.AvatarSkillExcelTable
for _, lv in ipairs(LEVELS) do
    local row = T.GetData(SKILL_ID, lv)
    if row == nil then
        add(string.format("skill=%d Lv%d row=nil", SKILL_ID, lv))
    else
        local pl = row.ParamList
        local len = tonumber(tostring(pl.Length)) or 0
        add(string.format("skill=%d Lv%d Level=%s MaxLevel=%s ParamLen=%d",
            SKILL_ID, lv, tostring(row.Level), tostring(row.MaxLevel), len))
        for i = 0, len - 1 do
            add(string.format("  p%d=%s", i, tostring(pl[i])))
        end
        local row2 = T.GetData(SKILL_ID, lv)
        add("  sameRow=" .. tostring(row2 == row))
    end
end

local path = CS.UnityEngine.Application.persistentDataPath .. "/" .. RECEIPT
pcall(function()
    CS.System.IO.File.WriteAllText(path, table.concat(OUT, "\n") .. "\n")
end)
""";

    /// <summary>T1：改单个技能参数（level=null 表示全部等级）。</summary>
    public static string BuildPatchScript(string scriptName, string receipt, int skillId, int paramIndex, string newValue, int? level)
    {
        string levels = level.HasValue ? level.Value.ToString(CultureInfo.InvariantCulture) : "\"all\"";
        return T1Template
            .Replace("__NAME__", scriptName)
            .Replace("__SKILL_ID__", skillId.ToString(CultureInfo.InvariantCulture))
            .Replace("__PARAM_INDEX__", paramIndex.ToString(CultureInfo.InvariantCulture))
            .Replace("__NEW_VALUE__", EscapeLua(newValue))
            .Replace("__LEVELS__", levels)
            .Replace("__RECEIPT__", EscapeLua(receipt));
    }

    private const string T4Template = """
-- bare：还原；用法 /windy load __NAME__
-- 生成：HSR Studio · Lua 技能数值（按原值逐等级还原客户端内存里的 AvatarSkillExcelTable.ParamList）
local RESTORE = {
__ENTRIES__
}
local RECEIPT = "__RECEIPT__"

local T = CS.RPG.GameCore.AvatarSkillExcelTable
local L = {}
local restored = 0
for _, r in ipairs(RESTORE) do
    local fp = CS.RPG.GameCore.FixPoint.Parse(r.value)
    local lvs = {}
    if r.level == "all" then
        local first = T.GetData(r.skillId, 1)
        local maxLv = 15
        if first ~= nil then
            local m = tonumber(tostring(first.MaxLevel))
            if m ~= nil and m > 0 then maxLv = m end
        end
        for lv = 1, maxLv do lvs[#lvs + 1] = lv end
    else
        lvs[1] = r.level
    end
    for _, lv in ipairs(lvs) do
        local row = T.GetData(r.skillId, lv)
        if row ~= nil then
            local ok = pcall(function() row.ParamList[r.param] = fp end)
            local row2 = T.GetData(r.skillId, lv)
            local after = row2 and tostring(row2.ParamList[r.param]) or "nil"
            if ok then restored = restored + 1 end
            L[#L + 1] = string.format("skill=%d Lv%d p%d ok=%s after=%s",
                r.skillId, lv, r.param, tostring(ok), after)
        else
            L[#L + 1] = string.format("skill=%d Lv%d row=nil", r.skillId, lv)
        end
    end
end
L[#L + 1] = "restored=" .. tostring(restored)
local path = CS.UnityEngine.Application.persistentDataPath .. "/" .. RECEIPT
pcall(function()
    CS.System.IO.File.WriteAllText(path, table.concat(L, "\n") .. "\n")
end)
""";

    /// <summary>T4：按 (等级, 原值) 列表逐条还原（"all" 用单值，逐等级用每级原值）。</summary>
    public static string BuildRestoreScript(string scriptName, string receipt, int skillId, int paramIndex,
        IReadOnlyList<(int Level, string Value)> entries)
    {
        var sb = new StringBuilder();
        foreach (var (level, value) in entries)
        {
            sb.Append("    { skillId = ").Append(skillId.ToString(CultureInfo.InvariantCulture))
              .Append(", level = ").Append(level.ToString(CultureInfo.InvariantCulture))
              .Append(", param = ").Append(paramIndex.ToString(CultureInfo.InvariantCulture))
              .Append(", value = \"").Append(EscapeLua(value)).AppendLine("\" },");
        }
        return T4Template
            .Replace("__NAME__", scriptName)
            .Replace("__ENTRIES__", sb.ToString().TrimEnd('\r', '\n'))
            .Replace("__RECEIPT__", EscapeLua(receipt));
    }

    /// <summary>T3：只读探针（不改值）。</summary>
    public static string BuildProbeScript(string scriptName, string receipt, int skillId, IReadOnlyList<int> levels)
    {
        string lv = "{" + string.Join(", ", levels.Select(x => x.ToString(CultureInfo.InvariantCulture))) + "}";
        return T3Template
            .Replace("__NAME__", scriptName)
            .Replace("__SKILL_ID__", skillId.ToString(CultureInfo.InvariantCulture))
            .Replace("__LEVELS__", lv)
            .Replace("__RECEIPT__", EscapeLua(receipt));
    }

    private static string EscapeLua(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "");

    // ---------- 写脚本 ----------

    /// <summary>脚本名只允许英文、数字、下划线、点、连字符；自动补 .lua；写进 serverDir\Lua。</summary>
    public static string NormalizeScriptName(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new ArgumentException("脚本名不能为空");
        foreach (char c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-' || c == '.'))
                throw new ArgumentException($"脚本名只能用英文、数字、下划线、点、连字符：{name}");
        }
        if (!name.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)) name += ".lua";
        return name;
    }

    public static string WriteScript(string serverDir, string name, string content)
    {
        string luaDir = LuaDir(serverDir);
        if (!Directory.Exists(luaDir)) throw new DirectoryNotFoundException($"服务端 Lua 目录不存在：{luaDir}");
        string full = Path.Combine(luaDir, name);
        File.WriteAllText(full, content, new UTF8Encoding(false));
        return full;
    }

    // ---------- MUIP ----------

    /// <summary>调 MUIP 执行一条服务端命令（如 /windy load x.lua），返回解码后的文本。</summary>
    public static async Task<string> ExecCommandAsync(string serverDir, int uid, string command, CancellationToken ct = default)
    {
        string cfgPath = Path.Combine(serverDir, "Config.json");
        if (!File.Exists(cfgPath)) throw new FileNotFoundException($"找不到服务端配置：{cfgPath}");
        string adminKey;
        using (var doc = JsonDocument.Parse(File.ReadAllBytes(cfgPath)))
        {
            adminKey = doc.RootElement.GetProperty("MuipServer").GetProperty("AdminKey").GetString() ?? "";
        }
        if (adminKey.Length == 0) throw new InvalidOperationException("Config.json 的 MuipServer.AdminKey 为空");

        using var http = new HttpClient { BaseAddress = new Uri(MuipBase), Timeout = TimeSpan.FromSeconds(15) };
        var s = await PostAsync(http, "/muip/create_session",
            new Dictionary<string, object?> { ["key_type"] = "admin" }, ct);
        string sessionId = s.GetProperty("data").GetProperty("sessionId").GetString()
            ?? throw new InvalidOperationException("MUIP create_session 没返回 sessionId");
        await PostAsync(http, "/muip/auth_admin",
            new Dictionary<string, object?> { ["session_id"] = sessionId, ["admin_key"] = adminKey }, ct);
        var r = await PostAsync(http, "/muip/exec_cmd",
            new Dictionary<string, object?> { ["SessionId"] = sessionId, ["Command"] = command, ["TargetUid"] = uid }, ct);
        string b64 = r.TryGetProperty("data", out var d) && d.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
        return b64.Length == 0 ? "" : Encoding.UTF8.GetString(Convert.FromBase64String(b64));
    }

    private static async Task<JsonElement> PostAsync(HttpClient http, string path, Dictionary<string, object?> body, CancellationToken ct)
    {
        string json = JsonSerializer.Serialize(body);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var resp = await http.PostAsync(path, content, ct);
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

    public static async Task<string?> WaitReceiptAsync(string receipt, int timeoutMs = 4000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            string? t = TryReadReceipt(receipt);
            if (t != null) return t;
            await Task.Delay(150);
        }
        return TryReadReceipt(receipt);
    }

    /// <summary>
    /// 发送脚本并等回执。1 秒内连续 /windy load 时客户端会丢弃中间一次（不回执、不报错），
    /// 所以等不到回执时自动重发一次。
    /// </summary>
    public static async Task<(string Reply, string? Receipt, bool Retried)> LoadAndWaitAsync(
        string serverDir, int uid, string scriptName, string receipt, int timeoutMs = 3500, CancellationToken ct = default)
    {
        string command = "/windy load " + scriptName;
        string reply = (await ExecCommandAsync(serverDir, uid, command, ct)).Trim();
        string? rec = await WaitReceiptAsync(receipt, timeoutMs);
        if (rec != null) return (reply, rec, false);
        reply = (await ExecCommandAsync(serverDir, uid, command, ct)).Trim();
        rec = await WaitReceiptAsync(receipt, timeoutMs);
        return (reply, rec, true);
    }
}
