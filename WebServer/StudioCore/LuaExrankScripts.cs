using System.Globalization;
using System.Text;

namespace HsrStudio.Core;

/// <summary>
/// 奇缘星魂（ExRank）脚本：CS.RPG.GameCore.AvatarExRankExcelTable 没有导出给 xLua，
/// 但 CS.RPG.Client.AvatarExEidolonHelper 会返回该表的行对象（RPG.AvatarSystem.AvatarExEidolon，
/// 按角色缓存同一个实例）。扫描 = 遍历已拥有角色取行对象的 Name/Desc/Param；
/// 写入 = 改行对象的 Param（FixPoint[]），内存生效，重登/重启还原。
/// </summary>
public static class LuaExrankScripts
{
    public sealed record ExRankOp(long AvatarId, string NameKey, int Index, string Value, string Label);

    private const string Helpers = """
-- FixPoint userdata 的 tostring 形如 "3: -1677721600"（值: 原始定点数），取冒号前一段
local function fxNum(v)
    if v == nil then return nil end
    local s = tostring(v)
    local m = string.match(s, "^([^:]+):")
    if m ~= nil then return tonumber(m) end
    return tonumber(s)
end
-- Textmap 按字符串 key 查中文（AvatarExRankName_130801 / AvatarExRankDesc_130801）
local function textByKey(key)
    if key == nil or key == "" then return "" end
    local ok, t = pcall(function() return CS.RPG.GameCore.TextmapExcelTable.GetData(key) end)
    if not ok or t == nil then return "" end
    local ok2, s = pcall(function() return t.Text end)
    if ok2 and s ~= nil then return tostring(s) end
    return ""
end
local function avatarsList()
    local H = CS.RPG.Client.AvatarHelper
    local ok, list = pcall(function() return H.GetAllActivePathAvatars() end)
    if not ok or list == nil then return nil end
    return list, (list.Count or list.Length or #list)
end
local function avatarIdOf(av)
    local ok, id = pcall(function() return av:GetAvatarID() end)
    if ok then return tonumber(id) end
    return nil
end
-- 取某角色的全部奇缘星魂行（FillExEidolonsTo），返回 List<AvatarExEidolon> 或 nil
local function rowsOf(av)
    local X = CS.RPG.Client.AvatarExEidolonHelper
    local lst = CS.System.Collections.Generic.List(CS.RPG.AvatarSystem.AvatarExEidolon)()
    local ok = pcall(function() X.FillExEidolonsTo(av, lst) end)
    if not ok then return nil end
    return lst, (lst.Count or 0)
end
local function strField(obj, name)
    local v = safeGet(obj, name)
    if v == nil then return "" end
    return tostring(v)
end
""";

    /// <summary>扫描脚本：列出所有已拥有角色上的奇缘星魂行（aid/key/name/desc/params/item/extra/has/act/can/icon）。</summary>
    public static string Scan(string receipt)
    {
        var sb = new StringBuilder();
        sb.AppendLine(LuaScripts.CommonHeader(receipt));
        sb.AppendLine();
        sb.AppendLine("-- 奇缘星魂扫描：AvatarExEidolonHelper.FillExEidolonsTo 遍历已拥有角色");
        sb.AppendLine(Helpers);
        sb.AppendLine("""
local list, n = avatarsList()
if list == nil then
    add("error\tmsg=AvatarHelper.GetAllActivePathAvatars 返回 nil")
    add("done\trows=0")
    flush()
    return
end
local X = CS.RPG.Client.AvatarExEidolonHelper
local scanned = 0
local rows = 0
for i = 1, n do
    local ok, av = pcall(function() return list[i] end)
    if ok and av ~= nil then
        local aid = avatarIdOf(av)
        if aid ~= nil then
            scanned = scanned + 1
            local lst, cnt = rowsOf(av)
            if lst ~= nil then
                local has, act, can = "false", "false", "false"
                local okH, v = pcall(function() return X.CheckHasExEidolon(av) end); if okH then has = tostring(v) end
                local okA, v = pcall(function() return X.CheckHasAnyActivatedExEidolon(av) end); if okA then act = tostring(v) end
                local okC, v = pcall(function() return X.CheckCanActiveExEidolon(av) end); if okC then can = tostring(v) end
                for k = 0, cnt - 1 do
                    local okr, r = pcall(function() return lst[k] end)
                    if okr and r ~= nil then
                        rows = rows + 1
                        local key = strField(r, "Name")
                        local dkey = strField(r, "Desc")
                        local P = safeGet(r, "Param")
                        local params = ""
                        local plen = 0
                        if P ~= nil then
                            local okL, l = pcall(function() return tonumber(tostring(P.Length)) end)
                            if okL and l ~= nil then plen = l end
                            local parts = {}
                            for j = 0, plen - 1 do
                                local okv, v = pcall(function() return P[j] end)
                                if okv and v ~= nil then parts[#parts + 1] = tostring(fxNum(v)) else parts[#parts + 1] = "" end
                            end
                            params = table.concat(parts, "|")
                        end
                        local item = ""
                        local uc = safeGet(r, "UnlockCost")
                        if uc ~= nil then
                            local okI, v = pcall(function() return uc.ItemID end)
                            if okI and v ~= nil then item = tostring(v) end
                        end
                        local extra = fmtVal(safeGet(r, "ExtraEffectIDList"))
                        add("row\taid=" .. tostring(aid) .. "\tkey=" .. esc(key) .. "\tdkey=" .. esc(dkey)
                            .. "\tname=" .. esc(textByKey(key)) .. "\tdesc=" .. esc(textByKey(dkey))
                            .. "\tparams=" .. esc(params) .. "\tplen=" .. tostring(plen)
                            .. "\titem=" .. esc(item) .. "\textra=" .. esc(extra)
                            .. "\thas=" .. has .. "\tact=" .. act .. "\tcan=" .. can
                            .. "\ticon=" .. esc(strField(r, "IconPath")))
                    end
                end
            end
        end
    end
end
add("done\tscanned=" .. tostring(scanned) .. "\trows=" .. tostring(rows))
flush()
""");
        return sb.ToString();
    }

    /// <summary>写入脚本：按 avatarId + NameKey 找行对象，改 Param[idx]，读回验证。</summary>
    public static string Apply(IReadOnlyList<ExRankOp> ops, string receipt)
    {
        var sb = new StringBuilder();
        sb.AppendLine(LuaScripts.CommonHeader(receipt));
        sb.AppendLine();
        sb.AppendLine("-- 奇缘星魂写入：改行对象 Param[idx]（FixPoint）并读回验证");
        sb.AppendLine(Helpers);
        sb.AppendLine("local OPS = {");
        foreach (var o in ops)
        {
            sb.Append("  { aid = ").Append(o.AvatarId.ToString(CultureInfo.InvariantCulture))
              .Append(", key = \"").Append(LuaScripts.EscapeLua(o.NameKey)).Append("\"")
              .Append(", idx = ").Append(o.Index.ToString(CultureInfo.InvariantCulture))
              .Append(", val = \"").Append(LuaScripts.EscapeLua(o.Value)).Append("\"")
              .Append(", label = \"").Append(LuaScripts.EscapeLua(o.Label)).Append("\" },");
            sb.AppendLine();
        }
        sb.AppendLine("}");
        sb.AppendLine("""
local list, n = avatarsList()
local changed = 0
local function findAvatar(aid)
    if list == nil then return nil end
    for i = 1, n do
        local ok, av = pcall(function() return list[i] end)
        if ok and av ~= nil and avatarIdOf(av) == aid then return av end
    end
    return nil
end
local function findRow(av, key)
    local lst, cnt = rowsOf(av)
    if lst ~= nil then
        for k = 0, cnt - 1 do
            local ok, r = pcall(function() return lst[k] end)
            if ok and r ~= nil then
                if key == nil or key == "" then return r end
                if strField(r, "Name") == key then return r end
            end
        end
    end
    local X = CS.RPG.Client.AvatarExEidolonHelper
    local ok, r = pcall(function() return X.GetActivatableExEidolon(av) end)
    if ok then return r end
    return nil
end
local function setLine(oi, op, old, after, ok, note)
    add("set\top=" .. tostring(oi) .. "\taid=" .. tostring(op.aid) .. "\tkey=" .. esc(op.key or "")
        .. "\tidx=" .. tostring(op.idx) .. "\told=" .. esc(old) .. "\tafter=" .. esc(after)
        .. "\tok=" .. tostring(ok) .. "\tlabel=" .. esc(op.label or "")
        .. (note ~= nil and ("\tnote=" .. esc(note)) or ""))
end
for oi, op in ipairs(OPS) do
    local av = findAvatar(op.aid)
    if av == nil then
        setLine(oi, op, "", "", false, "没找到角色（不在已拥有角色里）")
    else
        local r = findRow(av, op.key)
        if r == nil then
            setLine(oi, op, "", "", false, "没找到奇缘星魂行")
        else
            local P = safeGet(r, "Param")
            if P == nil then
                setLine(oi, op, "", "", false, "行对象没有 Param")
            else
                local len = nil
                pcall(function() len = tonumber(tostring(P.Length)) end)
                if len == nil or op.idx < 0 or op.idx >= len then
                    setLine(oi, op, "", "", false, "下标越界 len=" .. tostring(len))
                else
                    local before = fxNum(P[op.idx])
                    local okw, err = pcall(function() P[op.idx] = CS.RPG.GameCore.FixPoint.Parse(op.val) end)
                    local after = fxNum(P[op.idx])
                    -- 重新取行对象，确认缓存实例上读到的值一致
                    local r2 = findRow(av, op.key)
                    local after2 = after
                    if r2 ~= nil then
                        local P2 = safeGet(r2, "Param")
                        if P2 ~= nil then after2 = fxNum(P2[op.idx]) end
                    end
                    local want = tonumber(op.val)
                    local okS = okw and after ~= nil and want ~= nil and math.abs(after - want) < 1e-4
                        and (after2 == nil or math.abs(after2 - want) < 1e-4)
                    if okS then changed = changed + 1 end
                    local note = nil
                    if not okw then note = tostring(err) end
                    setLine(oi, op, before, after, okS, note)
                end
            end
        end
    end
end
add("done\tcount=" .. tostring(changed) .. "\ttotal=" .. tostring(#OPS))
flush()
""");
        return sb.ToString();
    }
}
