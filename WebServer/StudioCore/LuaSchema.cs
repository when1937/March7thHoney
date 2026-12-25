using System.IO;
using System.Text.Json;

namespace HsrStudio.Core;

/// <summary>探测候选表（Lua 侧 CS.RPG.GameCore.&lt;Table&gt;）。</summary>
public sealed record TableCandidate(string Table, string Label, string[] Fields);

/// <summary>单表探测结果。</summary>
public sealed class TableProbe
{
    public string Table { get; set; } = "";
    public string Label { get; set; } = "";
    public bool Exists { get; set; }
    public string Kind { get; set; } = "";          // GetData | All | Data | ""
    public long Count { get; set; }
    public List<string> Fields { get; set; } = new();   // 首行上存在的候选字段
    public List<string> Missing { get; set; } = new();  // 首行上不存在的候选字段
    public string Id { get; set; } = "";             // 首行 id（若有）
    public string? Error { get; set; }

    public bool Has(string field) => Fields.Contains(field, StringComparer.Ordinal);
}

/// <summary>整份探测结果（lua_probe.json）。</summary>
public sealed class LuaProbeResult
{
    public string Time { get; set; } = "";
    public List<TableProbe> Tables { get; set; } = new();
    public Dictionary<string, string> Globals { get; set; } = new();
    public List<string> Notes { get; set; } = new();

    public TableProbe? Find(string table) => Tables.FirstOrDefault(t => t.Table == table);
    public bool AnyReachable => Tables.Any(t => t.Exists && t.Count > 0);
}

/// <summary>Lua 可达面：候选表/字段清单、探测结果存取。</summary>
public static class LuaSchema
{
    public const string ProbeReceipt = "htl_studio_probe.txt";
    public const string CatalogReceipt = "htl_studio_catalog.txt";
    public const string ProbeFile = "lua_probe.json";
    public const string CatalogFile = "lua_catalog.json";

    /// <summary>
    /// 探测顺序：角色 → 突破属性 → 技能 → 行迹 → 星魂/奇缘 → 特殊行迹 → 光锥基础/突破/技能。
    /// 表名与字段均来自客户端实测（htl_studio_diag.txt / diag4）；客户端没有 LightCone* / Ability* / AvatarExRank 等表。
    /// </summary>
    public static readonly TableCandidate[] Candidates =
    {
        new("AvatarExcelTable", "角色基础", new[] { "AvatarID", "AvatarName", "AvatarFullName", "Rarity", "AvatarBaseType", "MaxPromotion", "MaxRank", "SkillList" }),
        new("AvatarPromotionExcelTable", "角色突破属性", new[] { "AvatarID", "Promotion", "MaxLevel", "HPBase", "HPAdd", "AttackBase", "AttackAdd", "DefenceBase", "DefenceAdd", "SpeedBase", "CriticalChance", "CriticalDamage", "BaseAggro", "PromotionCostList" }),
        new("AvatarSkillExcelTable", "技能参数", new[] { "SkillID", "Level", "MaxLevel", "ParamList", "SPBase", "SPNeed", "SPMultipleRatio", "BPNeed", "BPAdd", "ShowStanceList", "StanceDamageDisplay", "StanceDamageType", "CoolDown", "DelayRatio", "AttackType", "SkillTriggerKey", "SkillName", "SkillDesc" }),
        new("AvatarSkillTreeExcelTable", "行迹", new[] { "PointID", "Level", "MaxLevel", "ParamList", "AnchorType", "PointType", "AvatarID", "PointTriggerKey", "LevelUpSkillID" }),
        new("AvatarRankConfigExcelTable", "星魂/奇缘", new[] { "RankID", "Rank", "Param", "Desc", "Name", "SkillAddLevelList" }),
        new("AvatarSpecialSkillTreeExcelTable", "特殊行迹", new[] { "AvatarID", "AnchorType" }),
        new("EquipmentExcelTable", "光锥基础", new[] { "EquipmentID", "EquipmentName", "Rarity", "MaxPromotion", "MaxRank", "SkillID", "AvatarBaseType", "ExpType" }),
        new("EquipmentPromotionExcelTable", "光锥突破属性", new[] { "EquipmentID", "Promotion", "MaxLevel", "BaseHP", "BaseHPAdd", "BaseAttack", "BaseAttackAdd", "BaseDefence", "BaseDefenceAdd", "PromotionCostList" }),
        new("EquipmentSkillExcelTable", "光锥技能", new[] { "SkillID", "Level", "ParamList", "SkillName", "SkillDesc" }),
    };

    public static TableCandidate? Candidate(string table)
        => Candidates.FirstOrDefault(c => string.Equals(c.Table, table, StringComparison.OrdinalIgnoreCase));

    public static string ProbePath => Path.Combine(AppContext.BaseDirectory, ProbeFile);
    public static string CatalogPath => Path.Combine(AppContext.BaseDirectory, CatalogFile);

    public static LuaProbeResult? LoadProbe(string? path = null)
    {
        path ??= ProbePath;
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<LuaProbeResult>(File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
    }

    public static void SaveProbe(LuaProbeResult r, string? path = null)
    {
        path ??= ProbePath;
        File.WriteAllText(path, JsonSerializer.Serialize(r, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>解析探测回执（env / table / done 行）成 LuaProbeResult。</summary>
    public static LuaProbeResult ParseProbe(string receiptText)
    {
        var r = new LuaProbeResult { Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
        foreach (var raw in receiptText.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            string[] parts = line.Split('\t');
            if (parts[0] == "env")
            {
                for (int i = 1; i < parts.Length; i++)
                {
                    int eq = parts[i].IndexOf('=');
                    if (eq > 0) r.Globals[parts[i][..eq]] = LuaReceipt.Unescape(parts[i][(eq + 1)..]);
                }
            }
            else if (parts[0] == "table")
            {
                var t = new TableProbe();
                for (int i = 1; i < parts.Length; i++)
                {
                    int eq = parts[i].IndexOf('=');
                    if (eq <= 0) continue;
                    string k = parts[i][..eq];
                    string v = LuaReceipt.Unescape(parts[i][(eq + 1)..]);
                    switch (k)
                    {
                        case "name": t.Table = v; break;
                        case "exists": t.Exists = v == "1" || v == "true"; break;
                        case "kind": t.Kind = v; break;
                        case "count": long.TryParse(v, out long c); t.Count = c; break;
                        case "fields": t.Fields = v.Length == 0 ? new List<string>() : v.Split(',').ToList(); break;
                        case "missing": t.Missing = v.Length == 0 ? new List<string>() : v.Split(',').ToList(); break;
                        case "id": t.Id = v; break;
                        case "error": t.Error = v; break;
                    }
                }
                if (t.Table.Length > 0)
                {
                    t.Label = Candidate(t.Table)?.Label ?? "";
                    r.Tables.Add(t);
                }
            }
        }
        return r;
    }
}