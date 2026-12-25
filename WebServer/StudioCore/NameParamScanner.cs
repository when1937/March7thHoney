using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace HsrStudio.Core;

public sealed class ParamSlot
{
    public long Offset { get; init; }
    public int Length { get; init; }
    public double Value { get; init; }
    /// <summary>同一参数的全部副本偏移（绝对偏移，含主副本）；空 = 只有 Offset 这一份。</summary>
    public long[] Copies { get; init; } = Array.Empty<long>();
}

public sealed class NamedEntry
{
    public string Name { get; init; } = "";
    public long NameOffset { get; init; }
    public List<ParamSlot> Params { get; init; } = new();
}

/// <summary>
/// 「英文名字 + 紧跟若干 FixPoint」结构的通用扫描器。
/// 覆盖：奇缘（Avatar_xxx_00_ExRankNN）、星魂（AvatarRankName_）、光锥（LightCone...）。
/// 逻辑与 Python 端 param_editor.scan / parse_params 一致。
/// </summary>
public static class NameParamScanner
{
    private static readonly Regex AsciiName = new(@"[A-Za-z][A-Za-z0-9_]{5,}", RegexOptions.Compiled);

    public static List<NamedEntry> Scan(byte[] data, Regex filter, int limitParams = 12)
        => Scan(Encoding.Latin1.GetString(data), data, filter, limitParams);

    /// <summary>复用已转换好的 Latin1 字符串，避免多次 21MB→42MB 分配。</summary>
    public static List<NamedEntry> Scan(string s, byte[] data, Regex filter, int limitParams = 12)
    {
        var rows = new List<NamedEntry>();
        foreach (Match m in filter.Matches(s))
        {
            var ps = ParseParams(data, m.Index + m.Length, limitParams);
            if (ps.Count < 2) continue;
            rows.Add(new NamedEntry
            {
                Name = m.Value,
                NameOffset = m.Index,
                Params = ps
            });
        }
        rows.Sort((a, b) => a.NameOffset.CompareTo(b.NameOffset));
        return rows;
    }

    /// <summary>从 pos 开始解一串 FixPoint；遇到下一个名字或异常值就停。</summary>
    public static List<ParamSlot> ParseParams(byte[] data, int pos, int limit = 12)
    {
        var outp = new List<ParamSlot>();

        // 名字后面可能先跟极小值（float 位模式被当 FixPoint 解），跳过
        while (pos < data.Length)
        {
            try
            {
                double v = FixPoint.Decode(data, pos, out int ln);
                if (ln > 8 || Math.Abs(v) > 1e-6) break;
                pos += ln;
            }
            catch { return outp; }
        }

        for (int i = 0; i < limit; i++)
        {
            if (pos >= data.Length) break;
            // 连续 8 个可打印 ASCII → 已经是下一个名字
            if (pos + 8 <= data.Length && IsAllAscii(data, pos, 8)) break;

            double val;
            int len;
            try { val = FixPoint.Decode(data, pos, out len); }
            catch { break; }
            if (len > 8) break;
            if (!(Math.Abs(val) > 1e-6 && Math.Abs(val) < 1e6)) break;

            outp.Add(new ParamSlot { Offset = pos, Length = len, Value = val });
            pos += len;
        }
        return outp;
    }


    /// <summary>
    /// 星魂行专用：参数在行尾 `ff 0f` 标记之前，不紧跟名字。
    /// 做法：从名字往后找「最后一个」`ff 0f`，再从它前面倒推最长的 FixPoint 串。
    /// 放宽点：回溯窗口 256B、允许尾部 2 字节 padding、起点允许 nameEnd+0..2。
    /// 硬约束：起点不得早于名字结尾（否则会把上一行的参数抓过来）。
    /// </summary>
    public static List<ParamSlot> ParseTailParams(byte[] data, int nameEnd, int searchLen = 900)
    {
        int limit = Math.Min(data.Length - 1, nameEnd + searchLen);

        // 上界：下一个 AvatarRankName_ 出现处，绝不跨行
        int rowEnd = limit;
        byte[] nextTag = Encoding.ASCII.GetBytes("AvatarRankName_");
        for (int i = nameEnd; i + nextTag.Length < limit; i++)
        {
            bool hit = true;
            for (int k = 0; k < nextTag.Length; k++)
                if (data[i + k] != nextTag[k]) { hit = false; break; }
            if (hit) { rowEnd = i; break; }
        }

        // 取最后一个 ff 0f（行内可能有嵌套标记）
        int ff = -1;
        for (int i = nameEnd; i < rowEnd - 1; i++)
            if (data[i] == 0xFF && data[i + 1] == 0x0F) ff = i;
        if (ff < 0) return new List<ParamSlot>();

        List<ParamSlot> best = new();
        int lo = Math.Max(nameEnd, ff - 256);

        // 起点允许 nameEnd+0..2 的微调
        for (int startAdjust = 0; startAdjust <= 2; startAdjust++)
        {
            for (int o = lo; o < ff; o++)
            {
                if (o < nameEnd + startAdjust) continue;
                var cur = new List<ParamSlot>();
                int p = o;
                bool ok = true;
                while (p < ff)
                {
                    double v;
                    int ln;
                    try { v = FixPoint.Decode(data, p, out ln); }
                    catch { ok = false; break; }
                    if (ln <= 0 || p + ln > ff) { ok = false; break; }
                    if (!(Math.Abs(v) > 1e-9 && Math.Abs(v) < 1e7)) { ok = false; break; }
                    cur.Add(new ParamSlot { Offset = p, Length = ln, Value = v });
                    p += ln;
                }
                // 允许尾部 2 字节 padding
                if (ok && p >= ff - 2 && cur.Count > best.Count) best = cur;
            }
            if (best.Count > 0) break;   // 有解就不必再试后续微调
        }
        return best;
    }

    private static bool IsAllAscii(byte[] d, int pos, int n)
    {
        for (int i = 0; i < n; i++)
        {
            byte b = d[pos + i];
            if (b < 0x20 || b >= 0x7F) return false;
        }
        return true;
    }
}
