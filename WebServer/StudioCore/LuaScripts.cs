using System.Globalization;
using System.Text;

namespace HsrStudio.Core;

/// <summary>一条 Lua 侧写入操作（生成到脚本 ops 表里）。</summary>
public sealed class LuaOp
{
    /// <summary>表名，如 AvatarSkillExcelTable。</summary>
    public string Table { get; set; } = "";
    /// <summary>行主键（SkillID / PointID / RankID / AvatarID / ID …）。</summary>
    public long Id { get; set; }
    /// <summary>技能等级；null 表示全部等级（仅 GetData 表）。</summary>
    public int? Level { get; set; }
    /// <summary>字段名；ParamList 走 Index。</summary>
    public string Field { get; set; } = "";
    /// <summary>ParamList 下标（0 起）。</summary>
    public int? Index { get; set; }
    /// <summary>附加键字段（如 Promotion / Rank / Level）。</summary>
    public string? KeyField { get; set; }
    public int? KeyValue { get; set; }
    /// <summary>新值（十进制字符串）。</summary>
    public string Value { get; set; } = "";
    /// <summary>给人看的说明。</summary>
    public string Label { get; set; } = "";
}

/// <summary>
/// 生成下发到客户端的 bare Lua 脚本（探针 / 目录 / 写入 / 还原 / 复位）。
/// 脚本只改客户端内存里的 Excel 表实例，不写盘；结果写回执文件。
/// 注意：脚本全文不能出现 hoyotoonlua 引导标记，否则服务端会按打包脚本处理，__booted 后静默跳过。
/// </summary>
public static class LuaScripts
{
    private const string Marker = "--#hoyotoon" + "lua"; // 服务端打包脚本引导标记，bare 脚本不得含此字面量

    /// <summary>脚本全文不得含引导标记（防呆自检）。</summary>
    public static bool IsBare(string script)
        => script.IndexOf(Marker, StringComparison.OrdinalIgnoreCase) < 0;

    // ---------- 公共 Lua 头 ----------

    private static string Header(string receipt) => $$"""
-- HSR Studio Lua 脚本（bare：直接 /windy load 原样下发，不要加引导头）
-- 回执：{{receipt}}
local RECEIPT = "{{EscapeLua(receipt)}}"
local OUT = {}
local function esc(s)
    s = tostring(s)
    s = string.gsub(s, "\\", "\\\\")
    s = string.gsub(s, "\t", "\\t")
    s = string.gsub(s, "\n", "\\n")
    s = string.gsub(s, "\r", "")
    return s
end
local function add(line) OUT[#OUT + 1] = line end
local function kv(k, v) return k .. "=" .. esc(v) end
local function flush()
    local path = CS.UnityEngine.Application.persistentDataPath .. "/" .. RECEIPT
    local ok, err = pcall(function() CS.System.IO.File.WriteAllText(path, table.concat(OUT, "\n") .. "\n") end)
    if not ok then print("[studio] 写回执失败: " .. tostring(err)) end
end
local function safeGet(obj, name)
    if obj == nil then return nil end
    local ok, v = pcall(function() return obj[name] end)
    if ok then return v end
    return nil
end
local function safeGetAny(obj, names)
    for _, n in ipairs(names) do
        local v = safeGet(obj, n)
        if v ~= nil then return v, n end
    end
    return nil, nil
end
local function desc(v)
    if v == nil then return "nil" end
    local ok, s = pcall(function() return tostring(v) end)
    if ok then return s end
    return "?"
end
local function scalar(v)
    if v == nil then return "" end
    local s = desc(v)
    local m = string.match(s, "^(.-):")
    if m ~= nil then return (string.gsub(m, "^%s+", "")) end
    return s
end
local function numOf(v)
    if v == nil then return nil end
    local ok, n = pcall(function() return tonumber(tostring(v)) end)
    if ok then return n end
    return nil
end
local function fmtVal(v)
    if v == nil then return "" end
    local t = type(v)
    if t == "number" or t == "boolean" then return tostring(v) end
    if t == "string" then return v end
    -- 数组（FixPoint[] / int[] / uint[]）：Length 可读，0 基，越界抛错
    local okL, len = pcall(function() return tonumber(tostring(v.Length)) end)
    if okL and len ~= nil then
        if len == 0 then return "" end
        local parts = {}
        for i = 0, len - 1 do
            local okE, e = pcall(function() return v[i] end)
            if okE and e ~= nil then parts[#parts + 1] = scalar(e) else parts[#parts + 1] = "" end
        end
        return table.concat(parts, "|")
    end
    -- 字典（Dictionary<uint,uint> 等）：pairs 可枚举则输出 k:v|k:v
    local okP, s = pcall(function()
        local parts = {}
        for k, val in pairs(v) do parts[#parts + 1] = tostring(k) .. ":" .. scalar(val) end
        if #parts == 0 then return "" end
        table.sort(parts)
        return table.concat(parts, "|")
    end)
    if okP and s ~= nil and s ~= "" then return s end
    return scalar(v)
end
-- 文本字段（TextID(hash=N) / 枚举）：在 TextmapExcelTable 里查中文，查不到保留原串
local TEXT_FIELDS = { AvatarName = true, AvatarFullName = true, SkillName = true, SkillDesc = true, Desc = true, Name = true, EquipmentName = true }
local textCache = nil
local function textOf(row, field)
    local v = safeGet(row, field)
    if v == nil then return nil end
    local raw = tostring(v)
    if not TEXT_FIELDS[field] then return v end
    if string.find(raw, "TextID", 1, true) == nil then return v end
    if textCache == nil then textCache = {} end
    local cached = textCache[raw]
    if cached ~= nil then return cached end
    -- TextID userdata 直接交给 TextmapExcelTable.GetData(v)，返回行读 .Text
    local okG, trow = pcall(function() return CS.RPG.GameCore.TextmapExcelTable.GetData(v) end)
    if okG and trow ~= nil then
        local okT, txt = pcall(function() return trow.Text end)
        if okT and txt ~= nil then
            textCache[raw] = tostring(txt)
            return textCache[raw]
        end
    end
    return v
end
local function toValue(v)
    local okF, fp = pcall(function() return CS.RPG.GameCore.FixPoint.Parse(tostring(v)) end)
    if okF and fp ~= nil then return fp end
    local n = tonumber(v)
    if n ~= nil then return n end
    return tostring(v)
end
local function assignField(row, field, val)
    local cur = safeGet(row, field)
    local n = tonumber(val)
    local okF, fp = pcall(function() return CS.RPG.GameCore.FixPoint.Parse(tostring(val)) end)
    if not okF then fp = nil end
    local order = {}
    if type(cur) == "number" then
        if n ~= nil then order[#order + 1] = n end
        if fp ~= nil then order[#order + 1] = fp end
    else
        if fp ~= nil then order[#order + 1] = fp end
        if n ~= nil then order[#order + 1] = n end
    end
    order[#order + 1] = tostring(val)
    for _, a in ipairs(order) do
        if pcall(function() row[field] = a end) then return true end
    end
    return false
end
local function getTable(name)
    local T = nil
    pcall(function() T = CS.RPG.GameCore[name] end)
    return T
end
-- 遍历表的所有行（GetEnumerator 优先，退回 pairs(.All)/pairs(.Data)）；fn(row, key) 返回 true 停止
local function eachRow(T, fn)
    local seen = 0
    local stopped = false
    local e = nil
    pcall(function() e = T:GetEnumerator() end)
    if e ~= nil then
        local guard = 0
        while guard < 400000 do
            guard = guard + 1
            local okM, more = pcall(function() return e:MoveNext() end)
            if (not okM) or (not more) then break end
            local row = nil
            pcall(function() row = e.Current end)
            if row ~= nil then
                seen = seen + 1
                if fn(row) == true then stopped = true; break end
            end
        end
    end
    if seen == 0 then
        for _, key in ipairs({ "All", "Data" }) do
            local container = safeGet(T, key)
            if container ~= nil then
                local okP = pcall(function()
                    for k, v in pairs(container) do
                        if v ~= nil then
                            seen = seen + 1
                            if fn(v, k) == true then stopped = true; break end
                        end
                    end
                end)
                if okP and seen > 0 then break end
            end
        end
    end
    return seen, stopped
end
""";

    /// <summary>公共 Lua 头（esc/add/flush/safeGet/fmtVal/textOf/...），供其他脚本生成器复用。</summary>
    public static string CommonHeader(string receipt) => Header(receipt);

    // ---------- 探针 ----------

    public static string Probe()
    {
        var sb = new StringBuilder();
        sb.AppendLine(Header(LuaSchema.ProbeReceipt));
        sb.AppendLine();
        sb.AppendLine("-- 探测：表存在性 / 行数 / 候选字段 / 关键全局");
        sb.AppendLine("local CANDIDATES = {");
        foreach (var c in LuaSchema.Candidates)
        {
            sb.Append("  { t = \"").Append(EscapeLua(c.Table)).Append("\", f = { ");
            sb.Append(string.Join(", ", c.Fields.Select(f => "\"" + EscapeLua(f) + "\"")));
            sb.AppendLine(" } },");
        }
        sb.AppendLine("}");
        sb.AppendLine("""
add("env\tfixpoint=" .. tostring(pcall(function() return CS.RPG.GameCore.FixPoint.Parse("1") end)))
add("env\tpersistentDataPath=" .. esc(CS.UnityEngine.Application.persistentDataPath))
add("env\thtl=" .. tostring(_G.HoyoToonLua ~= nil) .. "\tbooted=" .. tostring(_G.HoyoToonLua ~= nil and _G.HoyoToonLua.__booted))
local ID_FIELDS = { "ID", "Id", "SkillID", "SkillId", "PointID", "PointId", "RankID", "RankId", "AvatarID", "AvatarId", "EquipmentID", "LightConeID" }
for _, c in ipairs(CANDIDATES) do
    local T = getTable(c.t)
    if T == nil then
        add("table\tname=" .. esc(c.t) .. "\texists=0")
    else
        local hasGetData, hasEnum = false, false
        pcall(function() hasGetData = type(T.GetData) == "function" end)
        pcall(function() hasEnum = type(T.GetEnumerator) == "function" end)
        if (not hasGetData) and (not hasEnum) then
            -- xLua 对未知类型返回惰性包装表：GetData/GetEnumerator 是类型表不是函数
            add("table\tname=" .. esc(c.t) .. "\texists=0\tkind=none\tcount=0\tfields=\tmissing=\tid=\tnote=客户端无此类型（惰性包装）")
        else
            local kind = hasGetData and "GetData" or "GetEnumerator"
            local first = nil
            local count = 0
            if hasEnum then
                local okE, e = pcall(function() return T:GetEnumerator() end)
                if okE and e ~= nil then
                    local guard = 0
                    while guard < 400000 do
                        guard = guard + 1
                        local okM, more = pcall(function() return e:MoveNext() end)
                        if (not okM) or (not more) then break end
                        local row = nil
                        pcall(function() row = e.Current end)
                        if row ~= nil then
                            count = count + 1
                            if first == nil then first = row end
                        end
                    end
                end
            end
            if first == nil and hasGetData then
                pcall(function() first = T.GetData(1, 1) end)
                if first == nil then pcall(function() first = T.GetData(1) end) end
            end
            local found, missing = {}, {}
            for _, f in ipairs(c.f) do
                if safeGet(first, f) ~= nil then found[#found + 1] = f else missing[#missing + 1] = f end
            end
            local idv = ""
            local idv0 = safeGetAny(first, ID_FIELDS)
            if idv0 ~= nil then idv = scalar(idv0) end
            add("table\tname=" .. esc(c.t) .. "\texists=1\tkind=" .. kind .. "\tcount=" .. tostring(count)
                .. "\tfields=" .. esc(table.concat(found, ",")) .. "\tmissing=" .. esc(table.concat(missing, ","))
                .. "\tid=" .. esc(idv))
        end
    end
end
add("done\tcount=" .. tostring(#OUT))
flush()
""");
        return sb.ToString();
    }

    // ---------- 目录 ----------

    /// <summary>生成目录脚本：按探测到的可达表与字段导出全部行。</summary>
    public static string Catalog(LuaProbeResult probe, int maxRowsPerTable = 200000)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Header(LuaSchema.CatalogReceipt));
        sb.AppendLine();
        sb.AppendLine("-- 导出：把探测到的可达表逐行写进回执（只读）");
        sb.AppendLine("local MAX_ROWS = " + maxRowsPerTable.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("local TABLES = {");
        foreach (var t in probe.Tables)
        {
            if (!t.Exists || t.Count <= 0) continue;
            if (t.Table == "TextMapExcelTable") continue; // 文本表太大，不进目录
            if (t.Fields.Count == 0) continue;
            sb.Append("  { t = \"").Append(EscapeLua(t.Table)).Append("\", f = { ");
            sb.Append(string.Join(", ", t.Fields.Select(f => "\"" + EscapeLua(f) + "\"")));
            sb.AppendLine(" } },");
        }
        sb.AppendLine("}");
        sb.AppendLine("""
local total = 0
for _, c in ipairs(TABLES) do
    local T = getTable(c.t)
    if T ~= nil then
        local rows = 0
        local seen = 0
        eachRow(T, function(row)
            if rows >= MAX_ROWS then return true end
            rows = rows + 1
            seen = seen + 1
            local parts = { "row", "T=" .. esc(c.t) }
            for _, f in ipairs(c.f) do
                local v = safeGet(row, f)
                if v ~= nil then
                    if TEXT_FIELDS[f] then v = textOf(row, f) end
                    parts[#parts + 1] = "f." .. f .. "=" .. esc(fmtVal(v))
                end
            end
            add(table.concat(parts, "\t"))
            if rows >= MAX_ROWS then return true end
            return false
        end)
        total = total + rows
        add("table\tname=" .. esc(c.t) .. "\trows=" .. tostring(rows))
    end
end
add("done\tcount=" .. tostring(total))
flush()
""");
        return sb.ToString();
    }

    // ---------- 写入 ----------

    /// <summary>生成写入脚本：按 ops 表逐条写并读回验证。</summary>
    public static string Apply(IReadOnlyList<LuaOp> ops, string receipt)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Header(receipt));
        sb.AppendLine();
        sb.AppendLine("-- 写入：改客户端内存表并读回验证");
        sb.AppendLine("local ID_FIELDS = { \"ID\", \"Id\", \"SkillID\", \"SkillId\", \"PointID\", \"PointId\", \"RankID\", \"RankId\", \"AvatarID\", \"AvatarId\", \"EquipmentID\", \"LightConeID\", \"Key\" }");
        sb.AppendLine("local OPS = {");
        for (int i = 0; i < ops.Count; i++)
        {
            var o = ops[i];
            sb.Append("  { t = \"").Append(EscapeLua(o.Table)).Append("\", id = ").Append(o.Id.ToString(CultureInfo.InvariantCulture));
            if (o.Level.HasValue) sb.Append(", lv = ").Append(o.Level.Value.ToString(CultureInfo.InvariantCulture));
            else sb.Append(", lv = \"all\"");
            if (!string.IsNullOrEmpty(o.Field)) sb.Append(", field = \"").Append(EscapeLua(o.Field)).Append("\"");
            if (o.Index.HasValue) sb.Append(", idx = ").Append(o.Index.Value.ToString(CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(o.KeyField)) sb.Append(", key = \"").Append(EscapeLua(o.KeyField!)).Append("\"");
            if (o.KeyValue.HasValue) sb.Append(", keyval = ").Append(o.KeyValue.Value.ToString(CultureInfo.InvariantCulture));
            sb.Append(", val = \"").Append(EscapeLua(o.Value)).Append("\"");
            sb.Append(", label = \"").Append(EscapeLua(o.Label)).Append("\"");
            sb.AppendLine(" },");
        }
        sb.AppendLine("}");
        sb.AppendLine("""
local changed = 0
local function writeArray(row, field, idx, valStr)
    local arr = safeGet(row, field)
    if arr == nil then return false, "无 " .. tostring(field), "无 " .. tostring(field) end
    local before = fmtVal(arr[idx])
    local fp = nil
    local okF, f = pcall(function() return CS.RPG.GameCore.FixPoint.Parse(valStr) end)
    if okF then fp = f end
    local n = tonumber(valStr)
    local ok, after = false, before
    if fp ~= nil then
        ok = pcall(function() arr[idx] = fp end)
        if ok then after = fmtVal(arr[idx]) end
    end
    if (not ok) and n ~= nil then
        ok = pcall(function() arr[idx] = n end)
        if ok then after = fmtVal(arr[idx]) end
    end
    if not ok then
        ok = pcall(function() arr[idx] = valStr end)
        if ok then after = fmtVal(arr[idx]) end
    end
    return ok, before, after
end
local function applyRow(row, op, lvLabel)
    local ok, before, after
    if op.idx ~= nil then
        ok, before, after = writeArray(row, op.field, op.idx, op.val)
    else
        before = fmtVal(safeGet(row, op.field))
        ok = assignField(row, op.field, op.val)
        after = fmtVal(safeGet(row, op.field))
    end
    local okS = ok and (after == scalar(tostring(op.val)) or after == tostring(op.val) or after ~= before)
    if okS then changed = changed + 1 end
    add("set\top=" .. tostring(op.i) .. "\tt=" .. esc(op.t) .. "\tid=" .. tostring(op.id)
        .. "\tlv=" .. esc(lvLabel) .. "\tfield=" .. esc(op.field) .. "\tidx=" .. tostring(op.idx or "")
        .. "\told=" .. esc(before) .. "\tafter=" .. esc(after) .. "\tok=" .. tostring(okS)
        .. "\tlabel=" .. esc(op.label))
end
-- 取正式行：GetData 优先（两键表先 keyval，再 lv，再单键）；无 GetData 返回 nil 交给枚举兜底
local function fetchRow(T, op, lvOverride)
    if type(safeGet(T, "GetData")) ~= "function" then return nil end
    local row = nil
    local lv = lvOverride
    if lv == nil then lv = op.lv end
    if op.key ~= nil and op.keyval ~= nil then
        pcall(function() row = T.GetData(op.id, op.keyval) end)
    elseif lv ~= nil and lv ~= "all" then
        pcall(function() row = T.GetData(op.id, lv) end)
    else
        pcall(function() row = T.GetData(op.id) end)
    end
    return row
end
local function readBack(T, op, lvOverride)
    local row = fetchRow(T, op, lvOverride)
    if row == nil then return nil end
    if op.idx ~= nil then
        local arr = safeGet(row, op.field)
        if arr == nil then return nil end
        return fmtVal(arr[op.idx])
    end
    return fmtVal(safeGet(row, op.field))
end
local function patchAfter(escVal)
    local n = #OUT
    OUT[n] = string.gsub(OUT[n], "\tafter=[^\t]*", "\tafter=" .. escVal)
end
local function applyEnum(T, op, oi)
    local hit = 0
    local seen = eachRow(T, function(row)
        local idv = safeGetAny(row, ID_FIELDS)
        local idn = numOf(idv)
        if idn == nil or idn ~= op.id then return false end
        if op.key ~= nil then
            local kn = numOf(safeGet(row, op.key))
            if kn == nil or kn ~= op.keyval then return false end
        end
        hit = hit + 1
        if hit > 8 then return true end
        applyRow(row, op, op.key ~= nil and tostring(op.keyval) or "-")
        return false
    end)
    if hit == 0 then
        add("set\top=" .. tostring(oi) .. "\tt=" .. esc(op.t) .. "\tid=" .. tostring(op.id)
            .. "\tlv=" .. esc(tostring(op.lv)) .. "\tfield=" .. esc(op.field) .. "\tidx=" .. tostring(op.idx or "")
            .. "\told=\tafter=\tok=false\tlabel=" .. esc(op.label) .. "\tnote=没找到行（扫" .. tostring(seen) .. "行）")
    end
end
for oi, op in ipairs(OPS) do
    op.i = oi
    local T = getTable(op.t)
    if T == nil then
        add("set\top=" .. tostring(oi) .. "\tt=" .. esc(op.t) .. "\tid=" .. tostring(op.id)
            .. "\tlv=" .. esc(tostring(op.lv)) .. "\tfield=" .. esc(op.field) .. "\tidx=" .. tostring(op.idx or "")
            .. "\told=\tafter=\tok=false\tlabel=" .. esc(op.label) .. "\tnote=表不存在")
    elseif op.t == "AvatarSkillExcelTable" then
        if type(safeGet(T, "GetData")) ~= "function" then
            add("set\top=" .. tostring(oi) .. "\tt=" .. esc(op.t) .. "\tid=" .. tostring(op.id)
                .. "\tlv=" .. esc(tostring(op.lv)) .. "\tfield=" .. esc(op.field) .. "\tidx=" .. tostring(op.idx or "")
                .. "\told=\tafter=\tok=false\tlabel=" .. esc(op.label) .. "\tnote=该表没有 GetData，无法按等级取行")
        else
            local first = nil
            pcall(function() first = T.GetData(op.id, 1) end)
            local maxLv = 15
            if first ~= nil then
                local m = numOf(safeGetAny(first, { "MaxLevel", "MaxLv" }))
                if m ~= nil and m > 0 then maxLv = m end
            end
            local lvs = {}
            if op.lv == "all" then
                for lv = 1, maxLv do lvs[#lvs + 1] = lv end
            else
                lvs[1] = op.lv
            end
            for _, lv in ipairs(lvs) do
                local row = nil
                pcall(function() row = T.GetData(op.id, lv) end)
                if row == nil then
                    add("set\top=" .. tostring(oi) .. "\tt=" .. esc(op.t) .. "\tid=" .. tostring(op.id)
                        .. "\tlv=" .. tostring(lv) .. "\tfield=" .. esc(op.field) .. "\tidx=" .. tostring(op.idx or "")
                        .. "\told=\tafter=\tok=false\tlabel=" .. esc(op.label) .. "\tnote=GetData 返回 nil")
                else
                    applyRow(row, op, tostring(lv))
                    local after2 = readBack(T, op, lv)
                    if after2 ~= nil and after2 ~= "" then patchAfter(esc(after2)) end
                end
            end
        end
    else
        local row = fetchRow(T, op)
        if row ~= nil then
            local lvLabel = op.key ~= nil and tostring(op.keyval) or "-"
            applyRow(row, op, lvLabel)
            local after2 = readBack(T, op)
            if after2 ~= nil and after2 ~= "" then patchAfter(esc(after2)) end
        else
            applyEnum(T, op, oi)
        end
    end
end
add("done\tcount=" .. tostring(changed))
flush()
""");
        return sb.ToString();
    }

    // ---------- 复位 / 快照 ----------

    public static string ResetBoot(string receipt)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Header(receipt));
        sb.AppendLine("""
-- 清除打包引导标记，让后续打包脚本能在本连接执行
if _G.HoyoToonLua then _G.HoyoToonLua.__booted = false end
add("reset\tbooted=" .. tostring(_G.HoyoToonLua ~= nil and _G.HoyoToonLua.__booted))
add("done\tcount=1")
flush()
""");
        return sb.ToString();
    }

    // ---------- 工具 ----------

    public static string EscapeLua(string s)
    {
        var sb = new StringBuilder(s.Length + 8);
        foreach (char c in s)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.AppendFormat("\\{0}", (int)c);
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    /// <summary>校验数值字符串（FixPoint 范围 ±1e9）。</summary>
    public static bool TryNormalizeValue(string text, out string value, out string error)
    {
        value = "";
        error = "";
        text = (text ?? "").Trim();
        if (text.Length == 0) { error = "值不能为空"; return false; }
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
        {
            error = $"不是数字：{text}";
            return false;
        }
        if (double.IsNaN(d) || double.IsInfinity(d)) { error = "值不是有限数"; return false; }
        if (Math.Abs(d) > 1e9) { error = "值超出 FixPoint 可编码范围（±1e9）"; return false; }
        value = d.ToString("G", CultureInfo.InvariantCulture);
        return true;
    }
}
