using System.Globalization;

namespace HsrStudio.Core;

/// <summary>技能某个等级行（AvatarSkillExcelTable）。</summary>
public sealed class SkillLevelModel
{
    public int Level { get; init; }
    public int MaxLevel { get; init; }
    public CatalogRow Row { get; init; } = null!;
    public string Template { get; init; } = "";
    public string AttackType { get; init; } = "";
    public string TriggerKey { get; init; } = "";
    public double SPBase { get; init; }
    public double SPNeed { get; init; }
    public double BPNeed { get; init; }
    public double BPAdd { get; init; }
    public double StanceDamage { get; init; }
    public string StanceDamageType { get; init; } = "";

    public List<string> ParamRaw => DescTemplate.SplitList(Row.Get("ParamList"));
    public List<double> Params => ParamRaw.Select(DescTemplate.Parse).ToList();
    public List<string> StanceList => DescTemplate.SplitList(Row.Get("ShowStanceList"));
    public string Desc(IReadOnlyDictionary<int, double>? overrides = null)
        => DescTemplate.Render(Template, Params, overrides);
}

public sealed class SkillModel
{
    public long Id { get; init; }
    public string Name { get; init; } = "";
    public List<SkillLevelModel> Levels { get; } = new();
    public int MaxLevel => Levels.Count == 0 ? 0 : Levels[^1].Level;
    public SkillLevelModel? AtLevel(int lv)
        => Levels.FirstOrDefault(x => x.Level == lv) ?? Levels.LastOrDefault();
}

/// <summary>行迹节点（AvatarSkillTreeExcelTable，按 PointID 聚合所有 Level 行）。</summary>
public sealed class TraceNodeModel
{
    public long PointId { get; init; }
    /// <summary>1=属性加成 2=技能等级 3=额外能力 4=其他。</summary>
    public int PointType { get; init; }
    public string AnchorType { get; init; } = "";
    public string TriggerKey { get; init; } = "";
    public long LevelUpSkillId { get; init; }
    public List<CatalogRow> LevelRows { get; } = new();
    public int MaxLevel => LevelRows.Count == 0 ? 0 : (int)(LevelRows[^1].GetLong("MaxLevel") ?? LevelRows.Count);
    /// <summary>行迹节点名称/描述的 Textmap key（额外能力用 SkillPointName_/SkillPointDesc_）。</summary>
    public string NameKey => $"SkillPointName_{PointId}";
    public string DescKey => $"SkillPointDesc_{PointId}";

    public CatalogRow? RowAt(int lv)
        => LevelRows.FirstOrDefault(r => (r.GetLong("Level") ?? 1) == lv) ?? LevelRows.LastOrDefault();

    public List<string> ParamRaw(CatalogRow row) => DescTemplate.SplitList(row.Get("ParamList"));
}

public sealed class RankModel
{
    public long RankId { get; init; }
    public int Rank { get; init; }
    public CatalogRow Row { get; init; } = null!;
    public string NameKey => Row.Get("Name") ?? "";
    public string DescKey => Row.Get("Desc") ?? "";
    public List<string> ParamRaw => DescTemplate.SplitList(Row.Get("Param"));
    public string SkillAddLevelList => Row.Get("SkillAddLevelList") ?? "";
}

public sealed class EquipLevelModel
{
    public int Level { get; init; }
    public int MaxLevel { get; init; }
    public CatalogRow Row { get; init; } = null!;
    public string Template { get; init; } = "";
    public List<string> ParamRaw => DescTemplate.SplitList(Row.Get("ParamList"));
    public List<double> Params => ParamRaw.Select(DescTemplate.Parse).ToList();
    public string Desc(IReadOnlyDictionary<int, double>? overrides = null)
        => DescTemplate.Render(Template, Params, overrides);
}

public sealed class EquipModel
{
    public long Id { get; init; }
    public string Name { get; init; } = "";
    public int Rarity { get; init; }
    public string PathKey { get; init; } = "";
    public string PathZh { get; init; } = "";
    public long SkillId { get; init; }
    public int MaxRank { get; init; }
    public int MaxPromotion { get; init; }
    public string SkillName { get; set; } = "";
    public List<EquipLevelModel> SkillLevels { get; } = new();
    public List<CatalogRow> Promotions { get; } = new();
    public int MaxLevel => SkillLevels.Count == 0 ? 0 : SkillLevels[^1].Level;
    public EquipLevelModel? AtLevel(int lv)
        => SkillLevels.FirstOrDefault(x => x.Level == lv) ?? SkillLevels.LastOrDefault();
}

public sealed class AvatarModel
{
    public long Id { get; init; }
    public string Name { get; init; } = "";
    public string En { get; init; } = "";
    public int Rarity { get; init; }
    public string PathKey { get; init; } = "";
    public string PathZh { get; init; } = "";
    public int MaxPromotion { get; init; }
    public int MaxRank { get; init; }
    public CatalogRow Row { get; init; } = null!;
    public List<CatalogRow> Promotions { get; } = new();
    public List<SkillModel> Skills { get; } = new();
    public List<long> HiddenSkillIds { get; } = new();
    public List<TraceNodeModel> Traces { get; } = new();
    public List<RankModel> Ranks { get; } = new();
    public List<EquipModel> LightCones { get; } = new();

    public SkillModel? Skill(long id) => Skills.FirstOrDefault(s => s.Id == id);
    public TraceNodeModel? Trace(long pointId) => Traces.FirstOrDefault(t => t.PointId == pointId);

    /// <summary>角色当前配置等级（默认取行数最少/最高级，界面可再切）。</summary>
    public CatalogRow? PromotionRow(int promotion)
        => Promotions.FirstOrDefault(r => (r.GetLong("Promotion") ?? 0) == promotion) ?? Promotions.FirstOrDefault();
}

/// <summary>
/// 工作台数据模型：从 LuaCatalog 建角色/技能/行迹/星魂/光锥视图，
/// 记录可编辑字段的目录原值（供「还原原值」），并在写回成功后更新内存目录行。
/// </summary>
public sealed class WorkbenchData
{
    public LuaCatalog Catalog { get; }
    public List<AvatarModel> Avatars { get; } = new();
    public Dictionary<long, AvatarModel> ById { get; } = new();
    public Dictionary<long, EquipModel> Equips { get; } = new();
    public List<EquipModel> EquipList { get; } = new();

    private readonly Dictionary<string, string> _originals = new(StringComparer.Ordinal);

    public WorkbenchData(LuaCatalog catalog)
    {
        Catalog = catalog;
        Build();
    }

    // ---------- 原值记录 ----------

    private static string OrigKey(string table, long id, int? key, string field, int? index)
        => $"{table}|{id}|{key?.ToString(CultureInfo.InvariantCulture) ?? ""}|{field}|{index?.ToString(CultureInfo.InvariantCulture) ?? ""}";

    private void Remember(string table, long id, int? key, string field, int? index, string? value)
    {
        string k = OrigKey(table, id, key, field, index);
        if (!_originals.ContainsKey(k)) _originals[k] = value ?? "";
    }

    /// <summary>目录原值（Build 时的快照）；找不到返回 null。</summary>
    public string? Original(string table, long id, int? key, string field, int? index)
        => _originals.TryGetValue(OrigKey(table, id, key, field, index), out var v) ? v : null;

    /// <summary>写回成功后更新目录行里的数组元素（竖线分隔），并刷新原值之外的显示。</summary>
    public void UpdateArrayValue(CatalogRow row, string field, int index, string value)
    {
        var list = DescTemplate.SplitList(row.Get(field));
        while (list.Count <= index) list.Add("");
        list[index] = value;
        row.Fields[field] = string.Join("|", list);
    }

    public void UpdateFieldValue(CatalogRow row, string field, string value)
    {
        row.Fields[field] = value;
    }

    // ---------- 构建 ----------

    private void Build()
    {
        // 光锥
        foreach (var r in Catalog.Rows("EquipmentExcelTable"))
        {
            long? id = r.GetLongAny("EquipmentID", "EquipmentId");
            if (id == null) continue;
            string pathKey = AvatarMetaStore.NormalizePath(r.Get("AvatarBaseType"));
            var eq = new EquipModel
            {
                Id = id.Value,
                Name = Catalog.EquipmentText(id.Value) ?? $"光锥{id}",
                Rarity = TrailingInt(r.Get("Rarity")),
                PathKey = pathKey,
                PathZh = AvatarMetaStore.PathZh(pathKey),
                SkillId = r.GetLongAny("SkillID", "SkillId") ?? 0,
                MaxRank = (int)(r.GetLong("MaxRank") ?? 0),
                MaxPromotion = (int)(r.GetLong("MaxPromotion") ?? 0),
            };
            Equips[id.Value] = eq;
            EquipList.Add(eq);
        }
        EquipList.Sort((a, b) => b.Rarity.CompareTo(a.Rarity) is int c && c != 0 ? c : a.Id.CompareTo(b.Id));

        // 光锥技能等级
        var eqSkillName = new Dictionary<long, string>();
        foreach (var r in Catalog.Rows("EquipmentSkillExcelTable"))
        {
            long? sid = r.GetLongAny("SkillID", "SkillId");
            if (sid == null) continue;
            EquipModel? eq = Equips.Values.FirstOrDefault(e => e.SkillId == sid.Value);
            if (eq == null) continue;
            var lv = new EquipLevelModel
            {
                Level = (int)(r.GetLong("Level") ?? 1),
                MaxLevel = (int)(r.GetLong("MaxLevel") ?? 0),
                Row = r,
                Template = r.Get("SkillDesc") ?? "",
            };
            eq.SkillLevels.Add(lv);
            if (!eqSkillName.ContainsKey(sid.Value))
            {
                string n = r.Get("SkillName") ?? "";
                if (n.Length > 0 && !n.StartsWith("TextID", StringComparison.Ordinal)) eqSkillName[sid.Value] = n;
            }
            var raw = DescTemplate.SplitList(r.Get("ParamList"));
            for (int i = 0; i < raw.Count; i++) Remember("EquipmentSkillExcelTable", sid.Value, lv.Level, "ParamList", i, raw[i]);
        }
        foreach (var eq in EquipList)
        {
            eq.SkillLevels.Sort((a, b) => a.Level.CompareTo(b.Level));
            if (eqSkillName.TryGetValue(eq.SkillId, out var nm)) eq.SkillName = nm;
        }

        // 光锥突破
        foreach (var r in Catalog.Rows("EquipmentPromotionExcelTable"))
        {
            long? eid = r.GetLongAny("EquipmentID", "EquipmentId");
            if (eid == null || !Equips.TryGetValue(eid.Value, out var eq)) continue;
            eq.Promotions.Add(r);
            int promo = (int)(r.GetLong("Promotion") ?? 0);
            foreach (var f in EquipPromoFields) Remember("EquipmentPromotionExcelTable", eid.Value, promo, f, null, r.Get(f));
        }
        foreach (var eq in EquipList)
            eq.Promotions.Sort((a, b) => (a.GetLong("Promotion") ?? 0).CompareTo(b.GetLong("Promotion") ?? 0));

        // 角色
        foreach (var r in Catalog.Rows("AvatarExcelTable"))
        {
            long? id = r.GetLongAny("AvatarID", "AvatarId", "ID", "Id");
            if (id == null || ById.ContainsKey(id.Value)) continue;
            string pathKey = AvatarMetaStore.NormalizePath(r.Get("AvatarBaseType"));
            var info = NameBook.ById((int)id.Value);
            var av = new AvatarModel
            {
                Id = id.Value,
                Name = Catalog.AvatarText(id.Value) ?? info?.Zh ?? $"角色{id}",
                En = info?.En ?? "",
                Rarity = TrailingInt(r.Get("Rarity")),
                PathKey = pathKey,
                PathZh = AvatarMetaStore.PathZh(pathKey),
                MaxPromotion = (int)(r.GetLong("MaxPromotion") ?? 0),
                MaxRank = (int)(r.GetLong("MaxRank") ?? 0),
                Row = r,
            };
            ById[id.Value] = av;
            Avatars.Add(av);
        }
        Avatars.Sort((a, b) => a.Id.CompareTo(b.Id));

        // 晋阶属性
        foreach (var r in Catalog.Rows("AvatarPromotionExcelTable"))
        {
            long? aid = r.GetLongAny("AvatarID", "AvatarId");
            if (aid == null || !ById.TryGetValue(aid.Value, out var av)) continue;
            av.Promotions.Add(r);
            int promo = (int)(r.GetLong("Promotion") ?? 0);
            foreach (var f in PromoFields) Remember("AvatarPromotionExcelTable", aid.Value, promo, f, null, r.Get(f));
        }
        foreach (var av in Avatars)
            av.Promotions.Sort((a, b) => (a.GetLong("Promotion") ?? 0).CompareTo(b.GetLong("Promotion") ?? 0));

        // 技能行
        var skillRows = new Dictionary<long, List<CatalogRow>>();
        foreach (var r in Catalog.Rows("AvatarSkillExcelTable"))
        {
            long? sid = r.GetLongAny("SkillID", "SkillId");
            if (sid == null) continue;
            if (!skillRows.TryGetValue(sid.Value, out var list)) { list = new List<CatalogRow>(); skillRows[sid.Value] = list; }
            list.Add(r);
            int lv = (int)(r.GetLong("Level") ?? 1);
            var raw = DescTemplate.SplitList(r.Get("ParamList"));
            for (int i = 0; i < raw.Count; i++) Remember("AvatarSkillExcelTable", sid.Value, lv, "ParamList", i, raw[i]);
            foreach (var f in SkillFields) Remember("AvatarSkillExcelTable", sid.Value, lv, f, null, r.Get(f));
            var stance = DescTemplate.SplitList(r.Get("ShowStanceList"));
            for (int i = 0; i < stance.Count; i++) Remember("AvatarSkillExcelTable", sid.Value, lv, "ShowStanceList", i, stance[i]);
        }
        foreach (var kv in skillRows)
            kv.Value.Sort((a, b) => (a.GetLong("Level") ?? 0).CompareTo(b.GetLong("Level") ?? 0));

        // 行迹行
        var traceRows = new Dictionary<long, List<CatalogRow>>();
        foreach (var r in Catalog.Rows("AvatarSkillTreeExcelTable"))
        {
            long? pid = r.GetLongAny("PointID", "PointId");
            if (pid == null) continue;
            if (!traceRows.TryGetValue(pid.Value, out var list)) { list = new List<CatalogRow>(); traceRows[pid.Value] = list; }
            list.Add(r);
            int lv = (int)(r.GetLong("Level") ?? 1);
            var raw = DescTemplate.SplitList(r.Get("ParamList"));
            for (int i = 0; i < raw.Count; i++) Remember("AvatarSkillTreeExcelTable", pid.Value, lv, "ParamList", i, raw[i]);
        }
        foreach (var kv in traceRows)
            kv.Value.Sort((a, b) => (a.GetLong("Level") ?? 0).CompareTo(b.GetLong("Level") ?? 0));

        // 星魂
        var rankRows = new Dictionary<long, List<CatalogRow>>();
        foreach (var r in Catalog.Rows("AvatarRankConfigExcelTable"))
        {
            long? rid = r.GetLongAny("RankID", "RankId");
            if (rid == null) continue;
            if (!rankRows.TryGetValue(rid.Value, out var list)) { list = new List<CatalogRow>(); rankRows[rid.Value] = list; }
            list.Add(r);
            var raw = DescTemplate.SplitList(r.Get("Param"));
            for (int i = 0; i < raw.Count; i++) Remember("AvatarRankConfigExcelTable", rid.Value, null, "Param", i, raw[i]);
        }

        // 组装到角色
        foreach (var av in Avatars)
        {
            // 技能（可见：至少一级有描述文本）
            foreach (var sid in ParseLongs(av.Row.Get("SkillList")))
            {
                if (!skillRows.TryGetValue(sid, out var rows) || rows.Count == 0) continue;
                bool hasDesc = rows.Any(r => !string.IsNullOrEmpty(r.Get("SkillDesc")));
                if (!hasDesc) { av.HiddenSkillIds.Add(sid); continue; }
                string name = Catalog.SkillText(sid) ?? $"技能{sid}";
                var sm = new SkillModel { Id = sid, Name = name };
                foreach (var r in rows)
                {
                    sm.Levels.Add(new SkillLevelModel
                    {
                        Level = (int)(r.GetLong("Level") ?? 1),
                        MaxLevel = (int)(r.GetLong("MaxLevel") ?? 0),
                        Row = r,
                        Template = r.Get("SkillDesc") ?? "",
                        AttackType = r.Get("AttackType") ?? "",
                        TriggerKey = r.Get("SkillTriggerKey") ?? "",
                        SPBase = r.GetDouble("SPBase") ?? 0,
                        SPNeed = r.GetDouble("SPNeed") ?? 0,
                        BPNeed = r.GetDouble("BPNeed") ?? 0,
                        BPAdd = r.GetDouble("BPAdd") ?? 0,
                        StanceDamage = r.GetDouble("StanceDamageDisplay") ?? 0,
                        StanceDamageType = r.Get("StanceDamageType") ?? "",
                    });
                }
                av.Skills.Add(sm);
            }

            // 行迹
            foreach (var kv in traceRows)
            {
                var first = kv.Value[0];
                if (first.GetLongAny("AvatarID", "AvatarId") != av.Id) continue;
                string up = first.Get("LevelUpSkillID") ?? "";
                long firstUp = 0;
                foreach (var s in up.Split('|'))
                    if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long u)) { firstUp = u; break; }
                var node = new TraceNodeModel
                {
                    PointId = kv.Key,
                    PointType = (int)(first.GetLong("PointType") ?? 0),
                    AnchorType = first.Get("AnchorType") ?? "",
                    TriggerKey = first.Get("PointTriggerKey") ?? "",
                    LevelUpSkillId = firstUp,
                };
                node.LevelRows.AddRange(kv.Value);
                av.Traces.Add(node);
            }
            av.Traces.Sort((a, b) => string.CompareOrdinal(a.AnchorType, b.AnchorType));

            // 星魂（RankID = 角色ID × 100 + 档位）
            foreach (var kv in rankRows)
            {
                if (kv.Key / 100 != av.Id) continue;
                int rank = (int)(kv.Value[0].GetLong("Rank") ?? kv.Key % 100);
                av.Ranks.Add(new RankModel { RankId = kv.Key, Rank = rank, Row = kv.Value[0] });
            }
            av.Ranks.Sort((a, b) => a.Rank.CompareTo(b.Rank));

            // 光锥：同命途
            av.LightCones.AddRange(EquipList.Where(e => e.PathKey == av.PathKey));
        }
    }

    public static readonly string[] PromoFields =
    {
        "HPBase", "HPAdd", "AttackBase", "AttackAdd", "DefenceBase", "DefenceAdd",
        "SpeedBase", "CriticalChance", "CriticalDamage", "BaseAggro",
    };

    /// <summary>技能行标量字段（AvatarSkillExcelTable）；ShowStanceList 为数组，单独按索引快照。</summary>
    public static readonly string[] SkillFields =
    {
        "SPBase", "SPNeed", "BPNeed", "BPAdd", "StanceDamageDisplay",
    };

    public static readonly string[] EquipPromoFields =
    {
        "BaseHP", "BaseHPAdd", "BaseAttack", "BaseAttackAdd", "BaseDefence", "BaseDefenceAdd",
    };

    private static int TrailingInt(string? s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        int i = s!.Length;
        while (i > 0 && char.IsDigit(s[i - 1])) i--;
        return int.TryParse(s.AsSpan(i), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0;
    }

    private static List<long> ParseLongs(string? raw)
    {
        var list = new List<long>();
        if (string.IsNullOrEmpty(raw)) return list;
        foreach (var part in raw!.Split('|'))
            if (long.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v)) list.Add(v);
        return list;
    }
}
