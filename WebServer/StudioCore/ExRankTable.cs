using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace HsrStudio.Core;

/// <summary>奇缘星魂表里的一个参数：原值、容器内偏移与编码字节。</summary>
public sealed class ExRankParam
{
    public int Index { get; init; }
    public double Value { get; init; }
    /// <summary>在容器文件里的绝对偏移。</summary>
    public long FileOffset { get; init; }
    public int Length { get; init; }
    public byte[] Bytes { get; init; } = Array.Empty<byte>();
}

/// <summary>奇缘星魂的一行（景元 120401 / 丹恒•饮月 121301 / 黄泉 130801）。</summary>
public sealed class ExRankRow
{
    public int RankId { get; init; }
    public int AvatarId { get; init; }
    public string NameKey { get; init; } = "";
    public string DescKey { get; init; } = "";
    public string Ability { get; init; } = "";
    public List<ExRankParam> Params { get; init; } = new();
}

/// <summary>
/// 客户端奇缘星魂表（DesignData 四层链里哈希 0xBE87ED6D001C3C59 的 966 字节记录）。
/// 这张表没有导出给 Lua（xLua 层没有 AvatarExRankExcelTable），只能读本地 DesignData；
/// 写盘走 ChainWriter.ApplyEdits（备份 → 新容器 → 新索引 → 校验 → 清单 → 指针）。
///
/// 记录结构（实测 4.7 客户端）：
///   [行 0] 前缀 varint、RankID varint、AvatarID varint、哈希 varint、
///          长度前缀字符串 AvatarExRankName_&lt;RankID&gt;、AvatarExRankDesc_&lt;RankID&gt;、
///          若干哈希、图标/prefab 路径（长度前缀字符串）、0x02、
///          能力名（长度前缀字符串，如 Avatar_Acheron_00_ExRank01）、
///          1 字节 = 参数个数 × 2、若干个 FixPoint（zigzag varint ÷ 2^33，连续排列）、
///          尾部 8 字节；随后是下一行。
/// 参数值 = 行里 Param 数组，按 rank_id = avatar_id × 100 + 1 对应角色奇缘星魂 1 阶。
/// </summary>
public sealed class ExRankTable
{
    public const ulong RecordHash = 0xBE87ED6D001C3C59UL;
    private const double Scale = 8589934592.0; // 2^33

    private static readonly Regex NameRe = new(@"AvatarExRankName_(\d+)", RegexOptions.Compiled);
    private static readonly Regex AbilityRe = new(@"Avatar_[A-Za-z0-9]+_\d\d_ExRank\d+", RegexOptions.Compiled);

    public string ContainerMd5 { get; private set; } = "";
    public long EntryOffset { get; private set; }
    public int EntrySize { get; private set; }
    public byte[] Record { get; private set; } = Array.Empty<byte>();
    public List<ExRankRow> Rows { get; private set; } = new();

    public ExRankRow? ByRankId(int rankId)
    {
        foreach (var r in Rows)
            if (r.RankId == rankId) return r;
        return null;
    }

    /// <summary>在 DesignData 四层链里找 0xBE87ED6D001C3C59 记录并解析；找不到返回 null。</summary>
    public static ExRankTable? Load(DesignData dd)
    {
        if (dd == null) return null;
        List<(string Md5, long Size)> containers;
        try { containers = dd.Containers(); } catch { return null; }
        foreach (var (md5, _) in containers)
        {
            FileEntry? fe;
            try { fe = dd.Locate(md5); } catch { continue; }
            if (fe == null) continue;
            DataEntry? entry = null;
            foreach (var e in fe.Entries)
                if (e.Hash == RecordHash) { entry = e; break; }
            if (entry == null) continue;
            byte[] data;
            try { data = dd.Container(md5); } catch { continue; }
            if (entry.Offset < 0 || entry.Size <= 0 || entry.Offset + entry.Size > data.Length) continue;
            var t = new ExRankTable
            {
                ContainerMd5 = md5,
                EntryOffset = entry.Offset,
                EntrySize = entry.Size,
                Record = data.AsSpan((int)entry.Offset, entry.Size).ToArray(),
            };
            t.Parse();
            if (t.Rows.Count > 0) return t;
        }
        return null;
    }

    /// <summary>从指定游戏数据目录加载（自动 RelaxLocate 修正目录）。</summary>
    public static ExRankTable? LoadFromDir(string dir, out string actualDir)
    {
        actualDir = GamePath.RelaxLocate(dir) ?? "";
        if (actualDir.Length == 0) return null;
        try
        {
            var dd = new DesignData(actualDir);
            return Load(dd);
        }
        catch { return null; }
    }

    private void Parse()
    {
        var rec = Record;
        int size = rec.Length;
        var text = Encoding.Latin1.GetString(rec);
        var names = NameRe.Matches(text);
        var abis = AbilityRe.Matches(text);
        for (int i = 0; i < names.Count; i++)
        {
            var nm = names[i];
            if (!int.TryParse(nm.Groups[1].Value, out int rankId)) continue;
            int nextName = i + 1 < names.Count ? names[i + 1].Index : size;
            Match? abi = null;
            foreach (Match a in abis)
            {
                if (a.Index > nm.Index && a.Index < nextName) { abi = a; break; }
            }
            if (abi == null) continue;
            var row = new ExRankRow
            {
                RankId = rankId,
                AvatarId = rankId / 100,
                NameKey = nm.Value,
                DescKey = $"AvatarExRankDesc_{rankId}",
                Ability = abi.Value,
            };
            int p = abi.Index + abi.Length;
            if (p < size)
            {
                int count = rec[p] / 2;
                int q = p + 1;
                for (int k = 0; k < count && q < size; k++)
                {
                    if (!TryDecode(rec, q, size - q, out double v, out int len)) break;
                    row.Params.Add(new ExRankParam
                    {
                        Index = k,
                        Value = v,
                        FileOffset = EntryOffset + q,
                        Length = len,
                        Bytes = rec.AsSpan(q, len).ToArray(),
                    });
                    q += len;
                }
            }
            Rows.Add(row);
        }
    }

    /// <summary>解码一个 FixPoint：zigzag LEB128 ÷ 2^33。</summary>
    public static bool TryDecode(byte[] data, int offset, int avail, out double value, out int len)
    {
        value = 0;
        len = 0;
        ulong acc = 0;
        int shift = 0;
        int max = Math.Min(avail, 10);
        for (int i = 0; i < max; i++)
        {
            byte b = data[offset + i];
            acc |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                len = i + 1;
                long z = (long)(acc >> 1) ^ -(long)(acc & 1);
                value = z / Scale;
                return true;
            }
            shift += 7;
            if (shift >= 64) break;
        }
        return false;
    }

    /// <summary>编码一个 FixPoint（与 TryDecode 互逆）。</summary>
    public static byte[] Encode(double value)
    {
        long v = (long)Math.Round(value * Scale);
        ulong z = v >= 0 ? (ulong)v * 2UL : (ulong)(-v) * 2UL - 1UL;
        var bytes = new List<byte>(8);
        do
        {
            byte b = (byte)(z & 0x7F);
            z >>= 7;
            if (z != 0) b |= 0x80;
            bytes.Add(b);
        } while (z != 0);
        return bytes.ToArray();
    }

    /// <summary>
    /// 写一个参数到游戏目录（走 ChainWriter：备份 → 新容器 → 新索引 → 校验 → 清单 → 指针）。
    /// 变长时由 ChainWriter 重建记录并更新索引里的偏移/大小。
    /// </summary>
    public static ChainWriter.ApplyResult WriteParam(
        DesignData dd, ExRankTable table, ExRankRow row, int paramIndex, double value)
    {
        if (paramIndex < 0 || paramIndex >= row.Params.Count)
            throw new ArgumentOutOfRangeException(nameof(paramIndex));
        var p = row.Params[paramIndex];
        byte[] nb = Encode(value);
        if (p.Bytes.AsSpan().SequenceEqual(nb))
            throw new InvalidOperationException("新值和原值相同，不需要写盘。");
        var op = new ChainWriter.EditOp
        {
            RecordOffset = table.EntryOffset,
            AtInRecord = (int)(p.FileOffset - table.EntryOffset),
            OldBytes = p.Bytes,
            NewBytes = nb,
        };
        string note = $"奇缘星魂 {row.Ability} p{paramIndex} {p.Value:0.######} → {value:0.######}";
        return ChainWriter.ApplyEdits(dd, table.ContainerMd5, new[] { op }, note);
    }
}
