using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace HsrStudio.Core;

public sealed class ExprItem
{
    public long RecordOffset { get; init; }
    public int RecordSize { get; init; }
    public int ExprOffset { get; init; }
    public int ExprLength { get; init; }
    public string Ability { get; init; } = "";
    public string Formula { get; init; } = "";
    public string Disasm { get; init; } = "";
    public DynamicFloat Expr { get; init; } = null!;

    public string Title => Ability.Length > 0 ? Ability : "（未识别能力名）";
    public string Sub => $"{Formula} · 0x{ExprOffset:X}";
    public override string ToString() => $"{Title} · {Formula}";
}

public sealed class AbilityResult
{
    public string ContainerMd5 { get; init; } = "";
    public List<ExprItem> Items { get; init; } = new();
    public string Note { get; init; } = "";
    public int Records { get; init; }
    public string[] Names { get; init; } = Array.Empty<string>();
}

/// <summary>
/// 技能效果页的扫描器：按角色内部名在大容器里找能力记录，再扫记录里的全部 DynamicFloat 表达式。
/// 内部名从 ability_seed.json 的 ab 字段提取（如 MAvatar_Acheron_00_SkillP01 → Acheron），
/// 没有种子时退回 NameBook 的英文名。
/// </summary>
public static class AbilityScan
{
    private static readonly string[] Prefixes =
    {
        "Avatar_", "MAvatar_", "ExRank_Avatar_", "ExRank01_", "MAvatar_ExRank01_", "RtBattleAvatar_", "RTMAvatar_"
    };

    private static readonly string[] StripPrefixes =
    {
        "MAvatar_ExRank01_", "ExRank_Avatar_", "RtBattleAvatar_", "RTMAvatar_",
        "MAvatar_", "ExRank01_", "Avatar_"
    };

    private sealed class SeedRow
    {
        public int Aid;
        public string Container = "";
        public long Ro;
        public int Rs;
        public string Ab = "";
    }

    private static readonly Lazy<List<SeedRow>> Seeds = new(LoadSeeds);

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
            StudioLog.Warn("AbilityScan", $"找不到种子文件 {fileName}");
        }
        catch (Exception ex)
        {
            StudioLog.Error("AbilityScan", "读取种子失败：" + fileName, ex);
        }
        return null;
    }

    private static List<SeedRow> LoadSeeds()
    {
        var list = new List<SeedRow>();
        using var doc = OpenSeed("HsrStudio.ability_seed.json", "ability_seed.json");
        if (doc == null) return list;
        if (!doc.RootElement.TryGetProperty("rows", out var arr) && !doc.RootElement.TryGetProperty("abilities", out arr))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
            arr = doc.RootElement;
        }
        foreach (var e in arr.EnumerateArray())
        {
            var r = new SeedRow
            {
                Aid = e.TryGetProperty("aid", out var aid) ? aid.GetInt32() : 0,
                Container = e.TryGetProperty("c", out var c) ? c.GetString() ?? "" : "",
                Ro = e.TryGetProperty("ro", out var ro) ? ro.GetInt64() : 0,
                Rs = e.TryGetProperty("rs", out var rs) ? rs.GetInt32() : 0,
                Ab = e.TryGetProperty("ab", out var ab) ? ab.GetString() ?? "" : ""
            };
            if (r.Aid > 0 && r.Ab.Length > 0) list.Add(r);
        }
        return list;
    }

    /// <summary>从能力名（MAvatar_Acheron_00_SkillP01）提取内部名（Acheron）。</summary>
    public static string NameOfAbility(string ab)
    {
        string s = ab;
        foreach (var pre in StripPrefixes)
        {
            if (s.StartsWith(pre, StringComparison.Ordinal))
            {
                s = s.Substring(pre.Length);
                break;
            }
        }
        for (int i = 0; i + 3 < s.Length; i++)
        {
            if (s[i] == '_' && char.IsDigit(s[i + 1]) && char.IsDigit(s[i + 2]) && s[i + 3] == '_')
                return s.Substring(0, i);
        }
        return "";
    }

    /// <summary>这个角色在能力记录里用到的内部名（含 Advanced_xxx 变体）。</summary>
    public static List<string> InternalNames(int avatarId)
        => InternalNames(null, avatarId);

    /// <summary>
    /// 内部名来源：优先从角色表（AvatarExcelTable）该角色的配置路径里取
    /// （Avatar_Acheron_00_Config.json → Acheron；Avatar_Mar_7th_00_Config.json → Mar_7th），
    /// 再用 ability_seed 里 ab 字段提取的名字补充，最后退回 NameBook 的英文名。
    /// </summary>
    public static List<string> InternalNames(DesignData? dd, int avatarId)
    {
        // 种子里的 ab 最准（如 1310 流萤 = Sam）：取出现次数最多的那个名字（少数种子会顺带引用别的角色，
        // 如 Sam 的种子里混着 Avatar_Constance_00_PassiveSkill_Hit，按频次过滤掉）。
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var r in Seeds.Value)
        {
            if (r.Aid != avatarId) continue;
            string n = NameOfAbility(r.Ab);
            if (n.Length == 0) continue;
            counts[n] = counts.TryGetValue(n, out int c) ? c + 1 : 1;
        }
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (counts.Count > 0)
        {
            int max = counts.Values.Max();
            foreach (var kv in counts)
                if (kv.Value == max) set.Add(kv.Key);
        }
        if (set.Count == 0 && dd != null)
            foreach (var n in AvatarTableNames(dd, avatarId)) set.Add(n);
        if (set.Count == 0)
        {
            var info = NameBook.ById(avatarId);
            if (info != null && info.En.Length > 0) set.Add(info.En);
        }
        return set.OrderByDescending(s => s.Length).ThenBy(s => s, StringComparer.Ordinal).ToList();
    }

    /// <summary>从角色表的配置路径里取这个角色的内部名（区分大小写/下划线，如 Mar_7th）。</summary>
    private static List<string> AvatarTableNames(DesignData dd, int avatarId)
    {
        var res = new List<string>();
        try
        {
            string? md5 = EffectScan.FindExcelContainer(dd);
            if (md5 == null) return res;
            byte[] idx = dd.ReadIndex();
            var fe = DesignData.LocateFileEntry(idx, md5);
            var en = fe.Entries.FirstOrDefault(e => e.Hash == SkillSwap.AvatarTableHash);
            if (en == null) return res;

            byte[] data = dd.Container(md5);
            var rec = new byte[en.Size];
            Buffer.BlockCopy(data, (int)en.Offset, rec, 0, en.Size);

            byte[] pat = Encoding.ASCII.GetBytes("Config/ConfigCharacter/Avatar/Avatar_");
            int pos = 0;
            while (true)
            {
                int p = IndexOf(rec, pat, pos);
                if (p < 0) break;
                pos = p + 1;
                if (p < 2) continue;
                int plen = rec[p - 1];
                if (plen < 20 || plen > 120 || p + plen > rec.Length) continue;
                if (!NameBefore(rec, p, avatarId)) continue;

                string path = Encoding.ASCII.GetString(rec, p, plen);
                const string pre = "Config/ConfigCharacter/Avatar/Avatar_";
                if (!path.StartsWith(pre, StringComparison.Ordinal)) continue;
                string rest = path.Substring(pre.Length);
                int cut = rest.IndexOf("_Config.json", StringComparison.Ordinal);
                if (cut <= 0) continue;
                rest = rest.Substring(0, cut);
                if (rest.Length > 3 && rest[^3] == '_' && char.IsDigit(rest[^2]) && char.IsDigit(rest[^1]))
                    rest = rest.Substring(0, rest.Length - 3);
                if (rest.Length > 0 && !res.Contains(rest)) res.Add(rest);
            }
        }
        catch { /* 角色表读不到就靠 seed / NameBook 兜底 */ }
        return res;
    }

    private static int IndexOf(byte[] hay, byte[] needle, int from)
    {
        if (from < 0 || from >= hay.Length) return -1;
        int i = hay.AsSpan(from).IndexOf(needle);
        return i < 0 ? -1 : i + from;
    }

    /// <summary>路径前面是「长度 + 英文名」，再前面是 leb(avatarId)（和 SkillSwap.NameBefore 同一套规则）。</summary>
    private static bool NameBefore(byte[] rec, int pathPos, int avatarId)
    {
        int end = pathPos - 3;
        if (end <= 0) return false;
        for (int len = 3; len <= 24; len++)
        {
            int k = end - len;
            if (k < 1) break;
            if (rec[k] != len) continue;
            bool ok = true;
            for (int i = 0; i < len; i++)
            {
                byte c = rec[k + 1 + i];
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_')) { ok = false; break; }
            }
            if (!ok) continue;
            for (int b = 1; b <= 5; b++)
            {
                int st = k - b;
                if (st < 0) break;
                if (TryVarint(rec, st, out long v, out int e) && e == k && v == avatarId) return true;
            }
        }
        return false;
    }

    private static bool TryVarint(byte[] d, int pos, out long value, out int end)
    {
        value = 0;
        end = pos;
        if (pos < 0 || pos >= d.Length) return false;
        ulong raw = 0;
        int shift = 0;
        int p = pos;
        while (true)
        {
            if (p >= d.Length) return false;
            byte b = d[p++];
            raw |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
            shift += 7;
            if (shift > 35) return false;
        }
        value = (long)raw;
        end = p;
        return true;
    }

    /// <summary>找能力容器：优先用种子的容器摘要 + 记录签名校验；不匹配则遍历容器按签名找。</summary>
    public static (string Md5, FileEntry Entry)? FindAbilityContainer(DesignData dd)
    {
        var seeds = Seeds.Value;
        if (seeds.Count == 0) return null;
        var first = seeds[0];
        byte[] idx = dd.ReadIndex();

        bool LooksLikeAbilityContainer(string md5, FileEntry fe)
        {
            // 变长改写会让记录偏移移动：先按任一策略记录的 (offset,size) 精确匹配，再退回按能力名 token 找。
            foreach (var s in seeds)
                if (s.Ro > 0 && fe.Entries.Any(e => e.Offset == s.Ro && e.Size == s.Rs)) return true;
            if (first.Ab.Length == 0) return false;
            try
            {
                byte[] data = dd.Container(md5);
                return DesignData.FindAll(data, Encoding.ASCII.GetBytes(first.Ab)).Count > 0;
            }
            catch { return false; }
        }

        FileEntry? Try(string md5)
        {
            try
            {
                var fe = DesignData.LocateFileEntry(idx, md5);
                return LooksLikeAbilityContainer(md5, fe) ? fe : null;
            }
            catch { return null; }
        }

        if (first.Container.Length > 0)
        {
            var fe = Try(first.Container);
            if (fe != null) return (first.Container, fe);
        }
        foreach (var (md5, size) in dd.Containers())
        {
            if (size < 1_000_000) continue;
            var fe = Try(md5);
            if (fe != null) return (md5, fe);
        }
        return null;
    }

    /// <summary>扫描某角色的全部技能效果表达式。minFixed = 最少常量个数；query 匹配能力名/公式/哈希名/偏移。</summary>
    public static AbilityResult ScanAbility(DesignData dd, int avatarId, int minFixed = 0, string? query = null)
    {
        var names = InternalNames(dd, avatarId);
        if (names.Count == 0)
            return new AbilityResult { Note = "这个角色没有能力种子，也没查到英文名，扫不了。" };

        var got = FindAbilityContainer(dd);
        if (got == null)
            return new AbilityResult { Note = "没找到能力容器（数据目录不对，或版本不匹配）。", Names = names.ToArray() };

        var (md5, fe) = got.Value;
        byte[] data = dd.Container(md5);
        var hits = FindHits(data, names);
        var recs = FindRecords(fe.Entries, hits);
        var items = new List<ExprItem>();
        foreach (var rec in recs)
            items.AddRange(ScanRecord(data, rec, hits));

        IEnumerable<ExprItem> q = items;
        if (minFixed > 0) q = q.Where(x => x.Expr.Fixed.Count >= minFixed);
        string k = query?.Trim() ?? "";
        if (k.Length > 0)
        {
            q = q.Where(x =>
                x.Ability.Contains(k, StringComparison.OrdinalIgnoreCase)
                || x.Formula.Contains(k, StringComparison.OrdinalIgnoreCase)
                || x.Disasm.Contains(k, StringComparison.OrdinalIgnoreCase)
                || ("0x" + x.ExprOffset.ToString("X")).Contains(k, StringComparison.OrdinalIgnoreCase)
                || x.Expr.Hashes.Any(h => (EffectScan.KnownHashName(h) ?? "").Contains(k, StringComparison.OrdinalIgnoreCase)));
        }
        var list = q.ToList();
        list.Sort((a, b) =>
        {
            int c = a.RecordOffset.CompareTo(b.RecordOffset);
            return c != 0 ? c : a.ExprOffset.CompareTo(b.ExprOffset);
        });

        string note = $"内部名 {string.Join("/", names)} · {recs.Count} 条记录 · {list.Count} 条表达式（全部 {items.Count} 条）";
        return new AbilityResult
        {
            ContainerMd5 = md5,
            Items = list,
            Note = note,
            Records = recs.Count,
            Names = names.ToArray()
        };
    }

    private static List<DataEntry> FindRecords(List<DataEntry> entries, List<(int Pos, string Token)> hits)
    {
        var offs = new long[entries.Count];
        for (int i = 0; i < entries.Count; i++) offs[i] = entries[i].Offset;

        var set = new HashSet<long>();
        foreach (var (p, _) in hits)
        {
            int ri = Array.BinarySearch(offs, p);
            if (ri < 0) ri = ~ri - 1;
            if (ri < 0) continue;
            var en = entries[ri];
            if (p < en.Offset + en.Size) set.Add(en.Offset);
        }
        var recs = set.OrderBy(o => o).Select(o => entries.First(e => e.Offset == o)).ToList();
        return recs;
    }

    private static List<ExprItem> ScanRecord(byte[] data, DataEntry rec, List<(int Pos, string Token)> hits)
    {
        int start = (int)rec.Offset;
        int end = start + rec.Size;
        // hits 已按位置升序：取落在本记录内的那一段
        int lo = LowerBound(hits, start);
        int hi = LowerBound(hits, end);

        var outp = new List<ExprItem>();
        int p = start;
        int hIdx = lo;
        while (p < end)
        {
            if (DynamicFloat.TryParse(data, p, out var df, out long next, end) && df != null)
            {
                string ab = "";
                while (hIdx < hi && hits[hIdx].Pos <= p) { ab = hits[hIdx].Token; hIdx++; }
                if (ab.Length == 0 && hi > lo) ab = hits[lo].Token;
                outp.Add(new ExprItem
                {
                    RecordOffset = rec.Offset,
                    RecordSize = rec.Size,
                    ExprOffset = p,
                    ExprLength = (int)(next - p),
                    Ability = ab,
                    Formula = df.RenderFormula(h => EffectScan.KnownHashName(h) ?? ""),
                    Disasm = df.Disasm(),
                    Expr = df
                });
                p = (int)next;
            }
            else p++;
        }
        return outp;
    }

    private static int LowerBound(List<(int Pos, string Token)> hits, int pos)
    {
        int l = 0, r = hits.Count;
        while (l < r)
        {
            int m = (l + r) >> 1;
            if (hits[m].Pos < pos) l = m + 1; else r = m;
        }
        return l;
    }

    /// <summary>一次性在容器里找所有核心前缀 + 内部名 + 两位数字 + 下划线的能力名 token。</summary>
    private static List<(int Pos, string Token)> FindHits(byte[] data, List<string> names)
    {
        var hits = new List<(int Pos, string Token)>();
        var seen = new HashSet<int>();
        foreach (string name in names)
        {
            foreach (string pre in Prefixes)
            {
                byte[] pat = Encoding.ASCII.GetBytes(pre + name + "_");
                foreach (long h in DesignData.FindAll(data, pat))
                {
                    int p = (int)h;
                    int e = p + pat.Length;
                    if (e + 3 > data.Length) continue;
                    if (data[e] < (byte)'0' || data[e] > (byte)'9') continue;
                    if (data[e + 1] < (byte)'0' || data[e + 1] > (byte)'9') continue;
                    if (data[e + 2] != (byte)'_') continue;
                    if (!seen.Add(p)) continue;
                    int q = p;
                    int lim = Math.Min(data.Length, p + 128);
                    while (q < lim && IsIdentByte(data[q])) q++;
                    hits.Add((p, Encoding.ASCII.GetString(data, p, q - p)));
                }
            }
        }
        hits.Sort((a, b) => a.Pos.CompareTo(b.Pos));
        return hits;
    }

    private static bool IsIdentByte(byte b)
        => (b >= (byte)'A' && b <= (byte)'Z') || (b >= (byte)'a' && b <= (byte)'z')
           || (b >= (byte)'0' && b <= (byte)'9') || b == (byte)'_';
}

