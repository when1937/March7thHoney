using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace HsrStudio.Core;

/// <summary>技能替换方案里的一条替换。</summary>
public sealed class SwapEdit
{
    public string Table { get; init; } = "";
    public string TableKey { get; init; } = "";
    public long RecordOffset { get; init; }
    public int AtInRecord { get; init; }
    public byte[] OldBytes { get; init; } = Array.Empty<byte>();
    public byte[] NewBytes { get; init; } = Array.Empty<byte>();
    public string Desc { get; init; } = "";
}

/// <summary>技能替换方案：预览和写盘都用它。</summary>
public sealed class SwapPlan
{
    public bool Ok { get; init; }
    public string Message { get; init; } = "";
    public string ContainerMd5 { get; init; } = "";
    public int AvatarId { get; init; }
    public int OldSkillId { get; init; }
    public int NewSkillId { get; init; }
    public string OldTrigger { get; init; } = "";
    public string NewTrigger { get; init; } = "";
    public bool SameSlot { get; init; }
    public List<SwapEdit> Edits { get; init; } = new();
    public int AvatarHits { get; init; }
    public int TreeHits { get; init; }
    public string TreeSummary { get; init; } = "";
}

/// <summary>
/// 技能替换：把一个角色的某个技能编号换成另一个技能编号。
/// 改 Excel 容器里的两张表（varint 替换，可不等长，走 ChainWriter.ApplyEdits）：
///   · AvatarExcelTable：角色行里两段技能编号列表，旧编号全部换成新编号；
///   · AvatarSkillTreeConfigExcel：该角色技能树里 LevelUpSkillID == 旧编号 的行。
/// 触发键（Skill01 / Skill02 …）从技能表（AvatarSkillExcelTable）行里读出，用来提示同槽位/跨槽位。
/// </summary>
public static class SkillSwap
{
    public const ulong AvatarTableHash = 0xCB8B7A01A0C9AAEAUL;
    public const ulong SkillTreeTableHash = 0xAF215EBA90884CF8UL;

    private static readonly byte[] AvatarPathBytes = Encoding.ASCII.GetBytes("Config/ConfigCharacter/Avatar/");
    private static readonly byte[] PrefabPathBytes = Encoding.ASCII.GetBytes("Characters/CharacterPrefabs/");
    private static readonly byte[] IconPathBytes = Encoding.ASCII.GetBytes("SpriteOutput/SkillIcons/Avatar/");

    // ---------------- 公开接口 ----------------

    /// <summary>生成替换方案（只读）。</summary>
    public static SwapPlan Plan(DesignData dd, int avatarId, int oldSkillId, int newSkillId)
    {
        if (avatarId <= 0) return Fail("先选角色");
        if (oldSkillId <= 0) return Fail("先选要换掉的技能");
        if (newSkillId <= 0) return Fail("先选要换上的新技能");
        if (oldSkillId == newSkillId) return Fail("新旧技能是同一个，不用换");

        byte[] oldB = Varint(oldSkillId), newB = Varint(newSkillId);

        try
        {
            string? md5 = EffectScan.FindExcelContainer(dd);
            if (md5 == null) return Fail("找不到 Excel 容器（索引里没有技能表/奇缘表）");

            byte[] idx = dd.ReadIndex();
            byte[] data = dd.Container(md5);
            var fe = DesignData.LocateFileEntry(idx, md5);

            var avatarRec = FindRecord(data, fe, AvatarTableHash, IsAvatarTable);
            if (avatarRec == null) return Fail("Excel 容器里找不到角色表记录（AvatarExcelTable）");
            var treeRec = FindRecord(data, fe, SkillTreeTableHash, IsTreeTable);
            if (treeRec == null) return Fail("Excel 容器里找不到技能树记录（AvatarSkillTreeConfigExcel）");
            var skillRec = FindRecord(data, fe, EffectScan.SkillTableHash, IsSkillTable);

            var (ao, asz) = avatarRec.Value;
            var (to, tsz) = treeRec.Value;
            byte[] av = Slice(data, ao, asz);
            byte[] tr = Slice(data, to, tsz);

            if (!TryAvatarRow(av, avatarId, out var idOffsets))
                return Fail($"角色表里找不到角色 {avatarId} 的行");

            var edits = new List<SwapEdit>();
            foreach (int off in idOffsets)
            {
                if (!TryVarint(av, off, out long v, out int e)) continue;
                if (v != oldSkillId) continue;
                edits.Add(new SwapEdit
                {
                    Table = "角色表",
                    TableKey = "avatar",
                    RecordOffset = ao,
                    AtInRecord = off,
                    OldBytes = Slice(av, off, e - off),
                    NewBytes = newB,
                    Desc = $"角色 {avatarId} 技能列表"
                });
            }

            var treeRows = TreeRows(tr, avatarId, oldSkillId);
            foreach (var r in treeRows)
            {
                edits.Add(new SwapEdit
                {
                    Table = "技能树",
                    TableKey = "tree",
                    RecordOffset = to,
                    AtInRecord = r.Off,
                    OldBytes = oldB,
                    NewBytes = newB,
                    Desc = $"{r.PointId} Lv{r.Level}"
                });
            }

            if (edits.Count == 0)
                return Fail($"角色 {avatarId} 的角色表和技能树里都没有技能 {oldSkillId}（这个技能不属于该角色）");

            string oldT = "", newT = "";
            if (skillRec != null)
            {
                byte[] sk = Slice(data, skillRec.Value.Offset, skillRec.Value.Size);
                oldT = TriggerKey(sk, oldSkillId);
                newT = TriggerKey(sk, newSkillId);
            }
            bool same = oldT.Length > 0 && oldT == newT;

            var parts = new List<string>();
            int avHits = edits.Count(e => e.TableKey == "avatar");
            if (avHits > 0) parts.Add($"角色表 {avHits} 处");
            if (treeRows.Count > 0) parts.Add($"技能树 {treeRows.Count} 行（{TreeSummary(treeRows)}）");

            return new SwapPlan
            {
                Ok = true,
                Message = $"方案就绪：共 {edits.Count} 处 · " + string.Join(" + ", parts),
                ContainerMd5 = md5,
                AvatarId = avatarId,
                OldSkillId = oldSkillId,
                NewSkillId = newSkillId,
                OldTrigger = oldT,
                NewTrigger = newT,
                SameSlot = same,
                Edits = edits,
                AvatarHits = avHits,
                TreeHits = treeRows.Count,
                TreeSummary = TreeSummary(treeRows)
            };
        }
        catch (Exception ex)
        {
            StudioLog.Error("SkillSwap", "生成技能替换方案失败", ex);
            return Fail("生成方案失败：" + ex.Message);
        }
    }

    /// <summary>按方案写盘：一次备份、一次换链，全部或全不。</summary>
    public static ChainWriter.ApplyResult Apply(DesignData dd, SwapPlan plan)
    {
        if (!plan.Ok || plan.Edits.Count == 0)
            throw new InvalidOperationException("方案无效，不能写盘：" + plan.Message);

        var ops = plan.Edits.Select(e => new ChainWriter.EditOp
        {
            RecordOffset = e.RecordOffset,
            AtInRecord = e.AtInRecord,
            OldBytes = e.OldBytes,
            NewBytes = e.NewBytes
        }).ToList();

        string note = $"技能替换 角色{plan.AvatarId} {plan.OldSkillId}→{plan.NewSkillId}（{plan.Edits.Count} 处）";
        return ChainWriter.ApplyEdits(dd, plan.ContainerMd5, ops, note);
    }

    /// <summary>写盘后回读校验：新编号都在、旧编号已消失。</summary>
    public static string Verify(DesignData dd, SwapPlan plan, string newContainerMd5)
    {
        try
        {
            byte[] data = dd.Container(newContainerMd5);
            foreach (var e in plan.Edits)
            {
                long abs = e.RecordOffset + e.AtInRecord;
                if (abs < 0 || abs + e.NewBytes.Length > data.Length)
                    return $"回读失败：偏移 0x{abs:X} 越界";
                for (int i = 0; i < e.NewBytes.Length; i++)
                    if (data[abs + i] != e.NewBytes[i])
                        return $"回读失败：0x{abs:X} 处不是新编号的字节";
            }

            var gone = Plan(dd, plan.AvatarId, plan.OldSkillId, plan.NewSkillId);
            if (gone.Ok)
                return $"回读：旧编号 {plan.OldSkillId} 还能找到（{gone.Message}）";

            var back = Plan(dd, plan.AvatarId, plan.NewSkillId, plan.OldSkillId);
            if (!back.Ok)
                return $"回读：新编号 {plan.NewSkillId} 没找到（{back.Message}）";

            return $"回读校验通过：{plan.Edits.Count} 处都是新编号 {plan.NewSkillId}，旧编号 {plan.OldSkillId} 已不存在";
        }
        catch (Exception ex)
        {
            StudioLog.Error("SkillSwap", "回读校验出错", ex);
            return "回读校验出错：" + ex.Message;
        }
    }

    // ---------------- 记录定位 ----------------

    private static SwapPlan Fail(string msg) => new() { Ok = false, Message = msg };

    private static (long Offset, int Size)? FindRecord(byte[] data, FileEntry fe, ulong hash, Func<byte[], bool> fallback)
    {
        var e = fe.Entries.FirstOrDefault(x => x.Hash == hash);
        if (e != null && e.Offset + e.Size <= data.Length) return (e.Offset, e.Size);

        foreach (var x in fe.Entries)
        {
            if (x.Size < 20_000 || x.Offset + x.Size > data.Length) continue;
            byte[] slice = Slice(data, x.Offset, x.Size);
            if (fallback(slice)) return (x.Offset, x.Size);
        }
        return null;
    }

    private static bool IsAvatarTable(byte[] rec) => Count(rec, AvatarPathBytes) >= 20;

    private static bool IsTreeTable(byte[] rec)
        => rec.Length < 1_000_000 && Count(rec, IconPathBytes) >= 200 && Count(rec, PrefabPathBytes) == 0;

    private static bool IsSkillTable(byte[] rec)
        => rec.Length >= 1_000_000 && Count(rec, IconPathBytes) >= 200 && Count(rec, PrefabPathBytes) == 0;

    // ---------------- 角色表行 ----------------

    /// <summary>找角色在 AvatarExcelTable 里的行，返回路径之后技能编号列表里每个编号的偏移。</summary>
    private static bool TryAvatarRow(byte[] rec, int avatarId, out List<int> idOffsets)
    {
        idOffsets = new List<int>();
        int pos = 0;
        while (true)
        {
            int p = IndexOf(rec, AvatarPathBytes, pos);
            if (p < 0) return false;
            pos = p + 1;
            if (p < 2) continue;

            int plen = rec[p - 1];
            if (plen < 20 || plen > 120 || p + plen > rec.Length) continue;
            if (!NameBefore(rec, p, avatarId)) continue;

            int pe = p + plen;
            int pf = IndexOf(rec, PrefabPathBytes, pe, Math.Min(rec.Length, pe + 400));
            if (pf < 0) continue;

            // 路径后到 prefab 路径前是两段技能编号列表（以及 FixPoint 和计数）；只收 6 位以上的编号，
            // 这样换成别的角色的技能（不在本角色编号段内）以后也还能再被找到。
            long lo = 100_000, hi = 9_999_999;
            var offs = new List<int>();
            int q = pe;
            while (q < pf)
            {
                if (TryVarint(rec, q, out long v, out int e) && v >= lo && v <= hi)
                {
                    offs.Add(q);
                    q = e;
                }
                else q++;
            }
            if (offs.Count == 0) continue;

            idOffsets = offs;
            return true;
        }
    }

    /// <summary>路径前面是「长度 + 英文名」，再前面是 leb(avatarId)。</summary>
    private static bool NameBefore(byte[] rec, int pathPos, int avatarId)
    {
        int end = pathPos - 3;   // 路径前有 1 字节 tag + 1 字节路径长度，再前是名字最后一个字符
        if (end <= 0) return false;

        for (int len = 3; len <= 24; len++)
        {
            int k = end - len;   // 名字长度字节的位置
            if (k < 1) break;
            if (rec[k] != len) continue;

            bool ok = true;
            for (int i = 0; i < len; i++)
                if (!IsAsciiName(rec[k + 1 + i])) { ok = false; break; }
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

    // ---------------- 技能树行 ----------------

    private readonly struct TreeRow
    {
        public readonly int Off;
        public readonly long PointId;
        public readonly int Level;
        public TreeRow(int off, long pointId, int level) { Off = off; PointId = pointId; Level = level; }
    }

    /// <summary>
    /// 技能树行 = 行键 + leb(PointID) + Level + leb(AvatarID) + 字段区 + leb(LevelUpSkillID) + 图标串。
    /// 用图标串反推 LevelUpSkillID（图标串前 1 字节是图标长度，再前一个 varint 就是技能编号），
    /// 再往前找 7 位 PointID 确认属于哪个角色。
    /// </summary>
    private static List<TreeRow> TreeRows(byte[] rec, int avatarId, int oldSkillId)
    {
        var res = new List<TreeRow>();
        int pos = 0;
        long lo = avatarId * 1000L, hi = lo + 1000;

        while (true)
        {
            int i = IndexOf(rec, IconPathBytes, pos);
            if (i < 0) break;
            pos = i + 1;
            if (i < 2) continue;

            if (!TryVarintBefore(rec, i - 1, out long skill, out int skSt, out _)) continue;
            if (skill != oldSkillId) continue;

            long pid = -1;
            int pidEnd = -1;
            int from = Math.Max(0, skSt - 140);
            for (int st = from; st < skSt; st++)
            {
                if (st > 0 && (rec[st - 1] & 0x80) != 0) continue;
                if (TryVarint(rec, st, out long v, out int e) && e <= skSt && v >= lo && v < hi)
                {
                    pid = v;
                    pidEnd = e;
                }
            }
            if (pid < 0 || pidEnd < 0 || pidEnd >= rec.Length) continue;

            int lvl = rec[pidEnd];
            if (lvl < 1 || lvl > 15) continue;

            if (!TryVarint(rec, pidEnd + 1, out long av, out _) || av != avatarId) continue;

            res.Add(new TreeRow(skSt, pid, lvl));
        }
        return res;
    }

    private static string TreeSummary(List<TreeRow> rows)
    {
        if (rows.Count == 0) return "无";
        var groups = rows.GroupBy(r => r.PointId).OrderBy(g => g.Key).Select(g =>
        {
            var lv = g.Select(r => r.Level).OrderBy(x => x).ToList();
            string range = lv.Count == 1
                ? $"Lv{lv[0]}"
                : (lv.SequenceEqual(Enumerable.Range(lv[0], lv.Count)) ? $"Lv{lv[0]}..Lv{lv[^1]}" : "Lv" + string.Join("/", lv));
            return $"{g.Key} {range}";
        });
        return string.Join("、", groups);
    }

    // ---------------- 触发键 ----------------

    /// <summary>
    /// 技能表行 = leb(skillId) + 8 字节指纹 + 若干字段 + &lt;varint&gt; &lt;len&gt; "Skill…" &lt;图标长度&gt; "SpriteOutput/…"。
    /// 字段区里有 10 字节的超长 varint，不能按 varint 走；直接在行首 160 字节里找
    /// 「长度 4..16 + Skill… + 紧跟图标串」这个形状。没有触发键的行返回空串。
    /// </summary>
    public static string TriggerKey(byte[] skillRec, int skillId)
    {
        byte[] nd = Varint(skillId);
        int pos = 0;
        for (int occ = 0; occ < 64; occ++)
        {
            int i = IndexOf(skillRec, nd, pos);
            if (i < 0) return "";
            pos = i + 1;

            int lim = Math.Min(skillRec.Length, i + 160);
            for (int q = i + nd.Length; q < lim; q++)
            {
                int L = skillRec[q];
                if (L < 4 || L > 16) continue;
                if (!MatchAt(skillRec, q + 1, "Skill")) continue;

                bool ok = true;
                for (int k = 0; ok && k < L; k++)
                    if (!IsAsciiName(skillRec[q + 1 + k])) ok = false;
                if (!ok) continue;

                if (MatchAt(skillRec, q + 2 + L, IconPathBytes))
                    return Encoding.ASCII.GetString(skillRec, q + 1, L);
            }
        }
        return "";
    }

    // ---------------- 基础工具 ----------------

    private static bool IsAsciiName(byte c)
        => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '_';

    private static byte[] Slice(byte[] d, long off, int len)
    {
        var b = new byte[len];
        Buffer.BlockCopy(d, (int)off, b, 0, len);
        return b;
    }

    private static byte[] Varint(long value) => FixPoint.Varint(value);

    private static bool TryVarint(byte[] d, int pos, out long value, out int end)
    {
        value = 0;
        end = pos;
        if (pos < 0 || pos >= d.Length) return false;

        ulong v = 0;
        int shift = 0;
        int i = pos;
        while (i < d.Length && i - pos < 9)
        {
            byte b = d[i++];
            v |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0)
            {
                value = unchecked((long)v);
                end = i;
                return true;
            }
            shift += 7;
        }
        return false;
    }

    /// <summary>在 end 之前结束的最后一个 varint（图标长度字节前一个 varint 就是技能编号）。</summary>
    private static bool TryVarintBefore(byte[] d, int end, out long value, out int start, out int len)
    {
        value = 0;
        start = -1;
        len = 0;
        int lo = Math.Max(0, end - 7);
        for (int st = lo; st < end; st++)
        {
            if (st > 0 && (d[st - 1] & 0x80) != 0) continue;
            if (TryVarint(d, st, out long v, out int e) && e == end)
            {
                value = v;
                start = st;
                len = end - st;
                return true;
            }
        }
        return false;
    }

    private static bool MatchAt(byte[] d, int pos, byte[] needle)
    {
        if (pos < 0 || pos + needle.Length > d.Length) return false;
        for (int i = 0; i < needle.Length; i++)
            if (d[pos + i] != needle[i]) return false;
        return true;
    }

    private static bool MatchAt(byte[] d, int pos, string ascii)
    {
        if (pos < 0 || pos + ascii.Length > d.Length) return false;
        for (int i = 0; i < ascii.Length; i++)
            if (d[pos + i] != (byte)ascii[i]) return false;
        return true;
    }

    private static int IndexOf(byte[] hay, byte[] needle, int from) => IndexOf(hay, needle, from, hay.Length);

    private static int IndexOf(byte[] hay, byte[] needle, int from, int limit)
    {
        if (needle.Length == 0 || from < 0 || from >= hay.Length) return -1;
        int end = Math.Min(hay.Length, limit);
        if (end - from < needle.Length) return -1;
        int i = hay.AsSpan(from, end - from).IndexOf(needle);
        return i < 0 ? -1 : from + i;
    }

    private static int Count(byte[] hay, byte[] needle)
    {
        int n = 0, pos = 0;
        while (true)
        {
            int i = IndexOf(hay, needle, pos);
            if (i < 0) return n;
            n++;
            pos = i + needle.Length;
        }
    }
}
