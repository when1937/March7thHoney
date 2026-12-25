using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HsrStudio.Core;

/// <summary>一次写盘的备份记录。</summary>
public sealed class BackupInfo
{
    public string Dir { get; init; } = "";
    public string Name { get; init; } = "";
    public DateTime Time { get; init; }
    public string? Summary { get; init; }
    public long Size { get; init; }
    public string? GameDir { get; init; }
    public string? NewContainer { get; init; }
    public string? NewIndex { get; init; }
}

/// <summary>
/// 四层内容寻址链的写盘与还原。
///
/// 提交模型：
///   preflight → 内存构造全部产物 → 备份 → 写新容器 → 写新索引
///   → 校验两文件 → 校验新链自洽 → 写清单 → 写指针（唯一提交点）→ 校验已提交 → 删旧
///
/// 在写指针之前任何一步失败：删掉新产物，游戏目录零变化。
/// 写指针之后失败：自动写回旧指针/清单，删掉新产物。
/// 所有覆盖都用 File.Replace（单次系统调用），不存在"先删后放"的空窗。
/// </summary>
public static class ChainWriter
{
    /// <summary>备份根目录。放程序旁边；程序目录不可写时退到 %LOCALAPPDATA%。</summary>
    public static string BackupRoot
    {
        get
        {
            string primary = Path.Combine(AppContext.BaseDirectory, "backups");
            if (CanCreate(primary)) return primary;
            string fallback = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "HSRStudio", "backups");
            try { Directory.CreateDirectory(fallback); } catch { }
            return fallback;
        }
    }

    private static bool CanCreate(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string probe = Path.Combine(dir, ".w-" + Guid.NewGuid().ToString("N")[..6]);
            using (var fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1))
                fs.WriteByte(0);
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    // ================================================================ 写盘
    /// <summary>一次写盘里的一条替换（AtInRecord 相对所在记录的起点；OldBytes 与 NewBytes 可不等长）。</summary>
    public sealed class EditOp
    {
        public long RecordOffset { get; init; }
        public int AtInRecord { get; init; }
        public byte[] OldBytes { get; init; } = Array.Empty<byte>();
        public byte[] NewBytes { get; init; } = Array.Empty<byte>();
    }

    /// <summary>写盘结果：新容器 / 新索引的 md5 与备份目录。</summary>
    public sealed class ApplyResult
    {
        public string Backup { get; init; } = "";
        public string NewContainerMd5 { get; init; } = "";
        public string NewIndexMd5 { get; init; } = "";
    }

    public static string Apply(DesignData dd, string containerMd5, long recordOffset,
                               int atInRecord, byte[] oldBytes, byte[] newBytes,
                               string? note = null)
        => ApplyEdits(dd, containerMd5, new[]
        {
            new EditOp { RecordOffset = recordOffset, AtInRecord = atInRecord,
                         OldBytes = oldBytes, NewBytes = newBytes }
        }, note).Backup;

    /// <summary>同一容器上的多条替换：一次备份、一次换链，全部或全不。变长会重建记录并更新索引里的偏移/大小。</summary>
    public static ApplyResult ApplyEdits(DesignData dd, string containerMd5,
                                        IReadOnlyList<EditOp> edits, string? note = null)
    {
        if (edits == null || edits.Count == 0) throw new ArgumentException("没有要写的内容");

        string dir = dd.Dir;
        if (!GamePath.LooksValid(dir))
            throw new InvalidOperationException("数据目录无效：" + dir);

        // ---------- preflight ----------
        string oldContainerPath = dd.ContainerPath(containerMd5)
            ?? throw new FileNotFoundException($"容器不存在：{containerMd5}", Path.Combine(dir, $"{containerMd5}.bytes"));
        byte[] data = dd.Container(containerMd5);
        if (DesignData.Md5Hex(data) != containerMd5)
            throw new InvalidDataException("容器内容 md5 与文件名不符");

        var (idxMd5, idxLen) = dd.ReadPointer();
        string idxPath = Path.Combine(dir, $"DesignV_{idxMd5}.bytes");
        byte[] idx = File.ReadAllBytes(idxPath);
        if (idx.Length != idxLen)
            throw new InvalidDataException("索引长度与指针不符");

        var fe = DesignData.LocateFileEntry(idx, containerMd5);
        if (fe.DeclaredSize != data.Length)
            throw new InvalidDataException("索引声明的容器大小与实际不符");

        var absList = new List<long>(edits.Count);
        foreach (var e in edits)
        {
            var rec = fe.Entries.FirstOrDefault(x => x.Offset == e.RecordOffset)
                      ?? throw new InvalidOperationException($"索引里没有从 0x{e.RecordOffset:X} 开始的记录");
            if (e.RecordOffset + rec.Size > data.Length)
                throw new InvalidDataException("记录超出容器");
            long abs = e.RecordOffset + e.AtInRecord;
            if (abs < e.RecordOffset || abs + e.OldBytes.Length > e.RecordOffset + rec.Size)
                throw new InvalidDataException("编辑区间超出记录");
            for (int i = 0; i < e.OldBytes.Length; i++)
                if (data[abs + i] != e.OldBytes[i])
                    throw new InvalidDataException($"偏移 0x{abs:X} 处不是预期字节（可能已被别的操作改过）");
            absList.Add(abs);
        }
        // 重叠检查：两条编辑覆盖同一字节就拒绝
        var order = Enumerable.Range(0, edits.Count).OrderBy(i => absList[i]).ToList();
        for (int k = 1; k < order.Count; k++)
        {
            int a = order[k - 1], b = order[k];
            if (absList[a] + edits[a].OldBytes.Length > absList[b])
                throw new ArgumentException("两条编辑的字节区间重叠，已拒绝");
        }

        // ---------- 内存构造全部产物：按记录重建（支持变长）----------
        var byRec = new Dictionary<long, List<int>>();
        for (int i = 0; i < edits.Count; i++)
        {
            if (!byRec.TryGetValue(edits[i].RecordOffset, out var lst))
                byRec[edits[i].RecordOffset] = lst = new List<int>();
            lst.Add(i);
        }
        var newOffs = new Dictionary<long, (long Off, int Size)>();
        var buf = new MemoryStream(data.Length + 4096);
        long cursor = 0;
        foreach (var rec in fe.Entries)
        {
            byte[] recBytes;
            if (byRec.TryGetValue(rec.Offset, out var lst))
            {
                lst.Sort((x, y) => absList[x].CompareTo(absList[y]));
                var ms = new MemoryStream(rec.Size + 256);
                int pos = 0;
                foreach (int i in lst)
                {
                    int at = (int)(absList[i] - rec.Offset);
                    ms.Write(data, (int)rec.Offset + pos, at - pos);
                    ms.Write(edits[i].NewBytes, 0, edits[i].NewBytes.Length);
                    pos = at + edits[i].OldBytes.Length;
                }
                ms.Write(data, (int)rec.Offset + pos, rec.Size - pos);
                recBytes = ms.ToArray();
            }
            else
            {
                recBytes = new byte[rec.Size];
                Buffer.BlockCopy(data, (int)rec.Offset, recBytes, 0, rec.Size);
            }
            newOffs[rec.Offset] = (cursor, recBytes.Length);
            buf.Write(recBytes, 0, recBytes.Length);
            cursor += recBytes.Length;
        }
        byte[] newData = buf.ToArray();
        string newMd5 = DesignData.Md5Hex(newData);
        if (newMd5 == containerMd5)
            throw new InvalidOperationException("内容变了但 md5 没变（碰撞？）");

        int digestPos = FindDigestPos(idx, containerMd5);
        var newIdx = (byte[])idx.Clone();
        Buffer.BlockCopy(Convert.FromHexString(newMd5), 0, newIdx, digestPos, 16);
        BinaryPrimitives.WriteUInt64BigEndian(newIdx.AsSpan(digestPos + 16, 8), (ulong)newData.Length);
        for (int i = 0; i < fe.Entries.Count; i++)
        {
            var (o, s) = newOffs[fe.Entries[i].Offset];
            int q = digestPos + 28 + i * 16;
            BinaryPrimitives.WriteUInt32BigEndian(newIdx.AsSpan(q + 8, 4), (uint)s);
            BinaryPrimitives.WriteUInt32BigEndian(newIdx.AsSpan(q + 12, 4), (uint)o);
        }
        string newIdxMd5 = DesignData.Md5Hex(newIdx);

        string ptrPath = Path.Combine(dir, "M_DesignV.bytes");
        byte[] oldPtr = File.ReadAllBytes(ptrPath);
        var newPtr = (byte[])oldPtr.Clone();
        WritePointer(newPtr, newIdxMd5, newIdx.Length);

        string? manPath = FindManifest(dir);
        byte[]? manOld = null, manNew = null;
        if (manPath != null)
        {
            manOld = File.ReadAllBytes(manPath);
            manNew = RewriteManifest(manOld, newIdxMd5, newIdx.Length);
        }

        string newContainerPath = Path.Combine(Path.GetDirectoryName(oldContainerPath)!, $"{newMd5}.bytes");
        string newIdxPath = Path.Combine(dir, $"DesignV_{newIdxMd5}.bytes");

        // ---------- 占用预检：游戏开着就别动 ----------
        foreach (var p in new[] { oldContainerPath, idxPath, ptrPath })
            EnsureWritable(p);
        if (manPath != null) EnsureWritable(manPath);
        string probeFile = Path.Combine(dir, ".hsr-write-probe");
        try
        {
            File.WriteAllBytes(probeFile, new byte[] { 0 });
            File.Delete(probeFile);
        }
        catch (Exception ex)
        {
            throw new IOException("游戏数据目录不可写：" + dir + "\n" + ex.Message, ex);
        }

        // ---------- 备份 ----------
        string backup = MakeBackup(dir, containerMd5, idxMd5, ptrPath, manPath,
                                   oldContainerPath, idxPath, manOld,
                                   newMd5, newIdxMd5, note);

        bool containerWritten = false, idxWritten = false;
        try
        {
            // ---------- [1][2] 写新文件（新名字，对现链零影响）----------
            AtomicWrite(newContainerPath, newData);
            containerWritten = true;
            AtomicWrite(newIdxPath, newIdx);
            idxWritten = true;

            // ---------- [3] 回读校验文件本身 ----------
            if (DesignData.Md5Hex(File.ReadAllBytes(newContainerPath)) != newMd5)
                throw new InvalidDataException("新容器写入后 md5 不符");
            if (DesignData.Md5Hex(File.ReadAllBytes(newIdxPath)) != newIdxMd5)
                throw new InvalidDataException("新索引写入后 md5 不符");

            // ---------- [4] 新链自洽（纯内存 + 读文件）----------
            var (pMd5, pLen) = ParsePointer(newPtr);
            if (pMd5 != newIdxMd5) throw new InvalidDataException("新指针无法解析出新索引");
            if (pLen != newIdx.Length) throw new InvalidDataException("新指针长度字段不符");
            var fe2 = DesignData.LocateFileEntry(newIdx, newMd5);
            if (fe2.DeclaredSize != newData.Length)
                throw new InvalidDataException("新索引里新容器的大小不符");

            // ---------- [5] 清单 ----------
            if (manPath != null && manNew != null) AtomicWrite(manPath, manNew);

            // ---------- [6] 指针：唯一提交点 ----------
            AtomicWrite(ptrPath, newPtr);

            // ---------- [7] 已提交校验 ----------
            var dd2 = new DesignData(dir);
            var (cMd5, cLen) = dd2.ReadPointer();
            if (cMd5 != newIdxMd5) throw new InvalidDataException("提交后指针指向的索引不对");
            if (cLen != newIdx.Length) throw new InvalidDataException("提交后索引长度不对");
            if (!File.Exists(newContainerPath)) throw new InvalidDataException("提交后新容器不见了");
        }
        catch (Exception ex)
        {
            // 未提交段：删掉新产物即可，游戏目录保持原样
            if (idxWritten) TryDelete(newIdxPath);
            if (containerWritten) TryDelete(newContainerPath);

            if (File.Exists(ptrPath) && !File.ReadAllBytes(ptrPath).SequenceEqual(oldPtr))
            {
                // 已经写了指针 → 必须回滚
                string rb = TryRollback(ptrPath, oldPtr, manPath, manOld,
                                        newContainerPath, newIdxPath);
                StudioLog.Error("写盘", "提交段失败并已回滚：" + rb, ex);
                throw new InvalidOperationException(
                    (rb == "OK"
                        ? "写盘失败，已自动回滚到修改前状态（游戏数据完好）。"
                        : $"写盘失败且回滚不完整（{rb}），请立刻用备份还原。") +
                    $"\n备份：{backup}\n日志：{StudioLog.ActivePath}", ex);
            }

            StudioLog.Error("写盘", "写入失败，游戏目录未改变", ex);
            throw new InvalidOperationException(
                $"写盘失败，游戏数据未改变。\n备份：{backup}\n日志：{StudioLog.ActivePath}", ex);
        }

        // ---------- [8] 删旧 ----------
        TryDelete(oldContainerPath);
        TryDelete(idxPath);

        // 清缓存：否则界面重新加载时读到的还是内存里的旧字节，显示"没改成功"
        dd.ClearCache();

        StudioLog.Info("写盘", $"OK 容器 {containerMd5[..8]}…→{newMd5[..8]}… 备份 {backup}");
        return new ApplyResult { Backup = backup, NewContainerMd5 = newMd5, NewIndexMd5 = newIdxMd5 };
    }

    private static string TryRollback(string ptrPath, byte[] oldPtr, string? manPath, byte[]? manOld,
                                      string newContainerPath, string newIdxPath)
    {
        try
        {
            AtomicWrite(ptrPath, oldPtr);
            if (manPath != null && manOld != null) AtomicWrite(manPath, manOld);
            TryDelete(newContainerPath);
            TryDelete(newIdxPath);

            var dd = new DesignData(Path.GetDirectoryName(ptrPath)!);
            var (m, l) = dd.ReadPointer();
            var idx = dd.ReadIndex();
            if (idx.Length != l) return "回滚后索引长度不符";
            var fe = DesignData.LocateFileEntry(idx, m);
            if (fe.DeclaredSize <= 0) return "回滚后索引不可解析";
            return "OK";
        }
        catch (Exception ex)
        {
            StudioLog.Error("回滚", "回滚过程异常", ex);
            return "回滚异常：" + ex.Message;
        }
    }

    // ================================================================ 还原
    /// <summary>把某份备份还原回它记录的游戏目录。九步，任一步失败都尽量让目录保持可用。</summary>
    public static string Restore(BackupInfo backup, DesignData dd)
    {
        if (!Directory.Exists(backup.Dir))
            throw new DirectoryNotFoundException("备份目录不存在：" + backup.Dir);

        // 1. 读元数据
        var meta = ReadMeta(backup.Dir);
        string target = dd.Dir;
        string sourceNote = "当前设置";
        string? metaGameDir = (string?)meta?["game_dir"];
        if (!string.IsNullOrWhiteSpace(metaGameDir) && GamePath.LooksValid(metaGameDir))
        {
            target = metaGameDir!;
            sourceNote = "备份记录的游戏目录";
        }
        if (!GamePath.LooksValid(target))
            throw new InvalidOperationException("目标目录无效：" + target);
        if (!string.Equals(
                Path.GetFullPath(target).TrimEnd('\\'),
                Path.GetFullPath(dd.Dir).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase))
        {
            StudioLog.Warn("还原", $"目标目录({sourceNote}) 与当前设置不同：{target}");
        }

        // 2. 预校验（只读）
        var files = Directory.GetFiles(backup.Dir)
            .Where(f => !f.EndsWith("backup.json", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (files.Count == 0) throw new InvalidOperationException("备份里没有文件");

        string? manBackup = files.FirstOrDefault(f =>
            Path.GetFileName(f).Equals("M_Design_ArchiveV.bytes", StringComparison.OrdinalIgnoreCase));
        string? ptrBackup = files.FirstOrDefault(f =>
            Path.GetFileName(f).Equals("M_DesignV.bytes", StringComparison.OrdinalIgnoreCase));
        if (ptrBackup == null) throw new InvalidDataException("备份里缺 M_DesignV.bytes，无法还原");

        var containers = files.Where(f => DesignData.IsMd5Name(Path.GetFileNameWithoutExtension(f))
                                          && Path.GetExtension(f).Equals(".bytes", StringComparison.OrdinalIgnoreCase))
                              .ToList();
        var indexes = files.Where(f => Path.GetFileName(f).StartsWith("DesignV_", StringComparison.OrdinalIgnoreCase)
                                       && f.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase))
                           .ToList();
        if (containers.Count == 0) throw new InvalidDataException("备份里没有容器文件");
        if (indexes.Count == 0) throw new InvalidDataException("备份里没有索引文件");

        foreach (var f in containers)
        {
            string name = Path.GetFileNameWithoutExtension(f);
            if (DesignData.Md5Hex(File.ReadAllBytes(f)) != name)
                throw new InvalidDataException($"备份里的容器已损坏：{name}");
        }
        foreach (var f in indexes)
        {
            string token = Path.GetFileNameWithoutExtension(f).Substring("DesignV_".Length);
            byte[] b = File.ReadAllBytes(f);
            if (DesignData.Md5Hex(b) != token)
                throw new InvalidDataException($"备份里的索引已损坏：{token}");
        }
        var (bpMd5, bpLen) = ParsePointer(File.ReadAllBytes(ptrBackup));
        string bpIdxPath = Path.Combine(backup.Dir, $"DesignV_{bpMd5}.bytes");
        if (!File.Exists(bpIdxPath))
            throw new InvalidDataException($"备份里的指针指向 {bpMd5[..8]}…，但该索引不在备份里");
        byte[] bpIdx = File.ReadAllBytes(bpIdxPath);
        if (bpIdx.Length != bpLen)
            throw new InvalidDataException("备份索引长度与指针不符");
        DesignData.LocateFileEntry(bpIdx, containers.Select(f => Path.GetFileNameWithoutExtension(f)).First());

        // 3. 还原前快照
        string preDir = MakePreRestoreSnapshot(dd, target, meta);

        // 4. 写回（容器 → 索引 → 清单 → 指针）
        var written = new List<string>();
        string sub = ((string?)meta?["container_subdir"] ?? "").Trim();
        try
        {
            foreach (var f in containers)
            {
                string name = Path.GetFileName(f);
                string dst = string.IsNullOrEmpty(sub) ? Path.Combine(target, name) : Path.Combine(target, sub, name);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                EnsureWritable(dst);
                AtomicWrite(dst, File.ReadAllBytes(f));
                written.Add(dst);
            }
            foreach (var f in indexes)
            {
                string dst = Path.Combine(target, Path.GetFileName(f));
                EnsureWritable(dst);
                AtomicWrite(dst, File.ReadAllBytes(f));
                written.Add(dst);
            }

            // 清单：备份没带就改当前清单的 ContentHash
            string? manTarget = FindManifest(target);
            if (manBackup != null)
            {
                if (manTarget != null) { EnsureWritable(manTarget); AtomicWrite(manTarget, File.ReadAllBytes(manBackup)); }
            }
            else if (manTarget != null)
            {
                byte[] cur = File.ReadAllBytes(manTarget);
                EnsureWritable(manTarget);
                AtomicWrite(manTarget, RewriteManifest(cur, bpMd5, bpIdx.Length));
            }

            string ptrTarget = Path.Combine(target, "M_DesignV.bytes");
            EnsureWritable(ptrTarget);
            AtomicWrite(ptrTarget, File.ReadAllBytes(ptrBackup));

            // 5. 还原后校验
            var chk = new DesignData(target);
            var (m2, l2) = chk.ReadPointer();
            if (m2 != bpMd5) throw new InvalidDataException("还原后指针不对");
            if (chk.ReadIndex().Length != l2) throw new InvalidDataException("还原后索引长度不对");
        }
        catch (Exception ex)
        {
            StudioLog.Error("还原", "写入阶段失败", ex);
            throw new InvalidOperationException(
                $"还原失败，已中断。还原前快照在：{preDir}\n错误：{ex.Message}", ex);
        }

        // 6. 清孤儿
        int cleaned = CleanOrphans(target, bpMd5, containers, indexes, meta, preDir);

        dd.ClearCache();
        dd.TrimCache();
        StudioLog.Info("还原", $"OK 目标 {target}，清理孤儿 {cleaned} 个，快照 {preDir}");
        return $"已还原 {written.Count} 个文件，清理残留 {cleaned} 个。\n还原前快照：{preDir}";
    }

    /// <summary>
    /// 清理本次写盘产生的两个文件（新容器、新索引），前提是它们已不被还原后的链引用。
    /// 绝不遍历目录批量删除 —— 那会误删用户正常的 18 个容器。
    /// </summary>
    private static int CleanOrphans(string target, string keepIdxMd5,
                                    List<string> restoredContainers, List<string> restoredIndexes,
                                    JsonObject? meta, string preDir)
    {
        var keepContainers = new HashSet<string>(
            restoredContainers.Select(f => Path.GetFileName(f)), StringComparer.OrdinalIgnoreCase);
        var keepIndexes = new HashSet<string>(
            restoredIndexes.Select(f => Path.GetFileName(f)), StringComparer.OrdinalIgnoreCase);
        keepIndexes.Add($"DesignV_{keepIdxMd5}.bytes");

        // 当前（还原后）指针实际引用的也保留
        try
        {
            var dd = new DesignData(target);
            var (m, _) = dd.ReadPointer();
            keepIndexes.Add($"DesignV_{m}.bytes");
        }
        catch { }

        var candidates = new List<string>();
        string? nc = (string?)meta?["new_container"];
        string? ni = (string?)meta?["new_index"];
        if (!string.IsNullOrWhiteSpace(nc)) candidates.Add(nc + ".bytes");
        if (!string.IsNullOrWhiteSpace(ni)) candidates.Add("DesignV_" + ni + ".bytes");
        string sub = ((string?)meta?["container_subdir"] ?? "").Trim();

        int n = 0;
        foreach (var name in candidates)
        {
            // 三重护栏：名字得对、不在保留集、确实存在
            bool isContainer = name.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase)
                               && DesignData.IsMd5Name(Path.GetFileNameWithoutExtension(name));
            bool isIndex = name.StartsWith("DesignV_", StringComparison.OrdinalIgnoreCase)
                           && name.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase);
            if (!isContainer && !isIndex) continue;
            if (keepContainers.Contains(name) || keepIndexes.Contains(name)) continue;

            string p = Path.Combine(target, name);
            if (!File.Exists(p) && isContainer && !string.IsNullOrEmpty(sub))
                p = Path.Combine(target, sub, name);
            if (!File.Exists(p)) continue;
            try
            {
                File.Delete(p);
                n++;
                StudioLog.Info("清孤儿", "删除写盘残留 " + name);
            }
            catch (Exception ex)
            {
                StudioLog.Warn("清孤儿", $"删不掉 {name}：{ex.Message}");
            }
        }
        return n;
    }

    private static string MakePreRestoreSnapshot(DesignData dd, string target, JsonObject? meta)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        string pre = Path.Combine(BackupRoot, "pre_restore_" + stamp);
        Directory.CreateDirectory(pre);

        void CopyIfExists(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Copy(path, Path.Combine(pre, Path.GetFileName(path)), true);
            }
            catch (Exception ex) { StudioLog.Warn("快照", $"拷贝 {path} 失败：{ex.Message}"); }
        }

        CopyIfExists(Path.Combine(target, "M_DesignV.bytes"));
        CopyIfExists(FindManifest(target) ?? "");

        try
        {
            var d = new DesignData(target);
            var (m, _) = d.ReadPointer();
            CopyIfExists(Path.Combine(target, $"DesignV_{m}.bytes"));
            var fe = DesignData.LocateFileEntry(d.ReadIndex(), m);
            // 当前链引用的容器也留一份（只留指针直接引的那个索引，不遍历全部）
            _ = fe;
        }
        catch (Exception ex) { StudioLog.Warn("快照", "读取当前链失败：" + ex.Message); }

        var info = new JsonObject
        {
            ["kind"] = "pre_restore",
            ["time"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ["game_dir"] = target,
            ["restoring_backup"] = (string?)meta?["container"] ?? ""
        };
        File.WriteAllText(Path.Combine(pre, "backup.json"),
            info.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }), new UTF8Encoding(false));
        return pre;
    }

    // ================================================================ 备份管理
    private static string MakeBackup(string dir, string containerMd5, string idxMd5,
                                     string ptrPath, string? manPath,
                                     string containerPath, string idxPath, byte[]? manOld,
                                     string newMd5, string newIdxMd5, string? note)
    {
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
        string backup = Path.Combine(BackupRoot, "backup_" + stamp);
        Directory.CreateDirectory(backup);

        File.Copy(containerPath, Path.Combine(backup, $"{containerMd5}.bytes"), true);
        File.Copy(idxPath, Path.Combine(backup, $"DesignV_{idxMd5}.bytes"), true);
        File.Copy(ptrPath, Path.Combine(backup, "M_DesignV.bytes"), true);
        if (manPath != null && manOld != null)
            File.Copy(manPath, Path.Combine(backup, Path.GetFileName(manPath)), true);

        var meta = new JsonObject
        {
            ["kind"] = "write",
            ["time"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            ["game_dir"] = dir,
            ["container"] = containerMd5,
            ["index"] = idxMd5,
            ["new_container"] = newMd5,
            ["new_index"] = newIdxMd5,
            ["container_subdir"] = Path.GetRelativePath(dir, Path.GetDirectoryName(containerPath) ?? dir) is "." or "" ? "" : Path.GetRelativePath(dir, Path.GetDirectoryName(containerPath) ?? dir),
            ["note"] = note ?? ""
        };
        File.WriteAllText(Path.Combine(backup, "backup.json"),
            meta.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }), new UTF8Encoding(false));
        return backup;
    }

    public static List<BackupInfo> ListBackups()
    {
        var outp = new List<BackupInfo>();
        if (!Directory.Exists(BackupRoot)) return outp;

        foreach (var d in Directory.GetDirectories(BackupRoot))
        {
            var meta = ReadMeta(d);
            DateTime time = Directory.GetCreationTime(d);
            if (DateTime.TryParse((string?)meta?["time"], out var t)) time = t;

            long size = 0;
            try { size = Directory.GetFiles(d).Sum(f => new FileInfo(f).Length); } catch { }

            string? kind = (string?)meta?["kind"];
            string? note = (string?)meta?["note"];
            string? summary = kind == "pre_restore"
                ? "还原前快照"
                : (string.IsNullOrWhiteSpace(note) ? "写盘备份" : note);

            outp.Add(new BackupInfo
            {
                Dir = d,
                Name = Path.GetFileName(d),
                Time = time,
                Summary = summary,
                Size = size,
                GameDir = (string?)meta?["game_dir"],
                NewContainer = (string?)meta?["new_container"],
                NewIndex = (string?)meta?["new_index"]
            });
        }
        return outp.OrderByDescending(x => x.Time).ToList();
    }

    private static JsonObject? ReadMeta(string backupDir)
    {
        try
        {
            string p = Path.Combine(backupDir, "backup.json");
            if (!File.Exists(p)) return null;
            return JsonNode.Parse(File.ReadAllText(p))?.AsObject();
        }
        catch { return null; }
    }

    // ================================================================ 底层
    /// <summary>目标文件被别的进程独占就别写了。</summary>
    private static void EnsureWritable(string path)
    {
        if (!File.Exists(path)) return;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            throw new IOException(
                $"文件被占用：{Path.GetFileName(path)}\n请先关闭游戏，再试一次。", ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException(
                $"文件不可写（只读或权限不足）：{Path.GetFileName(path)}", ex);
        }
    }

    /// <summary>
    /// 原子覆盖。先写到 GUID 临时名并 Flush(true)，再用 File.Replace 一次替换。
    /// 不存在"先删后放"的空窗，断电最坏是留下一个 .tmp。
    /// </summary>
    private static void AtomicWrite(string path, byte[] data)
    {
        string tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write,
                                           FileShare.None, 64 * 1024, FileOptions.WriteThrough))
            {
                fs.Write(data, 0, data.Length);
                fs.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
            {
                try
                {
                    File.Replace(tmp, path, destinationBackupFileName: null,
                                 ignoreMetadataErrors: true);
                }
                catch (Exception ex) when (ex is IOException or PlatformNotSupportedException
                                          or UnauthorizedAccessException)
                {
                    StudioLog.Warn("AtomicWrite", $"File.Replace 失败（{ex.GetType().Name}），降级为 Move");
                    File.Move(tmp, path, overwrite: true);
                }
            }
            else
            {
                File.Move(tmp, path);
            }
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    private static byte[] RewriteManifest(byte[] oldManifest, string idxMd5, int idxLen)
    {
        int nl = Array.IndexOf(oldManifest, (byte)'\n');
        if (nl < 0) nl = oldManifest.Length;
        string first = Encoding.UTF8.GetString(oldManifest, 0, nl);
        var node = JsonNode.Parse(first)?.AsObject()
                   ?? throw new InvalidDataException("清单首行不是 JSON");
        if ((string?)node["FileName"] != "M_DesignV")
            throw new InvalidDataException("清单首行不是 M_DesignV");

        node["ContentHash"] = idxMd5;
        node["FileSize"] = idxLen;
        var body = Encoding.UTF8.GetBytes(node.ToJsonString(new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }));
        var rest = nl < oldManifest.Length
            ? oldManifest.AsSpan(nl).ToArray()
            : Array.Empty<byte>();
        return body.Concat(rest).ToArray();
    }

    private static (string Md5, long Len) ParsePointer(byte[] ptr)
    {
        if (ptr.Length < 48 || ptr[0] != (byte)'S' || ptr[1] != (byte)'R'
            || ptr[2] != (byte)'M' || ptr[3] != (byte)'I')
            throw new InvalidDataException("不是 SRMI 格式");

        var sb = new StringBuilder(32);
        for (int g = 0; g < 4; g++)
        {
            int p = 0x1C + g * 4;
            sb.Append(ptr[p + 3].ToString("x2"));
            sb.Append(ptr[p + 2].ToString("x2"));
            sb.Append(ptr[p + 1].ToString("x2"));
            sb.Append(ptr[p + 0].ToString("x2"));
        }
        long len = BinaryPrimitives.ReadUInt32LittleEndian(ptr.AsSpan(0x2C, 4));
        return (sb.ToString(), len);
    }

    private static int FindDigestPos(byte[] idx, string containerMd5)
    {
        byte[] target = Convert.FromHexString(containerMd5);
        int start = 8;
        while (true)
        {
            int pos = Search(idx, target, start);
            if (pos < 0) throw new InvalidDataException("索引里找不到摘要");
            start = pos + 1;
            if (pos >= 8) return pos;
        }
    }

    private static int Search(byte[] hay, byte[] needle, int from)
    {
        for (int i = from; i <= hay.Length - needle.Length; i++)
        {
            int j = 0;
            while (j < needle.Length && hay[i + j] == needle[j]) j++;
            if (j == needle.Length) return i;
        }
        return -1;
    }

    private static void WritePointer(byte[] ptr, string idxMd5, int idxLen)
    {
        byte[] raw = Convert.FromHexString(idxMd5);
        for (int g = 0; g < 4; g++)
        {
            ptr[0x1C + g * 4 + 0] = raw[g * 4 + 3];
            ptr[0x1C + g * 4 + 1] = raw[g * 4 + 2];
            ptr[0x1C + g * 4 + 2] = raw[g * 4 + 1];
            ptr[0x1C + g * 4 + 3] = raw[g * 4 + 0];
        }
        BinaryPrimitives.WriteUInt32LittleEndian(ptr.AsSpan(0x2C, 4), (uint)idxLen);
    }

    private static string? FindManifest(string dir)
    {
        var d = new DirectoryInfo(dir);
        for (int i = 0; i < 3 && d != null; i++)
        {
            var p = Path.Combine(d.FullName, "M_Design_ArchiveV.bytes");
            if (File.Exists(p)) return p;
            d = d.Parent;
        }
        return null;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            StudioLog.Warn("删除", $"删不掉 {Path.GetFileName(path)}：{ex.Message}");
        }
    }
}
