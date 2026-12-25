using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace HsrStudio.Core;

/// <summary>
/// 技能参数 / 奇缘参数 / 技能效果 三个页面的扫描器。
/// 逻辑从 Python 工具链（hsr_mod/skill_params.py、build_inventory.py）移植：
///   · 技能：按「技能 id + 8 字节行指纹」找行组，再按等级参数做容差比对定位（行锚定）。
///   · 奇缘：按 8 字节表指纹找奇缘参数表，再用种子里的期望值反推每行每个参数的偏移。
///   · 效果：种子（ability_seed.json）记录每条表达式的 FixPoint 常量绝对偏移。
/// 种子文件嵌在程序集里，同目录的 json 可覆盖（方便重新生成后不重编译）。
/// </summary>
public static class EffectScan
{
    public const ulong SkillTableHash = 0x4F2EF0013BACE00FUL;
    public const ulong ExRankTableHash = 0xC7714C8CBE5F10B6UL;

    private const int SkillLo = 0x89F7A;
    private const int SkillHi = 0x89F7A + 1842618;
    private const int RowMaxDelta = 0x200;

    private const double TolAbs = 0.0015;
    private const double TolRel = 0.004;

    // ---------------- 种子 DTO ----------------

    private sealed class SkillSeedLevel
    {
        public int Level;
        public double[] Params = Array.Empty<double>();
    }

    private sealed class SkillSeed
    {
        public int Id;
        public string Name = "";
        public string Cat = "";
        public int Max;
        public List<SkillSeedLevel> Levels = new();
    }

    private sealed class RankSeedRow
    {
        public int Id;
        public int Rank;
        public double[] Vals = Array.Empty<double>();
    }

    private sealed class AbilitySeed
    {
        public int Aid;
        public string Container = "";
        public long RecordOffset;
        public int RecordSize;
        public string Cat = "";
        public string Ability = "";
        public string Zh = "";
        public int ExprOffset;
        public int ExprLen;
        public string Ops = "";
        public int[] Hashes = Array.Empty<int>();
        public double[] FxIndex = Array.Empty<double>();   // 索引（用于显示）
        public double[] FxValue = Array.Empty<double>();
        public int[] FxOffset = Array.Empty<int>();
        public int[] FxLength = Array.Empty<int>();
    }

    private static readonly Lazy<Dictionary<int, SkillSeed>> SkillSeedMap = new(LoadSkillSeeds);

    /// <summary>种子里的全部技能 id（对账/自检用）。</summary>
    public static IReadOnlyCollection<int> SkillIds => SkillSeedMap.Value.Keys;
    private static readonly Lazy<List<RankSeedRow>> RankSeedRows = new(LoadRankSeeds);
    private static readonly Lazy<List<AbilitySeed>> AbilitySeedList = new(LoadAbilitySeeds);
    private static readonly Lazy<Dictionary<int, string>> HashNameMap = new(LoadHashNames);

    // ---------------- 种子加载 ----------------

    private static JsonDocument? OpenSeed(string logicalName, string fileName)
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using (var s = asm.GetManifestResourceStream(logicalName))
            {
                if (s != null) return JsonDocument.Parse(s);
            }
            string path = Path.Combine(AppContext.BaseDirectory, fileName);
            if (File.Exists(path))
                return JsonDocument.Parse(File.ReadAllBytes(path));
            StudioLog.Warn("EffectScan", $"找不到种子文件 {fileName}（嵌入资源 {logicalName} 也不在）");
        }
        catch (Exception ex)
        {
            StudioLog.Error("EffectScan", "读取种子失败：" + fileName, ex);
        }
        return null;
    }

    private static Dictionary<int, SkillSeed> LoadSkillSeeds()
    {
        var map = new Dictionary<int, SkillSeed>();
        using var doc = OpenSeed("HsrStudio.skill_seed.json", "skill_seed.json");
        if (doc == null) return map;
        if (!doc.RootElement.TryGetProperty("skills", out var arr)) return map;
        foreach (var e in arr.EnumerateArray())
        {
            var s = new SkillSeed
            {
                Id = e.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
                Name = e.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "",
                Cat = e.TryGetProperty("cat", out var ct) ? ct.GetString() ?? "" : "",
                Max = e.TryGetProperty("max", out var mx) ? mx.GetInt32() : 0
            };
            if (e.TryGetProperty("levels", out var lvs))
            {
                foreach (var lv in lvs.EnumerateArray())
                {
                    var sl = new SkillSeedLevel
                    {
                        Level = lv.TryGetProperty("level", out var l) ? l.GetInt32() : 0
                    };
                    if (lv.TryGetProperty("params", out var ps))
                    {
                        var list = new List<double>();
                        foreach (var p in ps.EnumerateArray()) list.Add(p.GetDouble());
                        sl.Params = list.ToArray();
                    }
                    s.Levels.Add(sl);
                }
            }
            if (s.Id > 0) map[s.Id] = s;
        }
        return map;
    }

    private static List<RankSeedRow> LoadRankSeeds()
    {
        var list = new List<RankSeedRow>();
        using var doc = OpenSeed("HsrStudio.rank_seed.json", "rank_seed.json");
        if (doc == null) return list;
        if (!doc.RootElement.TryGetProperty("rows", out var arr)) return list;
        foreach (var e in arr.EnumerateArray())
        {
            var r = new RankSeedRow
            {
                Id = e.TryGetProperty("id", out var id) ? id.GetInt32() : 0,
                Rank = e.TryGetProperty("rank", out var rk) ? rk.GetInt32() : 0
            };
            if (e.TryGetProperty("vals", out var vs))
            {
                var l = new List<double>();
                foreach (var v in vs.EnumerateArray()) l.Add(v.GetDouble());
                r.Vals = l.ToArray();
            }
            if (r.Id > 0) list.Add(r);
        }
        return list;
    }

    private static List<AbilitySeed> LoadAbilitySeeds()
    {
        var list = new List<AbilitySeed>();
        using var doc = OpenSeed("HsrStudio.ability_seed.json", "ability_seed.json");
        if (doc == null) return list;
        if (!doc.RootElement.TryGetProperty("abilities", out var arr)) return list;
        foreach (var e in arr.EnumerateArray())
        {
            var a = new AbilitySeed
            {
                Aid = e.TryGetProperty("aid", out var aid) ? aid.GetInt32() : 0,
                Container = e.TryGetProperty("c", out var c) ? c.GetString() ?? "" : "",
                RecordOffset = e.TryGetProperty("ro", out var ro) ? ro.GetInt64() : 0,
                RecordSize = e.TryGetProperty("rs", out var rs) ? rs.GetInt32() : 0,
                Cat = e.TryGetProperty("cat", out var cat) ? cat.GetString() ?? "" : "",
                Ability = e.TryGetProperty("ab", out var ab) ? ab.GetString() ?? "" : "",
                Zh = e.TryGetProperty("zh", out var zh) ? zh.GetString() ?? "" : "",
                ExprOffset = e.TryGetProperty("eo", out var eo) ? eo.GetInt32() : 0,
                ExprLen = e.TryGetProperty("el", out var el) ? el.GetInt32() : 0,
                Ops = e.TryGetProperty("op", out var op) ? op.GetString() ?? "" : ""
            };
            if (e.TryGetProperty("hs", out var hs))
            {
                var l = new List<int>();
                foreach (var h in hs.EnumerateArray()) l.Add(h.GetInt32());
                a.Hashes = l.ToArray();
            }
            if (e.TryGetProperty("fx", out var fx))
            {
                var idx = new List<double>();
                var val = new List<double>();
                var off = new List<int>();
                var len = new List<int>();
                foreach (var f in fx.EnumerateArray())
                {
                    // [index, value, abs_offset, length]
                    var parts = f.EnumerateArray().ToArray();
                    if (parts.Length < 4) continue;
                    idx.Add(parts[0].GetDouble());
                    val.Add(parts[1].GetDouble());
                    off.Add(parts[2].GetInt32());
                    len.Add(parts[3].GetInt32());
                }
                a.FxIndex = idx.ToArray();
                a.FxValue = val.ToArray();
                a.FxOffset = off.ToArray();
                a.FxLength = len.ToArray();
            }
            if (a.FxOffset.Length > 0) list.Add(a);
        }
        return list;
    }

    private static Dictionary<int, string> LoadHashNames()
    {
        var map = new Dictionary<int, string>();
        using var doc = OpenSeed("HsrStudio.name_hash.json", "name_hash.json");
        if (doc == null) return map;
        if (!doc.RootElement.TryGetProperty("names", out var obj)) return map;
        foreach (var p in obj.EnumerateObject())
        {
            // 键有十进制有符号/无符号两种写法，统一按 32 位位模式归并
            if (long.TryParse(p.Name, out long v))
                map[unchecked((int)v)] = p.Value.GetString() ?? "";
        }
        return map;
    }

    /// <summary>按 32 位哈希查名字；没收录返回 null（界面用，和 HashName 的 "hash N" 兜底区分）。</summary>
    public static string? KnownHashName(int hash)
        => HashNameMap.Value.TryGetValue(hash, out var n) ? n : null;

    /// <summary>全部已知哈希名（按名字排序），界面用来按名字查哈希。</summary>
    public static List<(int Hash, string Name)> HashNameList()
        => HashNameMap.Value.Select(kv => (kv.Key, kv.Value))
            .OrderBy(x => x.Value, StringComparer.OrdinalIgnoreCase).ToList();

    // ---------------- 公共入口 ----------------

    /// <summary>技能参数页：按种子里的每级期望值做行锚定，返回每级每个副本的参数格。</summary>
    public static TableData ScanSkill(DesignData dd, int skillId, int minParams = 0)
    {
        string? md5 = FindExcelContainer(dd);
        if (md5 == null)
            return new TableData { ContainerMd5 = "", Items = new(), Note = "没找到 Excel 容器（数据目录不对，或版本不匹配）" };

        byte[] d = dd.Container(md5);
        if (!SkillSeedMap.Value.TryGetValue(skillId, out var seed) || seed.Levels.Count == 0)
            return new TableData
            {
                ContainerMd5 = md5,
                Items = new(),
                Note = $"种子数据里没有技能 {skillId}（或该技能没有数值参数）"
            };

        var plist = seed.Levels;
        int n = plist[0].Params.Length;
        if (plist.Any(l => l.Params.Length != n))
            return new TableData
            {
                ContainerMd5 = md5,
                Items = new(),
                Note = $"技能 {skillId} 各级参数个数不一致，无法按行定位"
            };

        var rc = BuildRowCache(skillId, d, plist);
        if (rc == null)
            return new TableData
            {
                ContainerMd5 = md5,
                Items = new(),
                Note = $"技能 {skillId}（{seed.Name}）在 Excel 里没找到行锚点"
            };

        var items = new List<TableItem>();
        foreach (var lv in plist)
        {
            if (lv.Params.Length < minParams) continue;
            var hits = RowHits(rc, plist, lv, d);
            if (hits.Count == 0) continue;

            var ps = new List<ParamSlot>();
            for (int i = 0; i < n; i++)
            {
                var copies = new long[hits.Count];
                for (int ci = 0; ci < hits.Count; ci++) copies[ci] = hits[ci].Offsets[i];
                int o = hits[0].Offsets[i];
                double v = FixPoint.Decode(d, o, out int ln);
                ps.Add(new ParamSlot { Offset = o, Length = ln, Value = v, Copies = copies });
            }
            string cp = hits.Count > 1 ? $" · {hits.Count} 份副本" : "";
            items.Add(new TableItem
            {
                Title = $"{seed.Name} · 第 {lv.Level} 级",
                Sub = $"技能 {seed.Id} · {seed.Cat} · {n} 个参数{cp} · 偏移 0x{hits[0].Off:X}",
                Offset = hits[0].Off,
                Params = ps,
                Extra = "行锚定"
            });
        }

        string note = $"{seed.Name} · 技能 {seed.Id} · 行锚定 delta={rc.Delta} · {plist.Count} 级 · 容器 {md5[..8]}…";
        return new TableData { ContainerMd5 = md5, Items = items, Note = note };
    }

    /// <summary>奇缘参数页：按种子（htl_rank3.txt 导出的期望值）在奇缘参数表里定位每个参数。</summary>
    public static TableData ScanExRank(DesignData dd, int avatarId = 0, string? query = null)
    {
        string? md5 = FindExcelContainer(dd);
        if (md5 == null)
            return new TableData { ContainerMd5 = "", Items = new(), Note = "没找到 Excel 容器（数据目录不对，或版本不匹配）" };

        byte[] idx = dd.ReadIndex();
        var fe = DesignData.LocateFileEntry(idx, md5);
        var ent = fe.Entries.FirstOrDefault(e => e.Hash == ExRankTableHash);
        if (ent == null)
            return new TableData { ContainerMd5 = md5, Items = new(), Note = "Excel 容器里没有奇缘参数表（0xC7714C8CBE5F10B6）" };

        byte[] d = dd.Container(md5);
        if (ent.Offset < 0 || ent.Offset + ent.Size > d.Length)
            return new TableData { ContainerMd5 = md5, Items = new(), Note = "奇缘参数表偏移越界" };

        var blob = new ReadOnlySpan<byte>(d, (int)ent.Offset, ent.Size);
        byte[] table = blob.ToArray();

        // 按种子顺序在表里找每个 rank_id，作为行起点
        var starts = new List<(RankSeedRow Row, int Q)>();
        int pos = 0;
        foreach (var row in RankSeedRows.Value)
        {
            if (avatarId > 0 && row.Id / 100 != avatarId) continue;
            byte[] pat = FixPoint.Varint(row.Id);
            int q = IndexOf(table, pat, pos);
            if (q < 0) continue;
            starts.Add((row, q));
            pos = q + pat.Length;
        }

        var items = new List<TableItem>();
        int ok = 0, fail = 0;
        for (int i = 0; i < starts.Count; i++)
        {
            var (row, q) = starts[i];
            int end = i + 1 < starts.Count ? starts[i + 1].Q : table.Length;
            var got = row.Vals.Length > 0
                ? ParseRankRow(table, q + FixPoint.Varint(row.Id).Length, end, row.Vals)
                : new List<(int Off, int Len, double Val)>();
            bool matched = got != null && got.Count == row.Vals.Length;
            if (row.Vals.Length > 0)
            {
                if (matched) ok++; else fail++;
            }

            string name = "";
            if (NameBook.ById(row.Id / 100) is { } av) name = $"{av.Zh} · {av.En}";
            if (query != null &&
                !($"{row.Id}".Contains(query, StringComparison.OrdinalIgnoreCase) ||
                  $"{row.Rank}".Equals(query, StringComparison.OrdinalIgnoreCase) ||
                  name.Contains(query, StringComparison.OrdinalIgnoreCase)))
                continue;

            var ps = new List<ParamSlot>();
            if (matched && got != null)
            {
                for (int k = 0; k < got.Count; k++)
                {
                    ps.Add(new ParamSlot
                    {
                        Offset = ent.Offset + got[k].Off,
                        Length = got[k].Len,
                        Value = got[k].Val
                    });
                }
            }

            items.Add(new TableItem
            {
                Title = $"奇缘 {row.Rank} · {row.Id}",
                Sub = (name.Length > 0 ? name + " · " : "") + $"{row.Vals.Length} 个参数" +
                      (matched ? "" : " · 定位失败"),
                Offset = ent.Offset + q,
                Params = ps,
                Extra = matched ? "奇缘表" : "未定位"
            });
        }

        string note = $"奇缘参数表 0xC7714C8CBE5F10B6 · {starts.Count} 行 · 定位成功 {ok} 行" +
                      (fail > 0 ? $" / 失败 {fail} 行" : "");
        return new TableData { ContainerMd5 = md5, Items = items, Note = note };
    }

    /// <summary>技能效果页：种子里的能力表达式，每条含若干 FixPoint 常量。</summary>
    public static TableData ScanAbility(DesignData dd, int avatarId, int minFixed = 0, string? query = null)
    {
        var all = AbilitySeedList.Value;
        if (all.Count == 0)
            return new TableData { ContainerMd5 = "", Items = new(), Note = "没有 ability_seed.json 种子（先跑 make_ability_seed.py）" };

        IEnumerable<AbilitySeed> q = all;
        if (avatarId > 0) q = q.Where(a => a.Aid == avatarId);
        if (query != null)
            q = q.Where(a =>
                a.Zh.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                a.Ability.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                a.Ops.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                a.Cat.Contains(query, StringComparison.OrdinalIgnoreCase));
        q = q.Where(a => a.FxOffset.Length >= minFixed);
        var list = q.ToList();

        var byContainer = list.Select(a => a.Container).Distinct().ToList();
        var items = new List<TableItem>();
        string firstMd5 = "";
        foreach (var c in byContainer)
        {
            string? resolved = ResolveAbilityContainer(dd, c, all);
            if (resolved == null)
            {
                StudioLog.Warn("EffectScan", $"容器 {c[..8]}… 不在索引里，且无法按记录签名重新定位");
                continue;
            }
            byte[] data;
            try { data = dd.Container(resolved); }
            catch (Exception ex)
            {
                StudioLog.Warn("EffectScan", $"容器 {resolved[..8]}… 读取失败：{ex.Message}");
                continue;
            }

            foreach (var a in list.Where(x => x.Container == c))
            {
                var ps = new List<ParamSlot>();
                for (int i = 0; i < a.FxOffset.Length; i++)
                {
                    int o = a.FxOffset[i];
                    if (o < 0 || o >= data.Length) continue;
                    double v = FixPoint.Decode(data, o, out int ln);
                    ps.Add(new ParamSlot { Offset = o, Length = ln, Value = v });
                }
                if (ps.Count == 0) continue;

                string title = a.Zh.Length > 0 ? a.Zh : (a.Ability.Length > 0 ? a.Ability : $"未命名 · {a.Cat}");
                string ops = a.Ops.Length > 0 ? a.Ops : "(空表达式)";
                items.Add(new TableItem
                {
                    Title = title,
                    Sub = $"表达式 {ops}",
                    Offset = a.ExprOffset,
                    Params = ps,
                    Extra = $"{a.Cat} · 偏移 0x{a.ExprOffset:X}"
                });
                if (firstMd5.Length == 0) firstMd5 = resolved;
            }
        }

        string note = $"能力表达式 {items.Count} 条（种子共 {all.Count} 条，含 FixPoint 常量）";
        return new TableData { ContainerMd5 = firstMd5, Items = items, Note = note };
    }

    /// <summary>
    /// ability_seed 里记的是写盘前的容器 md5；容器改名后按「记录 (偏移, 大小) 签名」在索引里把它找回来。
    /// </summary>
    private static string? ResolveAbilityContainer(DesignData dd, string seedMd5, List<AbilitySeed> all)
    {
        try
        {
            var containers = dd.Containers();
            if (containers.Any(x => x.Md5 == seedMd5)) return seedMd5;

            var sample = all.Where(a => a.Container == seedMd5).Take(24).ToList();
            if (sample.Count == 0) return null;

            byte[] idx = dd.ReadIndex();
            string? bestMd5 = null;
            int bestScore = 0;
            foreach (var (md5, _) in containers)
            {
                FileEntry fe;
                try { fe = DesignData.LocateFileEntry(idx, md5); }
                catch { continue; }
                int score = 0;
                foreach (var a in sample)
                    if (fe.Entries.Any(e => e.Offset == a.RecordOffset && e.Size == a.RecordSize)) score++;
                if (score > bestScore) { bestScore = score; bestMd5 = md5; }
            }
            return bestScore == sample.Count ? bestMd5 : null;
        }
        catch (Exception ex)
        {
            StudioLog.Warn("EffectScan", $"重新定位容器 {seedMd5[..8]}… 失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>渲染表达式文本里的 hash 名（供界面/日志用）。</summary>
    public static string HashName(int hash)
        => HashNameMap.Value.TryGetValue(hash, out var n) ? n : $"hash {hash}";

    // ---------------- 行锚定（skill_params.py 移植） ----------------

    private sealed class RowCache
    {
        public List<int> Rows = new();
        public int N;
        public int Delta;
    }

    private sealed class Hit
    {
        public int Off;
        public int[] Offsets = Array.Empty<int>();
    }

    private static List<List<int>> RowGroups(int skillId, byte[] d)
    {
        var pat = FixPoint.Varint(skillId);
        var groups = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        int pos = SkillLo;
        while (pos < SkillHi)
        {
            int a = IndexOf(d, pat, pos, Math.Min(SkillHi, d.Length));
            if (a < 0) break;
            int g = a + pat.Length;
            if (g + 8 <= d.Length)
            {
                string key = Convert.ToHexString(d, g, 8);
                if (!groups.TryGetValue(key, out var list)) { list = new List<int>(); groups[key] = list; }
                list.Add(a);
            }
            pos = a + 1;
        }
        return groups.Values.Where(l => l.Count >= 2).OrderBy(l => l[0]).ToList();
    }

    /// <summary>从 off 起按期望参数逐个解 FixPoint，容差内返回各参数起点，否则 null。</summary>
    private static int[]? MatchAt(byte[] d, int off, double[] ps)
    {
        if (off < 0 || off >= d.Length) return null;
        var offs = new int[ps.Length];
        int pos = off;
        for (int i = 0; i < ps.Length; i++)
        {
            if (pos < 0 || pos >= d.Length) return null;
            double v;
            int ln;
            try { v = FixPoint.Decode(d, pos, out ln); }
            catch { return null; }
            double want = ps[i];
            if (Math.Abs(v - want) > Math.Max(TolAbs, Math.Abs(want) * TolRel)) return null;
            offs[i] = pos;
            pos += ln;
        }
        return offs;
    }

    private static RowCache? BuildRowCache(int skillId, byte[] d, List<SkillSeedLevel> plist)
    {
        int n = plist[0].Params.Length;
        var groups = RowGroups(skillId, d);
        if (groups.Count == 0) return null;

        int need = Math.Max(2, (int)(plist.Count * 0.8));
        RowCache? best = null;
        int bestOk = 0;

        foreach (var rows in groups)
        {
            for (int delta = 1; delta < RowMaxDelta; delta++)
            {
                int ok = 0;
                foreach (var lv in plist)
                {
                    bool any = false;
                    foreach (int a in rows)
                    {
                        if (MatchAt(d, a + delta, lv.Params) != null) { any = true; break; }
                    }
                    if (any) ok++;
                }
                if (ok > bestOk)
                {
                    bestOk = ok;
                    best = new RowCache { Rows = rows, N = n, Delta = delta };
                    if (ok == plist.Count) return best;
                }
            }
        }
        return best != null && bestOk >= need ? best : null;
    }

    /// <summary>不看数值、只按 varint 结构解 n 个值（改过值之后行匹配用的回退）。</summary>
    private static int[]? DecodeAt(byte[] d, int off, int n)
    {
        if (off < 0 || off >= d.Length) return null;
        var offs = new int[n];
        int pos = off;
        for (int i = 0; i < n; i++)
        {
            if (pos < 0 || pos >= d.Length) return null;
            double v;
            int ln;
            try { v = FixPoint.Decode(d, pos, out ln); }
            catch { return null; }
            if (ln <= 0 || double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 1e7) return null;
            offs[i] = pos;
            pos += ln;
        }
        return offs;
    }

    private static List<Hit> RowHits(RowCache rc, List<SkillSeedLevel> plist, SkillSeedLevel lv, byte[] d)
    {
        var res = new List<Hit>();
        if (lv.Params.Length != rc.N) return res;

        List<int> targets;
        if (rc.Rows.Count == plist.Count)
        {
            int idx = plist.FindIndex(x => x.Level == lv.Level);
            if (idx < 0) return res;
            targets = new List<int> { rc.Rows[idx] };
        }
        else
        {
            targets = rc.Rows.Where(a => MatchAt(d, a + rc.Delta, lv.Params) != null).ToList();
        }

        foreach (int a in targets)
        {
            int off = a + rc.Delta;
            var offs = MatchAt(d, off, lv.Params) ?? DecodeAt(d, off, rc.N);
            if (offs == null) continue;
            res.Add(new Hit { Off = off, Offsets = offs });

            int last = offs[^1];
            int lastLen = VarintLen(d, last);
            int span = last + lastLen - offs[0];
            int dup = off + span + 1;
            if (dup < d.Length)
            {
                var doffs = MatchAt(d, dup, lv.Params) ?? DecodeAt(d, dup, rc.N);
                if (doffs != null) res.Add(new Hit { Off = dup, Offsets = doffs });
            }
        }
        return res;
    }

    // ---------------- 奇缘行解析 ----------------

    private static List<(int Off, int Len, double Val)>? ParseRankRow(byte[] table, int start, int end, double[] expect)
    {
        if (expect.Length == 0) return new List<(int, int, double)>();
        // 参数区一般以 ff 0f 收尾；表最后一行可能没有尾标记，直接以 end 为界
        int stop = end;
        if (end - 2 >= start && table[end - 2] == 0xFF && table[end - 1] == 0x0F)
            stop = end - 2;
        if (stop < start || stop > table.Length) return null;

        List<(int, int, double)>? fallback = null;
        for (int s = start; s < stop; s++)
        {
            var offs = new List<(int, int, double)>(expect.Length);
            int pos = s;
            bool ok = true;
            for (int i = 0; i < expect.Length; i++)
            {
                if (pos >= stop) { ok = false; break; }
                int p0 = pos;
                double v;
                int ln;
                try { v = FixPoint.Decode(table, pos, out ln); }
                catch { ok = false; break; }
                offs.Add((p0, ln, v));
                pos += ln;
            }
            if (!ok || pos != stop) continue;   // 必须正好落在 ff 0f 前
            bool match = true;
            for (int i = 0; i < expect.Length; i++)
            {
                double want = expect[i];
                if (Math.Abs(offs[i].Item3 - want) > Math.Max(1e-6, Math.Abs(want) * 1e-5)) { match = false; break; }
            }
            if (match) return offs;
            fallback ??= offs;
        }
        return fallback;
    }

    // ---------------- 工具 ----------------

    internal static string? FindExcelContainer(DesignData dd)
    {
        try
        {
            byte[] idx = dd.ReadIndex();
            foreach (var (md5, size) in dd.Containers())
            {
                if (size < 15_000_000 || size > 45_000_000) continue;
                try
                {
                    var fe = DesignData.LocateFileEntry(idx, md5);
                    if (fe.Entries.Any(e => e.Hash == ExRankTableHash || e.Hash == SkillTableHash))
                        return md5;
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            StudioLog.Error("EffectScan", "定位 Excel 容器失败", ex);
        }
        return null;
    }

    private static int IndexOf(byte[] hay, byte[] needle, int from, int limit)
    {
        if (needle.Length == 0 || from >= hay.Length) return -1;
        int end = Math.Min(hay.Length, limit);
        if (end - from < needle.Length) return -1;
        int i = hay.AsSpan(from, end - from).IndexOf(needle);
        return i < 0 ? -1 : from + i;
    }

    private static int IndexOf(byte[] hay, byte[] needle, int from) => IndexOf(hay, needle, from, hay.Length);

    private static int VarintLen(byte[] d, int pos)
    {
        int i = pos;
        while (i < d.Length && (d[i] & 0x80) != 0) i++;
        return Math.Min(i, d.Length - 1) - pos + 1;
    }
}
