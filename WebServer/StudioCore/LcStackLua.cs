using System.Globalization;
using System.Text;

namespace HsrStudio.Core;

/// <summary>
/// 光锥叠加（Lua 内存版，参考 BV1G7CizSEYL「假如白厄带上所有毁灭光锥」）：
/// 把同命途多个光锥的突破属性逐项求和写回目标光锥（EquipmentPromotionExcelTable），
/// 并把合并后的效果描述写进目标光锥各叠影等级的描述文本（TextmapExcelTable.Text）。
/// 描述合并格式：每条一行「•「光锥名·技能名」：描述」，描述按该光锥自身参数渲染（不再留占位符）。
/// 只改客户端内存，重启还原。
/// </summary>
public static class LcStackLua
{
    /// <summary>把多个来源光锥的某叠影等级描述合并成一段文本（每条一行）。</summary>
    public static string MergeText(IEnumerable<EquipModel> sources, int level)
        => string.Join("\n", sources.Select(s => MergeLine(s, level)));

    public static string MergeLine(EquipModel s, int level)
    {
        var lv = s.AtLevel(level);
        string desc = lv == null ? "" : lv.Desc();
        string title = string.IsNullOrWhiteSpace(s.SkillName) ? s.Name : s.Name + "·" + s.SkillName;
        return $"•「{title}」：{desc}";
    }

    /// <summary>多个来源光锥在某晋阶档的某个突破字段求和（来源缺该档行按 0 计），四舍五入到 4 位小数。</summary>
    public static double SumField(IReadOnlyList<EquipModel> sources, int promo, string field)
    {
        double sum = 0;
        foreach (var s in sources)
        {
            var row = s.Promotions.FirstOrDefault(r => (r.GetLong("Promotion") ?? 0) == promo);
            if (row != null) sum += row.GetDouble(field) ?? 0;
        }
        return Math.Round(sum, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>满级预览：合计（基础 + 成长 ×(等级-1)）。</summary>
    public static double MaxLevelValue(IReadOnlyList<EquipModel> sources, int promo,
                                       string baseField, string addField, int maxLv)
    {
        double b = SumField(sources, promo, baseField);
        double a = SumField(sources, promo, addField);
        return Math.Round(b + a * Math.Max(0, maxLv - 1), 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// 从目录原值求和（EquipmentPromotionExcelTable 的 Original 快照）——与当前行里已被写回的值无关，
    /// 所以重复点「写回叠加」结果一致（不会把上次叠加的和再加一遍）。
    /// </summary>
    public static double SumField(WorkbenchData data, IReadOnlyList<EquipModel> sources, int promo, string field)
    {
        double sum = 0;
        foreach (var s in sources)
        {
            string? raw = data.Original("EquipmentPromotionExcelTable", s.Id, promo, field, null);
            if (raw != null && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) sum += v;
        }
        return Math.Round(sum, 4, MidpointRounding.AwayFromZero);
    }

    /// <summary>按目录原值求和的满级预览（基础 + 成长 ×(等级-1)）。</summary>
    public static double MaxLevelValue(WorkbenchData data, IReadOnlyList<EquipModel> sources, int promo,
                                       string baseField, string addField, int maxLv)
    {
        double b = SumField(data, sources, promo, baseField);
        double a = SumField(data, sources, promo, addField);
        return Math.Round(b + a * Math.Max(0, maxLv - 1), 4, MidpointRounding.AwayFromZero);
    }

    public static string Num(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    public sealed class TextSet
    {
        public int Level;
        public string Hash = "";
        public int OldLen;
        public int NewLen;
        public bool Ok;
        public string Note = "";
    }

    /// <summary>
    /// 生成写入 Textmap 的 Lua 脚本：对目标光锥技能（EquipmentSkillExcelTable.GetData(skillId, lv)）的每个叠影等级，
    /// 取 row.SkillDesc 指向的 Textmap 行，把 .Text 设为给定文本，写完重读校验，失败自动回滚。
    /// 回执行：`text\tlv=..\thash=..\toldlen=..\tnewlen=..\tok=true|false\tnote=..` + `done\tcount=..\ttotal=..`。
    /// </summary>
    public static string BuildTextScript(string receipt, long skillId, IReadOnlyList<(int Level, string Text)> items)
    {
        var sb = new StringBuilder();
        sb.AppendLine(LuaScripts.CommonHeader(receipt));
        sb.AppendLine("local SKILL = " + skillId.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("local ITEMS = {");
        foreach (var (lv, text) in items)
        {
            sb.Append("  { lv = ").Append(lv.ToString(CultureInfo.InvariantCulture))
              .Append(", text = \"").Append(LuaScripts.EscapeLua(text)).AppendLine("\" },");
        }
        sb.AppendLine("}");
        sb.AppendLine("""
local ok, err = pcall(function()
    local T = CS.RPG.GameCore.EquipmentSkillExcelTable
    local TM = CS.RPG.GameCore.TextmapExcelTable
    local done = 0
    for _, it in ipairs(ITEMS) do
        local ok1, e1 = pcall(function()
            local row = T.GetData(SKILL, it.lv)
            if row == nil then error("没有技能行 lv=" .. tostring(it.lv)) end
            local tid = row.SkillDesc
            if tid == nil then error("SkillDesc 为空 lv=" .. tostring(it.lv)) end
            local tr = TM.GetData(tid)
            if tr == nil then error("没有 Textmap 行 " .. tostring(tid)) end
            local old = tostring(tr.Text)
            local okS, es = pcall(function() tr.Text = it.text end)
            local after = tostring(TM.GetData(tid).Text)
            local good = okS and (after == it.text)
            if not good then pcall(function() tr.Text = old end) end
            add("text\tlv=" .. tostring(it.lv) .. "\thash=" .. esc(tostring(tid)) .. "\toldlen=" .. tostring(#old) ..
                "\tnewlen=" .. tostring(#it.text) .. "\tok=" .. tostring(good) .. "\tnote=" .. esc(es or ""))
            if good then done = done + 1 end
        end)
        if not ok1 then
            add("text\tlv=" .. tostring(it.lv) .. "\tok=false\tnote=" .. esc(e1))
        end
    end
    add("done\tcount=" .. tostring(done) .. "\ttotal=" .. tostring(#ITEMS))
end)
if not ok then
    add("error\tmsg=" .. esc(err))
    add("done\tcount=0\ttotal=" .. tostring(#ITEMS))
end
flush()
""");
        return sb.ToString();
    }

    public static List<TextSet> ParseTextSets(IReadOnlyList<ReceiptLine> lines)
    {
        var list = new List<TextSet>();
        foreach (var l in lines)
        {
            if (l.Kind != "text") continue;
            list.Add(new TextSet
            {
                Level = l.GetInt("lv"),
                Hash = l.Get("hash") ?? "",
                OldLen = l.GetInt("oldlen"),
                NewLen = l.GetInt("newlen"),
                Ok = (l.Get("ok") ?? "") == "true",
                Note = l.Get("note") ?? "",
            });
        }
        return list;
    }
}
