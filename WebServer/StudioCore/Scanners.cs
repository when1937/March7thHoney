using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HsrStudio.Core;

public sealed class TableItem
{
    public string Title { get; init; } = "";
    public override string ToString() => Title;
    public string Sub { get; init; } = "";
    public long Offset { get; init; }
    public List<ParamSlot> Params { get; init; } = new();
    public string? Extra { get; init; }
}

public sealed class TableData
{
    public string ContainerMd5 { get; init; } = "";
    public List<TableItem> Items { get; init; } = new();
    public string Note { get; init; } = "";
}

/// <summary>各类表的具体扫描器。</summary>
public static class Scanners
{
    // ---------------------------------------------------------------- 行迹
    public static TableData Trace(DesignData dd, int avatarId, int levelFilter = 0)
    {
        var got = AttrLocator.FindContainer(dd) ?? throw new InvalidOperationException("找不到容器");
        byte[] d = got.Data;
        var items = new List<TableItem>();

        var suffixes = Enumerable.Range(1, 40)
            .Concat(Enumerable.Range(101, 40))
            .Concat(Enumerable.Range(201, 40));

        foreach (int suf in suffixes)
        {
            int pid = avatarId * 1000 + suf;
            byte[] pat = FixPoint.Varint(pid);
            foreach (long hit in DesignData.FindAll(d, pat))
            {
                int i = (int)hit;
                // 后面紧跟 Level（1~15）再跟 AvatarID
                byte[] aid = FixPoint.Varint(avatarId);
                int lv = -1, lvOff = -1;
                for (int skip = 1; skip <= 4; skip++)
                {
                    int o = i + pat.Length + skip;
                    if (o + 4 > d.Length) break;
                    int cand = d[i + pat.Length + (skip - 1)];
                    if (cand < 1 || cand > 15) continue;
                    // 往后 1~4 字节内出现 AvatarID 就算命中
                    for (int s2 = 0; s2 <= 3; s2++)
                    {
                        if (o + s2 + aid.Length > d.Length) break;
                        bool match = true;
                        for (int k = 0; k < aid.Length; k++)
                            if (d[o + s2 + k] != aid[k]) { match = false; break; }
                        if (match) { lv = cand; lvOff = i + pat.Length + (skip - 1); break; }
                    }
                    if (lv > 0) break;
                }

                var ps = NameParamScanner.ParseParams(d, i + pat.Length + 6, 8);
                if (levelFilter > 0 && lv != levelFilter) continue;
                items.Add(new TableItem
                {
                    Title = $"PointID {pid}",
                    Sub = lv > 0 ? $"Lv{lv} · 0x{i:X}" : $"0x{i:X}",
                    Offset = i,
                    Params = ps,
                    Extra = lvOff > 0 ? $"Lv@{lvOff}" : null
                });
            }
        }

        return new TableData
        {
            ContainerMd5 = got.Md5,
            Items = items.OrderBy(x => x.Title).ThenBy(x => x.Offset).ToList(),
            Note = "行头 = PointID(varint) + Level + AvatarID + PointType + MaxLevel；参数区在图标串之前"
        };
    }

    // ---------------------------------------------------------------- 技能参数
    public static TableData Skill(DesignData dd, int skillId, int minParams = 0)
    {
        var got = AttrLocator.FindContainer(dd) ?? throw new InvalidOperationException("找不到容器");
        byte[] d = got.Data;
        var items = new List<TableItem>();
        byte[] pat = FixPoint.Varint(skillId);

        foreach (long hit in DesignData.FindAll(d, pat).Take(200))
        {
            int i = (int)hit;
            // 技能行：leb(技能号) + 8B 指纹 + 等级 + ... + 参数区
            // 这里把后面 64 字节内的 FixPoint 全解出来，交给人工判断
            var ps = new List<ParamSlot>();
            int p = i + pat.Length;
            // 跳过指纹段（8 字节）和等级 / 标记
            // 参数区起点不固定（技能号后跟 8B 指纹 + 等级 + 图标串），
            // 之前只试 16 字节，导致 58 条全部解析失败。放到 64 字节，并允许 1 个参数起步。
            for (int skip = 0; skip < 64 && p < d.Length; skip++)
            {
                int start = i + pat.Length + skip;
                if (start >= d.Length) break;
                var cand = NameParamScanner.ParseParams(d, start, 10);
                if (cand.Count >= 1)
                {
                    bool plausible = cand.All(c => Math.Abs(c.Value) < 1e6 && Math.Abs(c.Value) > 1e-6);
                    // 至少一个值要"像技能参数"：不是 0/1 这种标记位
                    bool meaningful = cand.Any(c => Math.Abs(c.Value) > 0.01);
                    if (plausible && meaningful) { ps = cand; p = start; break; }
                }
            }

            if (minParams > 0 && ps.Count < minParams) continue;
            items.Add(new TableItem
            {
                Title = $"技能 {skillId}",
                Sub = ps.Count > 0 ? $"0x{i:X} · {ps.Count} 个参数" : $"0x{i:X}",
                Offset = i,
                Params = ps
            });
        }

        return new TableData
        {
            ContainerMd5 = got.Md5,
            Items = items,
            Note = "技能行的参数区在「技能号 + 8 字节指纹 + 等级」之后；同一技能有多份副本，数值应一致"
        };
    }

    // ---------------------------------------------------------------- 技能效果
    public static TableData Effect(DesignData dd, string avatarName, int minFixed = 0)
    {
        // 候选记录：含 Avatar_xxx_00_ 的所有记录，逐个试，取「合法表达式最多」的那条
        var cands = FindCandidateRecords(dd, avatarName);
        if (cands.Count == 0)
            throw new InvalidOperationException($"没找到 {avatarName} 的记录");

        List<DynamicFloat> exprs = new();
        DataEntry rec = default!;
        string md5 = "";
        foreach (var (m, r, d) in cands)
        {
            var got = DynamicFloat.ScanRange(d, r.Offset, r.Offset + r.Size);
            if (got.Count > exprs.Count)
            {
                exprs = got;
                rec = r;
                md5 = m;
            }
            if (exprs.Count >= 20) break;
        }
        if (exprs.Count == 0)
            throw new InvalidOperationException($"记录里没扫到可改的表达式（{avatarName}）");

        var items = new List<TableItem>();

        foreach (var e in exprs.Where(x => x.Fixed.Count > minFixed
                                        && x.Fixed.All(f => Math.Abs(f) > 1e-4 && Math.Abs(f) < 1e6)
                                        && x.End > x.Start))
        {
            items.Add(new TableItem
            {
                Title = e.Render(),
                Sub = $"0x{e.Start:X} · {e.End - e.Start}B",
                Offset = e.Start,
                Params = e.Fixed.Select((v, idx) => new ParamSlot
                {
                    Offset = e.FixedOffsets[idx],
                    Length = 0,
                    Value = v
                }).ToList()
            });
        }

        dd.TrimCache();
        return new TableData
        {
            ContainerMd5 = md5,
            Items = items,
            Note = $"能力记录 0x{rec.Offset:X}（{rec.Size:N0}B）里的动态表达式；fixed 里的常量就是可改的效果数值"
        };
    }

    /// <summary>列出包含该角色能力名的所有记录（按记录大小降序），供上层挑表达式最多的那条。</summary>
    private static List<(string Md5, DataEntry Rec, byte[] Data)> FindCandidateRecords(
        DesignData dd, string avatarName)
    {
        // 只认「名字出现在记录开头 4KB 内」的记录：那才是这个角色的能力主记录。
        // 别用「记录里任意位置出现过」——大表里会引用到别人的名字，会把测试数据当角色数据。
        byte[] needle = System.Text.Encoding.ASCII.GetBytes($"Avatar_{avatarName}_00_Skill");
        byte[] needle2 = System.Text.Encoding.ASCII.GetBytes($"Avatar_{avatarName}_00_ExRank");
        var idx = dd.ReadIndex();
        var outp = new List<(string, DataEntry, byte[])>();

        long budget = 64L * 1024 * 1024;   // 最多读 64MB 容器，别一次吃掉 200MB
        long used = 0;
        foreach (var c in dd.Containers())
        {
            if (used > budget) break;
            used += c.Size;
            byte[] data = dd.Container(c.Md5);
            var fe = DesignData.LocateFileEntry(idx, c.Md5);

            foreach (var nd in new[] { needle, needle2 })
            {
                foreach (long h in DesignData.FindAll(data, nd, 0))
                {
                    var rec = fe.Entries.FirstOrDefault(x => x.Offset <= h && h < x.Offset + x.Size);
                    if (rec == null) continue;
                    if (rec.Size < 20_000 || rec.Size > 60_000) continue;
                    if (h - rec.Offset > 4096) continue;      // 必须在记录头部
                    if (outp.Any(x => x.Item2.Offset == rec.Offset)) continue;
                    outp.Add((c.Md5, rec, data));
                }
            }
        }
        return outp.OrderByDescending(x => x.Item2.Size).Take(24).ToList();
    }

    // ---------------------------------------------------------------- 名字类（奇缘 / 星魂 / 光锥）
    public static TableData Named(DesignData dd, string kind, string? keyword = null, string? idPrefix = null)
    {
        var got = AttrLocator.FindContainer(dd) ?? throw new InvalidOperationException("找不到容器");
        byte[] d = got.Data;

        Regex rx = kind switch
        {
            "exrank" => new Regex(@"Avatar_[A-Za-z0-9]+_\d\d_ExRank\d+", RegexOptions.Compiled),
            "rank" => new Regex(@"AvatarRankName_\d+", RegexOptions.Compiled),
            "lc" => new Regex(@"LightCone_\d+|Equipment_[A-Za-z0-9_]+", RegexOptions.Compiled),
            _ => new Regex(@"Avatar_\w+", RegexOptions.Compiled)
        };

        // Latin1 只转一次，两个分支共用
        string text = System.Text.Encoding.Latin1.GetString(d);

        List<NamedEntry> rows;
        int parsed = 0, unparsed = 0;
        if (kind == "rank")
        {
            // 星魂的参数在行尾 ff 0f 之前，不能用「名字 + 紧跟参数」的通用模型
            rows = new List<NamedEntry>();
            foreach (Match m in rx.Matches(text))
            {
                var ps = NameParamScanner.ParseTailParams(d, m.Index + m.Length);
                if (ps.Count > 0) parsed++; else unparsed++;
                // 解不出参数也照样进列表，别静默丢掉
                rows.Add(new NamedEntry
                {
                    Name = m.Value,
                    NameOffset = m.Index,
                    Params = ps
                });
            }
            rows.Sort((a, b) => a.NameOffset.CompareTo(b.NameOffset));
        }
        else
        {
            rows = NameParamScanner.Scan(text, d, rx);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
            rows = rows.Where(r => r.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(idPrefix))
            rows = rows.Where(r => r.Name.Contains(idPrefix, StringComparison.Ordinal)).ToList();

        string note = kind == "rank"
            ? $"全库 {parsed + unparsed} 个星魂条目（{parsed} 个解析出参数，{unparsed} 个未解析）；当前显示 {rows.Count} 条"
              + (unparsed > 0 ? "。未解析的照样列出，只是没有可改的数值" : "")
            : "名字后面的连续 FixPoint 就是这张表这一行的数值";

        return new TableData
        {
            ContainerMd5 = got.Md5,
            Items = rows.Select(r => new TableItem
            {
                Title = r.Name,
                Sub = r.Params.Count > 0
                    ? $"0x{r.NameOffset:X} · {r.Params.Count} 参数"
                    : $"0x{r.NameOffset:X} · 参数未解析",
                Offset = r.NameOffset,
                Params = r.Params
            }).ToList(),
            Note = note
        };
    }
}
