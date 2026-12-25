using System.Globalization;
using System.Text;

namespace HsrStudio.Core;

/// <summary>
/// 工作台元数据扫描脚本：
///   1) AvatarScan —— 对角色 ID 列表调 AvatarHelper（名称/命途/元素图标路径/稀有度/图标/已激活星魂）；
///   2) TextScan  —— 对 Textmap key 列表查中文文本（星魂名/描述、行迹额外能力描述等）。
/// </summary>
public static class LuaMetaScripts
{
    public const string AvatarScanReceipt = "htl_studio_avatar_meta.txt";
    public const string TextScanReceipt = "htl_studio_text_scan.txt";

    public static string AvatarScan(string receipt, IEnumerable<long> avatarIds)
    {
        var sb = new StringBuilder();
        sb.AppendLine(LuaScripts.CommonHeader(receipt));
        sb.AppendLine();
        sb.AppendLine("-- 角色元数据扫描：CS.RPG.Client.AvatarHelper 静态方法逐个角色 pcall");
        sb.Append("local IDS = { ");
        bool first = true;
        foreach (long id in avatarIds)
        {
            if (!first) sb.Append(", ");
            sb.Append(id.ToString(CultureInfo.InvariantCulture));
            first = false;
        }
        sb.AppendLine(" }");
        sb.AppendLine("""
local H = nil
pcall(function() H = CS.RPG.Client.AvatarHelper end)
if H == nil then
    add("error\tmsg=CS.RPG.Client.AvatarHelper 不可用")
    add("done\tcount=0")
    flush()
    return
end
local function call(fn, id)
    local ok, v = pcall(function() return fn(id) end)
    if ok and v ~= nil then return tostring(v) end
    return ""
end
local n = 0
for _, id in ipairs(IDS) do
    local name = call(H.GetAvatarName, id)
    local path = call(H.GetAvatarPath, id)
    local elem = call(H.GetDamageTypeIconPath, id)
    local rar = call(H.GetRarityType, id)
    local mini = call(H.GetMiniIconPath, id)
    local side = call(H.GetSideIconPath, id)
    local eid = ""
    local okE, ev = pcall(function() return H.GetEidolonLevel(id) end)
    if okE and ev ~= nil then eid = tostring(ev) end
    add("av\taid=" .. tostring(id) .. "\tname=" .. esc(name) .. "\tpath=" .. esc(path)
        .. "\telem=" .. esc(elem) .. "\trar=" .. esc(rar) .. "\tmini=" .. esc(mini)
        .. "\tside=" .. esc(side) .. "\teid=" .. esc(eid))
    n = n + 1
end
add("done\tcount=" .. tostring(n))
flush()
""");
        return sb.ToString();
    }

    public static string TextScan(string receipt, IEnumerable<string> keys)
    {
        var sb = new StringBuilder();
        sb.AppendLine(LuaScripts.CommonHeader(receipt));
        sb.AppendLine();
        sb.AppendLine("-- 文本扫描：TextmapExcelTable.GetData(key).Text（字符串 key）");
        sb.AppendLine("local KEYS = {");
        foreach (var k in keys)
            sb.Append("  \"").Append(LuaScripts.EscapeLua(k)).AppendLine("\",");
        sb.AppendLine("}");
        sb.AppendLine("""
local function textByKey(key)
    local ok, t = pcall(function() return CS.RPG.GameCore.TextmapExcelTable.GetData(key) end)
    if not ok or t == nil then return "" end
    local ok2, s = pcall(function() return t.Text end)
    if ok2 and s ~= nil then return tostring(s) end
    return ""
end
local n = 0
for _, k in ipairs(KEYS) do
    add("txt\tkey=" .. esc(k) .. "\ttext=" .. esc(textByKey(k)))
    n = n + 1
end
add("done\tcount=" .. tostring(n))
flush()
""");
        return sb.ToString();
    }

    /// <summary>解析 AvatarScan 回执成 AvatarMeta 列表。</summary>
    public static List<AvatarMeta> ParseAvatarScan(IReadOnlyList<ReceiptLine> lines)
    {
        var list = new List<AvatarMeta>();
        foreach (var line in lines)
        {
            if (line.Kind != "av") continue;
            if (!long.TryParse(line.Get("aid"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long id)) continue;
            var m = new AvatarMeta
            {
                Id = id,
                Name = line.Get("name") ?? "",
                PathRaw = line.Get("path") ?? "",
                ElementRaw = line.Get("elem") ?? "",
                RarityRaw = line.Get("rar") ?? "",
                MiniPath = line.Get("mini") ?? "",
                SidePath = line.Get("side") ?? "",
            };
            int.TryParse(line.Get("eid"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int eid);
            m.Eidolon = eid;
            m.ElementKey = AvatarMetaStore.NormalizeElement(m.ElementRaw);
            m.PathKey = AvatarMetaStore.NormalizePath(m.PathRaw);
            list.Add(m);
        }
        return list;
    }

    /// <summary>解析 TextScan 回执成 key → text。</summary>
    public static Dictionary<string, string> ParseTextScan(IReadOnlyList<ReceiptLine> lines)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            if (line.Kind != "txt") continue;
            string? key = line.Get("key");
            if (string.IsNullOrEmpty(key)) continue;
            d[key!] = line.Get("text") ?? "";
        }
        return d;
    }
}
