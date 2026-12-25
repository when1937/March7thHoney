using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace HsrStudio.Core;

/// <summary>
/// 光锥叠加（参考 BV1G7CizSEYL「假如白厄带上所有毁灭光锥」）：
///   1. 属性：把目标光锥晋级表 7 行的 6 项 FixPoint 改成同命途全部光锥对应行之和 → 满级 HP/ATK/DEF = 全部之和。
///   2. 描述：把目标光锥 5 条技能行的描述键 (f4,f5) 指向文本容器里的一个「供体」条目，并把合并后的文本写进去
///      （文本容器等长覆盖：区 1 与区 2 的长度、偏移全部不变，只换文本字节）。
///
/// 表结构（Excel 容器 90e436ee…）：
///   显示表 0x2C6B898E90D17574：行标记 f7 ff 1f + [lcid, 1, 名A, 名B, 稀有度×2, 命途×2, 6, 5, 档位(1/2/3), lcid, x, y, 0]
///   晋级表 0xB47F3124A4C81962：头 0, 2408, 4085；每光锥 7 行（promo0..promo5 尾 4079，promo6 尾 4085）
///       promo0: lcid + 9 个整数 + 6×FixPoint + 4079
///       promo1..5: lcid + 13 个整数 + 6×FixPoint + 4079
///       promo6: lcid + [6, 0, 5, 80] + 6×FixPoint (+4085)
///   技能表 0x482B13FBF3BAEBEE：头 0, 1720, 127；行 = lcid f2 f3 f4 f5 lv slen "Ability&lt;id&gt;" X params… 127
/// 文本容器 2992a81e50e9f57b177c31317600ada3（cn 子目录）：区 1 条目 &lt;len&gt;&lt;utf8&gt;&lt;tag&gt;&lt;a&gt;&lt;b&gt;
/// </summary>
public static class LightConeStack
{
    public const ulong DisplayHash = 0x2C6B898E90D17574UL;
    public const ulong StatsHash = 0xB47F3124A4C81962UL;
    public const ulong SkillHash = 0x482B13FBF3BAEBEEUL;
    public const string TextContainerMd5 = "2992a81e50e9f57b177c31317600ada3";

    private static readonly Dictionary<int, string> PathNames = new()
    {
        [2] = "毁灭", [4] = "巡猎", [6] = "智识", [8] = "同谐", [10] = "虚无",
        [12] = "存护", [14] = "丰饶", [16] = "记忆", [18] = "欢愉",
    };

    public static string PathName(int path2) => PathNames.TryGetValue(path2, out var s) ? s : $"命途{path2}";

    /// <summary>一个光锥的三张表原始值。</summary>
    public sealed class LcInfo
    {
        public int Id;
        public string Name = "";
        public int Rarity;          // 3 / 4 / 5
        public int Path;            // 命途×2（2=毁灭 … 18=欢愉）
        public string PathName = "";
        public long NameA, NameB;

        // 晋级表：7 行 × 6 项（[基础HP, HP成长, 基础ATK, ATK成长, 基础DEF, DEF成长]）
        public readonly double[][] Promo = new double[7][];
        public readonly int[] PromoFpStart = new int[7];
        public readonly int[] PromoFpLen = new int[7];

        // 技能表：5 行（lv 1..5）
        public readonly int[] SkillF2Start = new int[5];
        public readonly int[] SkillF2Len = new int[5];
        public readonly int[] SkillF3Start = new int[5];
        public readonly int[] SkillF3Len = new int[5];
        public readonly int[] SkillF4Start = new int[5];
        public readonly int[] SkillF4Len = new int[5];
        public readonly int[] SkillF5Start = new int[5];
        public readonly int[] SkillF5Len = new int[5];
        public readonly long[] SkillNameA = new long[5];
        public readonly long[] SkillNameB = new long[5];
        public readonly long[] SkillDescA = new long[5];
        public readonly long[] SkillDescB = new long[5];
        public readonly string[] SkillNames = new string[5];
        public string Desc = "";

        public double Hp80 => Promo[6][0] + Promo[6][1] * 79;
        public double Atk80 => Promo[6][2] + Promo[6][3] * 79;
        public double Def80 => Promo[6][4] + Promo[6][5] * 79;

        public string Label => $"{Id}  {Name} · {PathName} · {Rarity}★";
    }

    public readonly struct TextEntry
    {
        public readonly int Len;
        public readonly int Start;
        public readonly long A;
        public readonly long B;
        public TextEntry(int len, int start, long a, long b)
        {
            Len = len; Start = start; A = a; B = b;
        }
    }

    /// <summary>读表结果：三张表 + 文本容器解析结果（只读快照）。</summary>
    public sealed class LcData
    {
        public string ExcelMd5 = "";
        public long StatsOff, SkillOff;
        public byte[] ExcelRaw = Array.Empty<byte>();
        public byte[] StatsRec = Array.Empty<byte>();
        public byte[] SkillRec = Array.Empty<byte>();
        public byte[] TextRaw = Array.Empty<byte>();
        public string TextMd5 = TextContainerMd5;
        public int TextSec1End;
        public List<LcInfo> All = new();
        public Dictionary<int, LcInfo> ById = new();
        public List<TextEntry> Texts = new();
        public Dictionary<(long, long), TextEntry> TextMap = new();

        public string GetText(long a, long b)
        {
            if (!TextMap.TryGetValue((a, b), out var e)) return "";
            return Encoding.UTF8.GetString(TextRaw, e.Start, e.Len);
        }
    }

    // ================================================================ 读表
    /// <summary>
    /// 文本容器在 cn 子目录里（文件名是 md5）。写盘后 md5 会变，所以：
    /// 优先取「当前索引里引用的」cn 容器；一个都对不上就报索引/磁盘不一致，不再盲取最大文件。
    /// </summary>
    public static string FindTextContainer(DesignData dd)
    {
        var idx = dd.ReadIndex();
        string cn = Path.Combine(dd.Dir, "cn");
        var found = new List<(string Md5, long Len)>();
        if (Directory.Exists(cn))
        {
            foreach (var f in Directory.GetFiles(cn, "*.bytes"))
            {
                string name = Path.GetFileNameWithoutExtension(f);
                if (name.Length != 32 || !name.All(Uri.IsHexDigit)) continue;
                found.Add((name.ToLowerInvariant(), new FileInfo(f).Length));
            }
        }
        found.Sort((a, b) => b.Len.CompareTo(a.Len));
        foreach (var (md5, _) in found)
        {
            try
            {
                DesignData.LocateFileEntry(idx, md5);
                return md5;
            }
            catch (InvalidDataException) { }
        }
        if (found.Count > 0)
        {
            var listed = string.Join("、", found.Select(x => x.Md5[..8] + "…"));
            throw new InvalidDataException(
                $"cn 目录里的文本容器（{listed}）不在当前索引里：索引与磁盘数据不一致（多半是游戏或启动器回滚了文件）。" +
                "请到「热更下发」重新生成热更目录，或用备份还原后再试");
        }
        if (dd.ContainerPath(TextContainerMd5) != null) return TextContainerMd5;
        throw new InvalidOperationException("找不到文本容器（cn 子目录里没有 md5 命名的 .bytes）");
    }

    public static LcData Load(DesignData dd)
    {
        string? excelMd5 = EffectScan.FindExcelContainer(dd);
        if (excelMd5 == null) throw new InvalidOperationException("找不到 Excel 容器（光锥表所在的那个 21MB 容器）");
        var d = new LcData { ExcelMd5 = excelMd5 };
        byte[] excel = dd.Container(excelMd5);
        d.ExcelRaw = excel;
        var idx = dd.ReadIndex();
        var fe = DesignData.LocateFileEntry(idx, excelMd5);

        (long Off, int Size) Rec(ulong hash)
        {
            foreach (var e in fe.Entries)
                if (e.Hash == hash) return (e.Offset, e.Size);
            throw new InvalidDataException($"Excel 容器里没有表 0x{hash:X16}");
        }

        var st = Rec(StatsHash);
        var sk = Rec(SkillHash);
        var dp = Rec(DisplayHash);
        d.StatsOff = st.Off;
        d.SkillOff = sk.Off;
        d.StatsRec = excel.AsSpan((int)st.Off, st.Size).ToArray();
        d.SkillRec = excel.AsSpan((int)sk.Off, sk.Size).ToArray();

        ParseDisplay(excel.AsSpan((int)dp.Off, dp.Size).ToArray(), d);
        ParseStats(d);
        ParseSkill(d);
        if (d.All.Count == 0) throw new InvalidDataException("光锥显示表里没解析出任何行");

        // 文本容器在 cn 子目录（写盘后 md5 会变，按目录发现）
        string textMd5 = FindTextContainer(dd);
        byte[] text = dd.Container(textMd5);
        if (DesignData.Md5Hex(text) != textMd5)
            throw new InvalidDataException("文本容器 md5 与文件名不符");
        var feT = DesignData.LocateFileEntry(idx, textMd5);
        d.TextRaw = text;
        d.TextMd5 = textMd5;
        d.TextSec1End = feT.Entries[0].Size;
        ParseText(d);

        foreach (var lc in d.All)
        {
            lc.Name = d.GetText(lc.NameA, lc.NameB);
            for (int lv = 0; lv < 5; lv++)
                lc.SkillNames[lv] = d.GetText(lc.SkillNameA[lv], lc.SkillNameB[lv]);
            lc.Desc = d.GetText(lc.SkillDescA[0], lc.SkillDescB[0]);
        }
        return d;
    }

    private static void ParseDisplay(byte[] excel, LcData d)
    {
        for (int i = 0; i + 3 < excel.Length; i++)
        {
            if (excel[i] != 0xF7 || excel[i + 1] != 0xFF || excel[i + 2] != 0x1F) continue;
            int p = i + 3;
            try
            {
                long lcid = (long)ReadVar(excel, ref p);
                long one = (long)ReadVar(excel, ref p);
                long na = (long)ReadVar(excel, ref p);
                long nb = (long)ReadVar(excel, ref p);
                long r2 = (long)ReadVar(excel, ref p);
                long p2 = (long)ReadVar(excel, ref p);
                long a = (long)ReadVar(excel, ref p);
                long b = (long)ReadVar(excel, ref p);
                long c = (long)ReadVar(excel, ref p);
                long lc2 = (long)ReadVar(excel, ref p);
                long x = (long)ReadVar(excel, ref p);
                long y = (long)ReadVar(excel, ref p);
                long z = (long)ReadVar(excel, ref p);
                if (one != 1 || a != 6 || b != 5 || c < 1 || c > 3 || lc2 != lcid) continue;
                if (z < 0 || z > 3) continue;
                if (x <= 0 || y <= 0) continue;
                if (r2 % 2 != 0 || r2 < 6 || r2 > 10) continue;
                if (p2 % 2 != 0 || p2 < 2 || p2 > 18) continue;
                if (d.ById.ContainsKey((int)lcid)) continue;
                var lc = new LcInfo
                {
                    Id = (int)lcid,
                    NameA = na,
                    NameB = nb,
                    Rarity = (int)(r2 / 2),
                    Path = (int)p2,
                    PathName = PathName((int)p2)
                };
                d.All.Add(lc);
                d.ById[lc.Id] = lc;
            }
            catch { /* 表头/尾部不完整片段跳过 */ }
        }
        d.All.Sort((x, y) => x.Id.CompareTo(y.Id));
    }

    private static void ParseStats(LcData d)
    {
        byte[] b = d.StatsRec;
        int p = 0;
        ReadVar(b, ref p); ReadVar(b, ref p); ReadVar(b, ref p);   // 头 0, 2408, 4085
        while (p < b.Length)
        {
            int lcid = (int)ReadVar(b, ref p);
            if (!d.ById.TryGetValue(lcid, out var lc))
                throw new InvalidDataException($"晋级表 lcid {lcid} 不在显示表里");

            for (int k = 0; k < 9; k++) ReadVar(b, ref p);
            lc.Promo[0] = new double[6];
            ReadFp6(b, ref p, lc.Promo[0], lc.PromoFpStart, lc.PromoFpLen, 0);
            if (ReadVar(b, ref p) != 4079) throw new InvalidDataException($"晋级表 {lcid} promo0 结尾不是 4079");

            for (int pr = 1; pr <= 5; pr++)
            {
                if ((int)ReadVar(b, ref p) != lcid) throw new InvalidDataException($"晋级表 {lcid} promo{pr} lcid 不符");
                for (int k = 0; k < 13; k++) ReadVar(b, ref p);
                lc.Promo[pr] = new double[6];
                ReadFp6(b, ref p, lc.Promo[pr], lc.PromoFpStart, lc.PromoFpLen, pr);
                if (ReadVar(b, ref p) != 4079) throw new InvalidDataException($"晋级表 {lcid} promo{pr} 结尾不是 4079");
            }

            if ((int)ReadVar(b, ref p) != lcid) throw new InvalidDataException($"晋级表 {lcid} promo6 lcid 不符");
            for (int k = 0; k < 4; k++) ReadVar(b, ref p);
            lc.Promo[6] = new double[6];
            ReadFp6(b, ref p, lc.Promo[6], lc.PromoFpStart, lc.PromoFpLen, 6);
            if (p < b.Length && (long)ReadVar(b, ref p) != 4085)
                throw new InvalidDataException($"晋级表 {lcid} promo6 结尾不是 4085");
        }
    }

    private static void ReadFp6(byte[] b, ref int p, double[] row, int[] starts, int[] lens, int k)
    {
        starts[k] = p;
        for (int j = 0; j < 6; j++)
        {
            row[j] = FixPoint.Decode(b, p, out int len);
            p += len;
        }
        lens[k] = p - starts[k];
    }

    private static void ParseSkill(LcData d)
    {
        byte[] b = d.SkillRec;
        int p = 0;
        ReadVar(b, ref p); ReadVar(b, ref p); ReadVar(b, ref p);   // 头 0, 1720, 127
        while (p < b.Length)
        {
            int lcid = (int)ReadVar(b, ref p);
            if (!d.ById.TryGetValue(lcid, out var lc))
                throw new InvalidDataException($"技能表 lcid {lcid} 不在显示表里");

            int f2s = p; long f2 = (long)ReadVar(b, ref p); int f2l = p - f2s;
            int f3s = p; long f3 = (long)ReadVar(b, ref p); int f3l = p - f3s;
            int f4s = p; long f4 = (long)ReadVar(b, ref p); int f4l = p - f4s;
            int f5s = p; long f5 = (long)ReadVar(b, ref p); int f5l = p - f5s;
            int lv = (int)ReadVar(b, ref p);
            int slen = (int)ReadVar(b, ref p);
            p += slen;                          // "Ability<id>"
            ReadVar(b, ref p);                  // X（写盘不改）
            while (p < b.Length)
            {
                if (b[p] == 0x7F) { p++; break; }
                ReadVar(b, ref p);              // 原始 FixPoint 参数
            }

            if (lv < 1 || lv > 5) throw new InvalidDataException($"技能表 {lcid} 等级 {lv} 越界");
            int k = lv - 1;
            lc.SkillF2Start[k] = f2s; lc.SkillF2Len[k] = f2l;
            lc.SkillF3Start[k] = f3s; lc.SkillF3Len[k] = f3l;
            lc.SkillF4Start[k] = f4s; lc.SkillF4Len[k] = f4l;
            lc.SkillF5Start[k] = f5s; lc.SkillF5Len[k] = f5l;
            lc.SkillNameA[k] = f2; lc.SkillNameB[k] = f3;
            lc.SkillDescA[k] = f4; lc.SkillDescB[k] = f5;
        }
    }

    private static void ParseText(LcData d)
    {
        byte[] b = d.TextRaw;
        int end = d.TextSec1End;
        int p = 0x13;
        while (p < end)
        {
            int len = (int)ReadVar(b, ref p);
            int start = p;
            if (start + len > end) throw new InvalidDataException($"文本条目越界：offset 0x{start:X}");
            p += len;
            if (p >= end) break;                // 末条没有 tag/a/b（"星神登场"），跳过
            byte tag = b[p++];
            long a, bb;
            if (tag == 3 || tag == 7)
            {
                a = (long)ReadVar(b, ref p);
                bb = (long)ReadVar(b, ref p);
            }
            else if (tag == 1)
            {
                p++;                            // tag 1 后多一个字节
                a = (long)ReadVar(b, ref p);
                bb = (long)ReadVar(b, ref p);
            }
            else throw new InvalidDataException($"文本条目 tag 0x{tag:X2} 不认识（offset 0x{p - 1:X}）");

            var e = new TextEntry(len, start, a, bb);
            d.Texts.Add(e);
            d.TextMap[(a, bb)] = e;
        }
    }

    private static ulong ReadVar(byte[] b, ref int p)
    {
        ulong v = 0;
        int sh = 0;
        while (true)
        {
            if (p >= b.Length) throw new IndexOutOfRangeException("varint 越界");
            byte x = b[p++];
            v |= (ulong)(x & 0x7F) << sh;
            if ((x & 0x80) == 0) return v;
            sh += 7;
            if (sh > 70) throw new FormatException("varint 过长");
        }
    }

    // ================================================================ 方案
    public sealed class Plan
    {
        public LcInfo Target = null!;
        public List<LcInfo> Sources = new();
        public double[][] Sum = Array.Empty<double[]>();
        public string Merged = "";
        public string TextMd5 = "";
        public string ExcelMd5 = "";
        public List<ChainWriter.EditOp> TextEdits = new();
        public List<ChainWriter.EditOp> ExcelEdits = new();
        public int DonorLen;
        public int DonorStart;
        public long DonorA, DonorB;
        public bool DoStats;
        public bool DoDesc;
    }

    /// <summary>把同命途光锥的默认合并文本拼出来：每条一行「•「名·叠影1技能名」：描述」。</summary>
    public static string DefaultMerged(IEnumerable<LcInfo> sources)
        => string.Join("\n", sources.Select(s => $"•「{s.Name}·{s.SkillNames[0]}」：{s.Desc}"));

    /// <summary>
    /// 选文本供体：长度 ≥ need 且最短的那条；避开光锥名字/技能名/描述用到的键（不覆盖别处的光锥文本）。
    /// </summary>
    public static TextEntry? PickDonor(LcData d, int need)
    {
        var used = new HashSet<(long, long)>();
        foreach (var lc in d.All)
        {
            used.Add((lc.NameA, lc.NameB));
            for (int lv = 0; lv < 5; lv++)
            {
                used.Add((lc.SkillNameA[lv], lc.SkillNameB[lv]));
                used.Add((lc.SkillDescA[lv], lc.SkillDescB[lv]));
            }
        }
        TextEntry? best = null;
        foreach (var e in d.Texts)
        {
            if (e.Len < need) continue;
            if (used.Contains((e.A, e.B))) continue;
            if (best == null || e.Len < best.Value.Len) best = e;
        }
        return best;
    }

    public static Plan BuildPlan(LcData d, int targetId, IReadOnlyCollection<int> sourceIds,
                                 bool doStats, bool doDesc, string? textOverride = null)
    {
        if (!d.ById.TryGetValue(targetId, out var target))
            throw new ArgumentException("目标光锥不存在：" + targetId);
        var sources = sourceIds.Distinct().Where(id => d.ById.ContainsKey(id))
            .Select(id => d.ById[id]).OrderBy(x => x.Id).ToList();
        if (sources.Count == 0) throw new ArgumentException("没有选择来源光锥");
        if (!sources.Any(s => s.Id == target.Id))
            throw new ArgumentException("来源里必须包含目标光锥自己（否则会把目标原有属性丢掉）");

        var plan = new Plan
        {
            Target = target,
            Sources = sources,
            TextMd5 = d.TextMd5,
            ExcelMd5 = d.ExcelMd5,
            DoStats = doStats,
            DoDesc = doDesc,
        };

        if (doStats)
        {
            plan.Sum = new double[7][];
            for (int k = 0; k < 7; k++)
            {
                var row = new double[6];
                foreach (var s in sources)
                    for (int j = 0; j < 6; j++) row[j] += s.Promo[k][j];
                plan.Sum[k] = row;
            }
            for (int k = 0; k < 7; k++)
            {
                int start = target.PromoFpStart[k], len = target.PromoFpLen[k];
                var ms = new MemoryStream(64);
                for (int j = 0; j < 6; j++)
                {
                    var enc = FixPoint.Encode(plan.Sum[k][j]);
                    ms.Write(enc, 0, enc.Length);
                }
                plan.ExcelEdits.Add(new ChainWriter.EditOp
                {
                    RecordOffset = d.StatsOff,
                    AtInRecord = start,
                    OldBytes = d.StatsRec.AsSpan(start, len).ToArray(),
                    NewBytes = ms.ToArray()
                });
            }
        }

        if (doDesc)
        {
            string text = textOverride ?? DefaultMerged(sources);
            plan.Merged = text;
            byte[] tb = Encoding.UTF8.GetBytes(text);
            var donor = PickDonor(d, tb.Length)
                ?? throw new InvalidOperationException($"文本容器里找不到 ≥ {tb.Length} 字节的供体条目（最长 11309 字节）");

            var newBytes = new byte[donor.Len];
            Buffer.BlockCopy(tb, 0, newBytes, 0, tb.Length);
            for (int i = tb.Length; i < donor.Len; i++) newBytes[i] = 0x20;

            plan.DonorLen = donor.Len;
            plan.DonorStart = donor.Start;
            plan.DonorA = donor.A;
            plan.DonorB = donor.B;
            plan.TextEdits.Add(new ChainWriter.EditOp
            {
                RecordOffset = 0,
                AtInRecord = donor.Start,
                OldBytes = d.TextRaw.AsSpan(donor.Start, donor.Len).ToArray(),
                NewBytes = newBytes
            });

            // 技能表 5 行：描述键 (f4,f5) → 供体键；技能名键 (f2,f3) 统一成叠影 1 的名字
            for (int lv = 0; lv < 5; lv++)
            {
                plan.ExcelEdits.Add(new ChainWriter.EditOp
                {
                    RecordOffset = d.SkillOff,
                    AtInRecord = target.SkillF4Start[lv],
                    OldBytes = d.SkillRec.AsSpan(target.SkillF4Start[lv], target.SkillF4Len[lv]).ToArray(),
                    NewBytes = FixPoint.Varint(donor.A)
                });
                plan.ExcelEdits.Add(new ChainWriter.EditOp
                {
                    RecordOffset = d.SkillOff,
                    AtInRecord = target.SkillF5Start[lv],
                    OldBytes = d.SkillRec.AsSpan(target.SkillF5Start[lv], target.SkillF5Len[lv]).ToArray(),
                    NewBytes = FixPoint.Varint(donor.B)
                });
                if (lv > 0)
                {
                    plan.ExcelEdits.Add(new ChainWriter.EditOp
                    {
                        RecordOffset = d.SkillOff,
                        AtInRecord = target.SkillF2Start[lv],
                        OldBytes = d.SkillRec.AsSpan(target.SkillF2Start[lv], target.SkillF2Len[lv]).ToArray(),
                        NewBytes = FixPoint.Varint(target.SkillNameA[0])
                    });
                    plan.ExcelEdits.Add(new ChainWriter.EditOp
                    {
                        RecordOffset = d.SkillOff,
                        AtInRecord = target.SkillF3Start[lv],
                        OldBytes = d.SkillRec.AsSpan(target.SkillF3Start[lv], target.SkillF3Len[lv]).ToArray(),
                        NewBytes = FixPoint.Varint(target.SkillNameB[0])
                    });
                }
            }
        }
        return plan;
    }

    /// <summary>写盘：先文本容器（cn 子目录），再 Excel 容器；后者失败时自动还原前者。</summary>
    public static List<string> Apply(DesignData dd, Plan plan)
    {
        var lines = new List<string>();
        string? textBackup = null;
        if (plan.TextEdits.Count > 0)
        {
            var r = ChainWriter.ApplyEdits(dd, plan.TextMd5, plan.TextEdits,
                $"光锥叠加·文本 {plan.Target.Id} {plan.Target.Name}");
            textBackup = r.Backup;
            lines.Add($"文本容器 → {r.NewContainerMd5[..8]}…  备份 {r.Backup}");
        }
        if (plan.ExcelEdits.Count > 0)
        {
            try
            {
                var r = ChainWriter.ApplyEdits(dd, plan.ExcelMd5, plan.ExcelEdits,
                    $"光锥叠加·数值 {plan.Target.Id} {plan.Target.Name}");
                lines.Add($"Excel 容器 → {r.NewContainerMd5[..8]}…  备份 {r.Backup}");
            }
            catch
            {
                if (textBackup != null)
                {
                    try
                    {
                        ChainWriter.Restore(new BackupInfo { Dir = textBackup }, dd);
                        lines.Add("Excel 写盘失败，已把文本容器还原回原样。");
                    }
                    catch (Exception ex2)
                    {
                        lines.Add("Excel 写盘失败，文本容器还原也失败：" + ex2.Message);
                    }
                }
                throw;
            }
        }
        return lines;
    }

    /// <summary>写盘后重新读表，核对属性 42 项与描述文本。</summary>
    public static string Verify(DesignData dd, Plan plan)
    {
        var d2 = Load(dd);
        if (!d2.ById.TryGetValue(plan.Target.Id, out var lc))
            return "读回失败：目标光锥不见了";
        var sb = new StringBuilder();
        if (plan.DoStats && plan.Sum.Length == 7)
        {
            bool ok = true;
            for (int k = 0; k < 7 && ok; k++)
                for (int j = 0; j < 6; j++)
                    if (Math.Abs(lc.Promo[k][j] - plan.Sum[k][j]) > 1e-6) { ok = false; break; }
            sb.AppendLine(ok
                ? $"属性：7 行 × 6 项 = 求和值 ✓（Lv80 HP {lc.Hp80:F0} / ATK {lc.Atk80:F0} / DEF {lc.Def80:F0}）"
                : $"属性：读回不符 ✗（Lv80 HP {lc.Hp80:F0} / ATK {lc.Atk80:F0} / DEF {lc.Def80:F0}）");
        }
        if (plan.DoDesc)
        {
            bool ok = lc.Desc.TrimEnd() == plan.Merged.TrimEnd();
            sb.AppendLine(ok
                ? $"描述：读回一致 ✓（{plan.Merged.Length} 字符 / {Encoding.UTF8.GetByteCount(plan.Merged)} 字节）"
                : "描述：读回与计划不符 ✗");
        }
        return sb.ToString().TrimEnd();
    }
}
