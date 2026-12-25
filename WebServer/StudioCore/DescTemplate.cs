using System.Globalization;
using System.Text.RegularExpressions;

namespace HsrStudio.Core;

/// <summary>
/// 描述模板渲染：把技能/星魂/奇缘/光锥描述里的 <c>#N[i]</c> / <c>#N[f1]</c> / <c>#N[i]%</c> 等占位符
/// 按参数表代入，并剥掉富文本标签。规则与客户端文本一致：
///   [i]  → 最多 2 位小数去尾零（带 % 时先 ×100 再格式化，后跟 %）
///   [f1] → 固定 1 位小数（带 % 时先 ×100）
///   [f2] → 固定 2 位小数（带 % 时先 ×100）
/// 缺省格式按 [i] 处理；越界/非法参数保留占位符原文。
/// </summary>
public static class DescTemplate
{
    private static readonly Regex Placeholder = new(@"#(\d+)(?:\[([^\]]+)\])?(%?)", RegexOptions.Compiled);
    private static readonly Regex Tag = new(@"<[^>]+>", RegexOptions.Compiled);

    /// <summary>用数值参数渲染描述；overrides 按 0 基下标覆盖参数（用于输入框实时预览）。</summary>
    public static string Render(string? template, IReadOnlyList<double> paramList,
        IReadOnlyDictionary<int, double>? overrides = null)
    {
        if (string.IsNullOrEmpty(template)) return "（无描述）";
        string s = Placeholder.Replace(template, m =>
        {
            int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) - 1;
            string fmt = m.Groups[2].Success ? m.Groups[2].Value.Trim().ToLowerInvariant() : "i";
            bool pct = m.Groups[3].Value.Length > 0;
            double v;
            if (overrides != null && overrides.TryGetValue(n, out double ov)) v = ov;
            else if (n >= 0 && n < paramList.Count) v = paramList[n];
            else return m.Value;
            if (double.IsNaN(v) || double.IsInfinity(v)) return m.Value;
            return Format(v, fmt, pct);
        });
        return Clean(s);
    }

    /// <summary>用目录里导出的字符串参数（ParamList / Param，竖线分隔）渲染。</summary>
    public static string Render(string? template, IReadOnlyList<string> paramList,
        IReadOnlyDictionary<int, string>? overrides = null)
    {
        var nums = new List<double>(paramList.Count);
        foreach (var p in paramList) nums.Add(Parse(p));
        IReadOnlyDictionary<int, double>? ov = null;
        if (overrides != null && overrides.Count > 0)
        {
            var d = new Dictionary<int, double>();
            foreach (var kv in overrides) d[kv.Key] = Parse(kv.Value);
            ov = d;
        }
        return Render(template, nums, ov);
    }

    /// <summary>解析目录字符串为 double（解析失败返回 NaN，渲染时保留占位符）。</summary>
    public static double Parse(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return double.NaN;
        return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
            ? d : double.NaN;
    }

    /// <summary>把竖线分隔的数组字段解析成字符串列表（空串返回空列表）。</summary>
    public static List<string> SplitList(string? raw)
    {
        var list = new List<string>();
        if (string.IsNullOrEmpty(raw)) return list;
        foreach (var part in raw.Split('|')) list.Add(part);
        return list;
    }

    /// <summary>单值格式化（带 % 时先 ×100，并在数值后输出 %）。</summary>
    public static string Format(double v, string fmt, bool pct)
    {
        if (pct) v *= 100.0;
        string s;
        switch (fmt)
        {
            case "f0": s = v.ToString("F0", CultureInfo.InvariantCulture); break;
            case "f1": s = v.ToString("F1", CultureInfo.InvariantCulture); break;
            case "f2": s = v.ToString("F2", CultureInfo.InvariantCulture); break;
            case "f3": s = v.ToString("F3", CultureInfo.InvariantCulture); break;
            case "i":
            default:
                s = Trim(v, 2);
                break;
        }
        return pct ? s + "%" : s;
    }

    private static string Trim(double v, int decimals)
    {
        double r = Math.Round(v, decimals, MidpointRounding.AwayFromZero);
        string s = r.ToString("0." + new string('#', Math.Max(1, decimals)), CultureInfo.InvariantCulture);
        if (s == "-0") s = "0";
        return s;
    }

    /// <summary>剥掉富文本标签，把字面 \n 换成换行。</summary>
    public static string Clean(string text)
    {
        string s = text.Replace("\\n", "\n").Replace("\\r", "");
        s = Tag.Replace(s, "");
        s = s.Replace("&nbsp;", " ");
        return s;
    }

    /// <summary>模板里每个占位符代入后的 (原文, 渲染值)，用于「额外效果」提示。</summary>
    public static List<(string Raw, string Rendered)> PlaceholderValues(string? template, IReadOnlyList<double> paramList)
    {
        var list = new List<(string, string)>();
        if (string.IsNullOrEmpty(template)) return list;
        foreach (Match m in Placeholder.Matches(template))
        {
            int n = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) - 1;
            string fmt = m.Groups[2].Success ? m.Groups[2].Value.Trim().ToLowerInvariant() : "i";
            bool pct = m.Groups[3].Value.Length > 0;
            if (n < 0 || n >= paramList.Count) { list.Add((m.Value, "越界")); continue; }
            double v = paramList[n];
            if (double.IsNaN(v) || double.IsInfinity(v)) { list.Add((m.Value, "?")); continue; }
            list.Add((m.Value, Format(v, fmt, pct)));
        }
        return list;
    }

    /// <summary>模板里引用到的参数下标（0 基，去重升序），用于「额外效果」提示。</summary>
    public static List<int> ReferencedIndices(string? template)
    {
        var set = new SortedSet<int>();
        if (!string.IsNullOrEmpty(template))
        {
            foreach (Match m in Placeholder.Matches(template))
            {
                if (int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > 0)
                    set.Add(n - 1);
            }
        }
        return set.ToList();
    }
}
