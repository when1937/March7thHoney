using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace HsrStudio.Core;

/// <summary>目录里的一行（表名 + 字段字典）。</summary>
public sealed class CatalogRow
{
    public string Table { get; set; } = "";
    public Dictionary<string, string> Fields { get; set; } = new(StringComparer.Ordinal);

    public string? Get(string field) => Fields.TryGetValue(field, out var v) ? v : null;

    public string? GetAny(params string[] fields)
    {
        foreach (var f in fields)
            if (Fields.TryGetValue(f, out var v) && v.Length > 0) return v;
        return null;
    }

    public long? GetLong(string field)
    {
        string? s = Get(field);
        if (s == null) return null;
        if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n)) return n;
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) return (long)Math.Round(d);
        return null;
    }

    public long? GetLongAny(params string[] fields)
    {
        foreach (var f in fields)
        {
            var n = GetLong(f);
            if (n.HasValue) return n;
        }
        return null;
    }

    public double? GetDouble(string field)
    {
        string? s = Get(field);
        if (s == null) return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : null;
    }

    /// <summary>数组字段（ParamList 等，序列化为 a|b|c）。</summary>
    public List<string> GetList(string field)
    {
        string? s = Get(field);
        if (string.IsNullOrEmpty(s)) return new List<string>();
        return s.Split('|').ToList();
    }

    public string GetListText(string field) => Get(field) ?? "";
}

/// <summary>
/// Lua 目录：把客户端表导出的回执解析成可查询的数据，并可存成 lua_catalog.json 复用。
/// </summary>
public sealed class LuaCatalog
{
    public string Time { get; set; } = "";
    public Dictionary<string, List<CatalogRow>> Tables { get; set; } = new(StringComparer.Ordinal);

    public List<CatalogRow> Rows(string table)
        => Tables.TryGetValue(table, out var list) ? list : new List<CatalogRow>();

    public bool Has(string table) => Tables.TryGetValue(table, out var l) && l.Count > 0;

    public int TotalRows => Tables.Values.Sum(l => l.Count);

    // ---------- 解析 / 存取 ----------

    public static LuaCatalog Parse(string receiptText)
    {
        var cat = new LuaCatalog { Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
        foreach (var raw in receiptText.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            string[] parts = line.Split('\t');
            if (parts[0] != "row") continue;
            var row = new CatalogRow();
            for (int i = 1; i < parts.Length; i++)
            {
                string p = parts[i];
                if (p.StartsWith("T=", StringComparison.Ordinal))
                {
                    row.Table = LuaReceipt.Unescape(p[2..]);
                }
                else if (p.StartsWith("f.", StringComparison.Ordinal))
                {
                    int eq = p.IndexOf('=');
                    if (eq <= 2) continue;
                    row.Fields[p[2..eq]] = LuaReceipt.Unescape(p[(eq + 1)..]);
                }
            }
            if (row.Table.Length == 0) continue;
            if (!cat.Tables.TryGetValue(row.Table, out var list))
            {
                list = new List<CatalogRow>();
                cat.Tables[row.Table] = list;
            }
            list.Add(row);
        }
        return cat;
    }

    public static LuaCatalog? Load(string? path = null)
    {
        path ??= LuaSchema.CatalogPath;
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<LuaCatalog>(File.ReadAllText(path, Encoding.UTF8));
        }
        catch
        {
            return null;
        }
    }

    public void Save(string? path = null)
    {
        path ??= LuaSchema.CatalogPath;
        File.WriteAllText(path, JsonSerializer.Serialize(this), new UTF8Encoding(false));
    }

    // ---------- 常用查询 ----------

    /// <summary>AvatarExcelTable 里的角色 ID 列表（带中文名）。</summary>
    public List<(long Id, string Name, string En)> Avatars()
    {
        var list = new List<(long Id, string Name, string En)>();
        var seen = new HashSet<long>();
        foreach (var r in Rows("AvatarExcelTable"))
        {
            long? id = r.GetLongAny("ID", "Id", "AvatarID", "AvatarId");
            if (id == null || !seen.Add(id.Value)) continue;
            var info = NameBook.ById((int)id.Value);
            string name = info?.Zh ?? r.GetAny("AvatarName", "AvatarFullName") ?? $"未知角色（{id}）";
            list.Add((id.Value, name, info?.En ?? r.Get("AvatarName") ?? ""));
        }
        if (list.Count == 0)
        {
            foreach (var a in NameBook.All)
                list.Add((a.Id, a.Zh, a.En));
        }
        list.Sort((a, b) => a.Id.CompareTo(b.Id));
        return list;
    }

    // ---------- 名称解析（目录里已解析成中文的文本优先） ----------

    private static bool IsText(string? s)
        => !string.IsNullOrWhiteSpace(s) && !s!.StartsWith("TextID", StringComparison.Ordinal);

    /// <summary>AvatarExcelTable 里某角色的中文名（目录未导出 Text 时为 null）。</summary>
    public string? AvatarText(long id)
    {
        foreach (var r in Rows("AvatarExcelTable"))
        {
            if (r.GetLongAny("AvatarID", "AvatarId", "ID", "Id") != id) continue;
            var n = r.GetAny("AvatarName", "AvatarFullName");
            return IsText(n) ? n : null;
        }
        return null;
    }

    /// <summary>技能中文名：先查 AvatarSkillExcelTable，再查 EquipmentSkillExcelTable。</summary>
    public string? SkillText(long id)
    {
        foreach (var r in SkillLevels(id))
        {
            var n = r.Get("SkillName");
            if (IsText(n)) return n;
        }
        foreach (var r in Rows("EquipmentSkillExcelTable"))
        {
            if (r.GetLongAny("SkillID", "SkillId") != id) continue;
            var n = r.Get("SkillName");
            return IsText(n) ? n : null;
        }
        return null;
    }

    /// <summary>光锥名（EquipmentExcelTable.EquipmentName）。</summary>
    public string? EquipmentText(long id)
    {
        foreach (var r in Rows("EquipmentExcelTable"))
        {
            if (r.GetLongAny("EquipmentID", "EquipmentId") != id) continue;
            var n = r.Get("EquipmentName");
            return IsText(n) ? n : null;
        }
        return null;
    }

    /// <summary>光锥技能 ID → 所属光锥名（EquipmentExcelTable.SkillID 映射）。</summary>
    public string? EquipmentNameBySkill(long skillId)
    {
        foreach (var r in Rows("EquipmentExcelTable"))
        {
            if (r.GetLongAny("SkillID", "SkillId") != skillId) continue;
            var n = r.Get("EquipmentName");
            if (IsText(n)) return n;
        }
        return null;
    }

    /// <summary>行迹 PointID → 所属角色 ID（AvatarSkillTreeExcelTable.AvatarID）。</summary>
    public long? TraceAvatarId(long pointId)
    {
        foreach (var r in Rows("AvatarSkillTreeExcelTable"))
        {
            if (r.GetLongAny("PointID", "PointId") != pointId) continue;
            return r.GetLongAny("AvatarID", "AvatarId");
        }
        return null;
    }

    /// <summary>某技能在 AvatarSkillExcelTable 里的全部等级行，按 Level 升序。</summary>
    public List<CatalogRow> SkillLevels(long skillId)
    {
        var rows = Rows("AvatarSkillExcelTable")
            .Where(r => r.GetLongAny("SkillID", "SkillId") == skillId)
            .OrderBy(r => r.GetLongAny("Level", "Lv", "SkillLevel") ?? 0)
            .ToList();
        return rows;
    }

    /// <summary>全部技能 ID（AvatarSkillExcelTable 去重，按 ID 排序）。</summary>
    public List<long> SkillIds()
    {
        var ids = new HashSet<long>();
        foreach (var r in Rows("AvatarSkillExcelTable"))
        {
            long? id = r.GetLongAny("SkillID", "SkillId");
            if (id.HasValue) ids.Add(id.Value);
        }
        var list = ids.ToList();
        list.Sort();
        return list;
    }

    public int SkillMaxLevel(long skillId)
    {
        var rows = SkillLevels(skillId);
        if (rows.Count == 0) return 0;
        var last = rows[^1];
        long? max = last.GetLongAny("MaxLevel", "MaxLv");
        if (max.HasValue && max.Value > 0) return (int)max.Value;
        return rows.Count;
    }
}
