using System.Text;

namespace HsrStudio.Core;

/// <summary>回执中的一行：首个字段是 kind，其余为 key=value。</summary>
public sealed class ReceiptLine
{
    public string Kind { get; init; } = "";
    public Dictionary<string, string> Fields { get; init; } = new(StringComparer.Ordinal);

    public string? Get(string key) => Fields.TryGetValue(key, out var v) ? v : null;

    public int GetInt(string key, int fallback = 0)
        => Fields.TryGetValue(key, out var v) && int.TryParse(v, out int n) ? n : fallback;

    public double GetDouble(string key, double fallback = 0)
        => Fields.TryGetValue(key, out var v) && double.TryParse(v, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : fallback;
}

/// <summary>
/// 回执解析：脚本按 tab 分隔写行，`kind\tk=v\tk=v...`；值里的 tab/换行/反斜杠用 \\t \\n \\\\ 转义。
/// 最后一行固定为 `done\tcount=N`；脚本异常时额外有一行 `error\tmsg=...`。
/// </summary>
public static class LuaReceipt
{
    public static bool HasDone(string text)
    {
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("done\t", StringComparison.Ordinal) || line == "done") return true;
        }
        return false;
    }

    public static List<ReceiptLine> Parse(string text)
    {
        var list = new List<ReceiptLine>();
        if (string.IsNullOrEmpty(text)) return list;
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.Length == 0) continue;
            string[] parts = line.Split('\t');
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 1; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0) continue;
                fields[parts[i][..eq]] = Unescape(parts[i][(eq + 1)..]);
            }
            list.Add(new ReceiptLine { Kind = parts[0], Fields = fields });
        }
        return list;
    }

    public static string Unescape(string s)
    {
        if (s.IndexOf('\\') < 0) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\' && i + 1 < s.Length)
            {
                char n = s[++i];
                switch (n)
                {
                    case 't': sb.Append('\t'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case '\\': sb.Append('\\'); break;
                    default: sb.Append('\\').Append(n); break;
                }
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    /// <summary>取第一条 error 行的 msg；没有返回 null。</summary>
    public static string? ErrorOf(IReadOnlyList<ReceiptLine> lines)
    {
        foreach (var l in lines)
            if (l.Kind == "error") return l.Get("msg") ?? "未知错误";
        return null;
    }
}
