using System.Globalization;
using System.Text;
using System.Text.Json;

namespace HsrStudio.Core;

/// <summary>AI 回复解析结果。</summary>
public sealed class AiPlan
{
    public string Reply { get; set; } = "";
    public List<LuaOp> Ops { get; set; } = new();
    /// <summary>无法解析或校验失败的操作说明。</summary>
    public List<string> Problems { get; set; } = new();
    /// <summary>可选：模型直接给的完整 Lua 脚本（高级模式）。</summary>
    public string? Script { get; set; }
    public string Raw { get; set; } = "";
}

/// <summary>
/// AI 操作计划：把「自然语言 → 改表操作」的协议约定、提示词和解析校验。
/// 模型输出 JSON：{"reply":"...","ops":[{table,id,level,field,index,key_field,key_value,value,label}]}
/// </summary>
public static class AiPlanner
{
    public const string AiReceipt = "htl_studio_ai.txt";

    // ---------- 提示词 ----------

    public static string BuildSystemPrompt(LuaCatalog? catalog, LuaProbeResult? probe)
    {
        var sb = new StringBuilder();
        sb.AppendLine("你是 HSR Studio 的改表助手。用户用中文描述想改的星穹铁道客户端数值（技能倍率、行迹、奇缘、星魂、角色属性、光锥等），你只能通过 JSON 输出「改表操作」，由程序生成 Lua 脚本下发到客户端。");
        sb.AppendLine();
        sb.AppendLine("输出格式（严格 JSON，不要 markdown 代码块，不要多余文字）：");
        sb.AppendLine("{\"reply\":\"给用户的中文说明（改了什么、改成多少）\",\"ops\":[{\"table\":\"AvatarSkillExcelTable\",\"id\":150704,\"level\":1,\"field\":\"ParamList\",\"index\":0,\"value\":\"3\",\"label\":\"因果尽偿 p0\"}]}");
        sb.AppendLine();
        sb.AppendLine("字段说明：");
        sb.AppendLine("- table：表名（下面「可用表」里列出）。");
        sb.AppendLine("- id：行主键（技能用 SkillID，行迹用 PointID，星魂/奇缘用 RankID，角色属性用 AvatarID，光锥用 EquipmentID，角色基础用 AvatarID）。");
        sb.AppendLine("- level：技能等级（AvatarSkillExcelTable / AvatarSkillTreeExcelTable / EquipmentSkillExcelTable）。1..最大等级，或 \"all\" 表示全部等级；其他表省略或填 null。");
        sb.AppendLine("- field：字段名。技能/行迹/光锥技能的倍率参数用 \"ParamList\"；星魂/奇缘用 \"Param\"；其他字段（如 HPBase、BaseAttack、MaxRank）直接写字段名。");
        sb.AppendLine("- index：数组下标（0 起，对应游戏内 #1、#2…），用于 ParamList 和 Param；非数组字段省略。");
        sb.AppendLine("- key_field / key_value：行还有第二个键时用，例如角色属性表 AvatarPromotionExcelTable 用 key_field=\"Promotion\", key_value=6，光锥突破表 EquipmentPromotionExcelTable 同样用 \"Promotion\"。");
        sb.AppendLine("- value：新值，十进制字符串，范围 ±1e9。");
        sb.AppendLine("- label：给人看的一句话说明。");
        sb.AppendLine();
        sb.AppendLine("规则：");
        sb.AppendLine("1. 只能使用下面清单里真实存在的表、行 id、字段和下标；不确定时在 reply 里说明并给出空 ops。");
        sb.AppendLine("2. 用户说「全部等级」时 level 填 \"all\"；说具体等级填数字。");
        sb.AppendLine("3. 用户没指定具体数值、只是询问时，ops 为空，在 reply 里回答。");
        sb.AppendLine("4. 多个改动放多个 ops。");
        sb.AppendLine("5. reply 简洁中文，说明改了哪个角色/技能/等级/参数，从多少到多少。");
        sb.AppendLine();

        if (probe != null)
        {
            sb.AppendLine("== 可用表（客户端探测结果） ==");
            foreach (var t in probe.Tables.Where(t => t.Exists && t.Count > 0))
            {
                var c = LuaSchema.Candidate(t.Table);
                sb.AppendLine($"- {t.Table}（{c?.Label ?? t.Label}，{t.Count} 行，遍历方式 {t.Kind}）字段：{string.Join(", ", t.Fields)}");
            }
            sb.AppendLine();
        }

        if (catalog != null && catalog.TotalRows > 0)
        {
            sb.AppendLine("== 角色与技能（技能参数为 AvatarSkillExcelTable 的 ParamList，列出 Lv1 的值） ==");
            var avatars = catalog.Avatars();
            foreach (var (id, name, en) in avatars)
            {
                var info = NameBook.ById((int)id);
                if (info == null) continue;
                sb.Append($"{id} {name}");
                if (info.Skills.Count == 0) { sb.AppendLine(); continue; }
                sb.AppendLine();
                foreach (var sk in info.Skills)
                {
                    var lv1 = catalog.SkillLevels(sk.Id).FirstOrDefault();
                    if (lv1 == null) { sb.AppendLine($"  {sk.Id} {sk.Name}"); continue; }
                    long maxLv = lv1.GetLongAny("MaxLevel", "MaxLv") ?? 0;
                    var pl = lv1.GetList("ParamList");
                    string ps = pl.Count == 0 ? "无参数" : string.Join(" ", pl.Select((v, i) => $"p{i}={v}"));
                    sb.AppendLine($"  {sk.Id} {sk.Name} Lv1..{maxLv}：{ps}");
                }
            }
            sb.AppendLine();
        }
        else
        {
            sb.AppendLine("（还没有目录数据：只按可用表回答，不要编造具体行 id。）");
        }
        return sb.ToString();
    }

    // ---------- 解析 ----------

    public static AiPlan Parse(string content)
    {
        var plan = new AiPlan { Raw = content ?? "" };
        string text = (content ?? "").Trim();
        if (text.Length == 0)
        {
            plan.Reply = "";
            return plan;
        }
        // 去掉 ``` 代码围栏
        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            int nl = text.IndexOf('\n');
            if (nl >= 0) text = text[(nl + 1)..];
            if (text.EndsWith("```", StringComparison.Ordinal)) text = text[..^3].TrimEnd();
        }
        // 截取第一个 { 到最后一个 }
        int s = text.IndexOf('{');
        int e = text.LastIndexOf('}');
        if (s >= 0 && e > s)
        {
            string json = text[s..(e + 1)];
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    if (root.TryGetProperty("reply", out var rp) && rp.ValueKind == JsonValueKind.String)
                        plan.Reply = rp.GetString() ?? "";
                    if (root.TryGetProperty("script", out var sp) && sp.ValueKind == JsonValueKind.String)
                        plan.Script = sp.GetString();
                    if (root.TryGetProperty("ops", out var opsEl) && opsEl.ValueKind == JsonValueKind.Array)
                    {
                        int idx = 0;
                        foreach (var opEl in opsEl.EnumerateArray())
                        {
                            idx++;
                            if (opEl.ValueKind != JsonValueKind.Object) continue;
                            var op = ParseOp(opEl);
                            if (op == null)
                            {
                                plan.Problems.Add($"第 {idx} 条操作解析失败");
                                continue;
                            }
                            plan.Ops.Add(op);
                        }
                    }
                    return plan;
                }
            }
            catch (JsonException)
            {
                // 不是 JSON，当纯文本回复
            }
        }
        plan.Reply = text;
        return plan;
    }

    private static LuaOp? ParseOp(JsonElement el)
    {
        var op = new LuaOp();
        string table = Str(el, "table");
        if (table.Length == 0) table = FeatureToTable(Str(el, "feature"));
        if (table.Length == 0) return null;
        op.Table = table;
        long? id = Long(el, "id");
        if (id == null) id = Long(el, "avatar_id") ?? Long(el, "avatarId") ?? Long(el, "avatar") ?? Long(el, "skill_id") ?? Long(el, "skillId") ?? Long(el, "skill");
        if (id == null) return null;
        op.Id = id.Value;

        var lvEl = el.TryGetProperty("level", out var l) ? l : default;
        if (lvEl.ValueKind == JsonValueKind.String)
        {
            string ls = lvEl.GetString() ?? "";
            if (ls.Equals("all", StringComparison.OrdinalIgnoreCase) || ls.Length == 0) op.Level = null;
            else if (int.TryParse(ls, out int lv)) op.Level = lv;
            else op.Level = null;
        }
        else if (lvEl.ValueKind == JsonValueKind.Number && lvEl.TryGetInt32(out int lvn))
        {
            op.Level = lvn;
        }
        else
        {
            op.Level = null;
        }

        string field = Str(el, "field");
        op.Field = field;
        if (el.TryGetProperty("index", out var ix) && ix.ValueKind == JsonValueKind.Number && ix.TryGetInt32(out int ixn)) op.Index = ixn;
        else if (el.TryGetProperty("param", out var pm) && pm.ValueKind == JsonValueKind.Number && pm.TryGetInt32(out int pmn)) op.Index = pmn;

        string kf = Str(el, "key_field");
        if (kf.Length == 0) kf = Str(el, "keyField");
        if (kf.Length > 0)
        {
            op.KeyField = kf;
            op.KeyValue = (int?)Long(el, "key_value") ?? (int?)Long(el, "keyValue");
        }
        string val = Str(el, "value");
        op.Value = val;
        op.Label = Str(el, "label");
        if (op.Label.Length == 0)
        {
            op.Label = op.Table == "AvatarSkillExcelTable" && op.Index.HasValue
                ? $"技能 {op.Id} {(op.Level.HasValue ? "Lv" + op.Level : "全部等级")} p{op.Index}"
                : $"{op.Table} {op.Id} {op.Field}";
        }
        return op;
    }

    private static string FeatureToTable(string feature)
    {
        return feature.Trim().ToLowerInvariant() switch
        {
            "skill" or "skillparam" or "skills" => "AvatarSkillExcelTable",
            "trace" or "talent" => "AvatarSkillTreeExcelTable",
            "exrank" or "con" or "eidolon" or "rank" => "AvatarRankConfigExcelTable",
            "attr" or "stat" or "promotion" => "AvatarPromotionExcelTable",
            "lc" or "lightcone" or "equip" or "equipment" or "relic" => "EquipmentExcelTable",
            "lcskill" or "lightconeskill" or "equipskill" => "EquipmentSkillExcelTable",
            "equippromotion" or "lcpro" or "lcpromotion" => "EquipmentPromotionExcelTable",
            _ => "",
        };
    }

    private static readonly string[] IdKeys =
    {
        "ID", "Id", "AvatarID", "AvatarId", "SkillID", "SkillId", "PointID", "PointId",
        "RankID", "RankId", "EquipmentID", "EquipmentId",
    };

    private static string Str(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v)) return "";
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString() ?? "",
            JsonValueKind.Number => v.GetRawText(),
            _ => "",
        };
    }

    private static long? Long(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n)) return n;
        if (v.ValueKind == JsonValueKind.String && long.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long n2)) return n2;
        return null;
    }

    // ---------- 校验 ----------

    /// <summary>校验并规范化 ops；不可执行的丢弃并写入 problems。</summary>
    public static List<LuaOp> Validate(IReadOnlyList<LuaOp> ops, LuaCatalog? catalog, LuaProbeResult? probe, List<string> problems)
    {
        var result = new List<LuaOp>();
        foreach (var op in ops)
        {
            string tag = string.IsNullOrEmpty(op.Label) ? $"{op.Table}#{op.Id}" : op.Label;
            if (!LuaScripts.TryNormalizeValue(op.Value, out string val, out string err))
            {
                problems.Add($"{tag}：{err}");
                continue;
            }
            var cand = LuaSchema.Candidate(op.Table);
            if (cand == null)
            {
                problems.Add($"{tag}：未知表 {op.Table}");
                continue;
            }
            if (probe != null)
            {
                var tp = probe.Find(op.Table);
                if (tp == null || !tp.Exists)
                {
                    problems.Add($"{tag}：客户端没有表 {op.Table}");
                    continue;
                }
                if (!string.IsNullOrEmpty(op.Field) && !tp.Has(op.Field))
                {
                    problems.Add($"{tag}：表 {op.Table} 没有字段 {op.Field}");
                    continue;
                }
            }
            if (op.Table == "AvatarSkillExcelTable")
            {
                if (string.IsNullOrEmpty(op.Field)) op.Field = "ParamList";
                if (op.Field == "ParamList" && !op.Index.HasValue)
                {
                    problems.Add($"{tag}：ParamList 需要下标 index");
                    continue;
                }
                if (catalog != null && catalog.Has("AvatarSkillExcelTable"))
                {
                    var rows = catalog.SkillLevels(op.Id);
                    if (rows.Count == 0)
                    {
                        problems.Add($"{tag}：目录里没有技能 {op.Id}");
                        continue;
                    }
                    if (op.Index.HasValue && op.Field == "ParamList")
                    {
                        int maxLen = rows.Max(r => r.GetList("ParamList").Count);
                        if (op.Index < 0 || op.Index >= maxLen)
                        {
                            problems.Add($"{tag}：p{op.Index} 越界（该技能只有 {maxLen} 个参数）");
                            continue;
                        }
                    }
                    if (op.Level.HasValue)
                    {
                        int maxLv = catalog.SkillMaxLevel(op.Id);
                        if (op.Level < 1 || op.Level > maxLv)
                        {
                            problems.Add($"{tag}：等级 {op.Level} 越界（1..{maxLv}）");
                            continue;
                        }
                    }
                }
            }
            else
            {
                if (string.IsNullOrEmpty(op.Field))
                {
                    problems.Add($"{tag}：缺少字段名");
                    continue;
                }
                if ((op.Field == "ParamList" || op.Field == "Param") && !op.Index.HasValue)
                {
                    problems.Add($"{tag}：{op.Field} 需要下标 index");
                    continue;
                }
            }
            // 两键表：AI 只给了 level 时补 key_field/key_value
            string? kf = op.KeyField;
            int? kv = op.KeyValue;
            if (string.IsNullOrEmpty(kf))
            {
                if ((op.Table == "AvatarSkillTreeExcelTable" || op.Table == "EquipmentSkillExcelTable") && op.Level.HasValue)
                {
                    kf = "Level";
                    kv = op.Level;
                }
                else if ((op.Table == "AvatarPromotionExcelTable" || op.Table == "EquipmentPromotionExcelTable") && op.Level.HasValue)
                {
                    kf = "Promotion";
                    kv = op.Level;
                }
            }
            // 数组下标越界检查（有目录时）
            if (op.Index.HasValue && (op.Field == "ParamList" || op.Field == "Param") && catalog != null && catalog.Has(op.Table))
            {
                var row = catalog.Rows(op.Table).FirstOrDefault(r =>
                    r.GetLongAny(IdKeys) == op.Id && (string.IsNullOrEmpty(kf) || r.GetLong(kf) == kv));
                if (row != null)
                {
                    int n = row.GetList(op.Field).Count;
                    if (op.Index < 0 || op.Index >= n)
                    {
                        problems.Add($"{tag}：{op.Field} 下标 {op.Index} 越界（该行只有 {n} 个参数）");
                        continue;
                    }
                }
            }
            var fixedOp = new LuaOp
            {
                Table = op.Table,
                Id = op.Id,
                Level = op.Table == "AvatarSkillExcelTable" ? op.Level : null,
                Field = op.Field,
                Index = op.Index,
                KeyField = kf,
                KeyValue = kv,
                Value = val,
                Label = op.Label,
            };
            result.Add(fixedOp);
        }
        return result;
    }

    public static string BuildScript(IReadOnlyList<LuaOp> ops, string receipt = AiReceipt)
        => LuaScripts.Apply(ops, receipt);
}
