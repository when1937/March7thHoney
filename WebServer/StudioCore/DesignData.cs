using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace HsrStudio.Core;

/// <summary>索引里的一条 DataEntry：一条记录。</summary>
public sealed record DataEntry(long Offset, int Size, ulong Hash);

/// <summary>索引里一个容器的 FileEntry。</summary>
public sealed record FileEntry(string ContainerMd5, long DeclaredSize, List<DataEntry> Entries);

/// <summary>
/// DesignData 的四层内容寻址链：
///   M_DesignV.bytes @0x1C → 索引 md5（每 4 字节组内逆序）
///   索引 DesignV_&lt;md5&gt;.bytes → 每个 FileEntry 的 16B digest = 容器 md5
///   容器 &lt;md5&gt;.bytes（文件名即内容 md5）
///   M_Design_ArchiveV.bytes → ContentHash = 索引 md5
/// </summary>
public sealed class DesignData
{
    /// <summary>数据目录。可在运行时切换（体检页「选择目录」）。</summary>
    public string Dir { get; private set; }

    /// <summary>缓存预算。容器最大 134MB，128MB 能装下常用的那些。</summary>
    private const long MaxCacheBytes = 128L * 1024 * 1024;

    private readonly object _gate = new();
    private readonly Dictionary<string, byte[]> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<string> _lru = new();                       // 头 = 最近使用
    private readonly Dictionary<string, LinkedListNode<string>> _nodes = new(StringComparer.OrdinalIgnoreCase);
    private long _cachedBytes;

    private long _dataVersion;

    // 元数据缓存：指针 / 索引 / FileEntry 字典。以文件 mtime+size 作版本戳，文件被外部改写时自动失效。
    private readonly object _metaGate = new();
    private long _ptrStamp = -1;
    private string _ptrMd5 = "";
    private long _ptrLen;
    private long _idxStamp = -1;
    private string _idxMd5 = "";
    private byte[]? _idx;
    private Dictionary<string, FileEntry>? _entryMap;

    /// <summary>数据版本号：指针/索引变化或 ClearCache 时递增，界面据此判断缓存是否过期。</summary>
    public long DataVersion => Interlocked.Read(ref _dataVersion);

    public DesignData(string dir) => Dir = dir;

    /// <summary>切换数据目录，同时丢掉旧缓存。</summary>
    public void SetDir(string dir)
    {
        Dir = dir;
        ClearCache();
    }

    /// <summary>目录可用：存在且有 M_DesignV.bytes。</summary>
    public bool IsUsable => GamePath.LooksValid(Dir);

    public static readonly string[] Hex32PatternHint = { "0123456789abcdef" };

    public static bool IsMd5Name(string name)
    {
        if (name.Length != 32) return false;
        foreach (char c in name)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                return false;
        return true;
    }

    /// <summary>读 M_DesignV 指针，返回（索引 md5，索引长度）。按文件 mtime+size 缓存。</summary>
    public (string IndexMd5, long IndexLen) ReadPointer()
    {
        var path = Path.Combine(Dir, "M_DesignV.bytes");
        if (!File.Exists(path)) throw new FileNotFoundException("找不到 M_DesignV.bytes", path);
        var fi = new FileInfo(path);
        long stamp = fi.LastWriteTimeUtc.Ticks ^ (fi.Length << 32);
        lock (_metaGate)
        {
            if (_ptrStamp == stamp && _ptrMd5.Length > 0) return (_ptrMd5, _ptrLen);
        }

        var b = File.ReadAllBytes(path);
        if (b.Length < 48 || b[0] != (byte)'S' || b[1] != (byte)'R' || b[2] != (byte)'M' || b[3] != (byte)'I')
            throw new InvalidDataException("M_DesignV.bytes 不是 SRMI 格式");

        var sb = new StringBuilder(32);
        for (int g = 0; g < 4; g++)
        {
            int p = 0x1C + g * 4;
            sb.Append(b[p + 3].ToString("x2"));
            sb.Append(b[p + 2].ToString("x2"));
            sb.Append(b[p + 1].ToString("x2"));
            sb.Append(b[p + 0].ToString("x2"));
        }
        long len = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(0x2C, 4));
        string md5 = sb.ToString();
        lock (_metaGate)
        {
            _ptrMd5 = md5;
            _ptrLen = len;
            _ptrStamp = stamp;
        }
        Interlocked.Increment(ref _dataVersion);
        return (md5, len);
    }

    public byte[] ReadIndex()
    {
        var (md5, len) = ReadPointer();
        var path = Path.Combine(Dir, $"DesignV_{md5}.bytes");
        if (!File.Exists(path)) throw new FileNotFoundException($"指针指向的索引不存在：{md5}", path);
        var fi = new FileInfo(path);
        long stamp = fi.LastWriteTimeUtc.Ticks ^ (fi.Length << 32);
        lock (_metaGate)
        {
            if (_idx != null && _idxMd5 == md5 && _idxStamp == stamp) return _idx;
        }

        var idx = File.ReadAllBytes(path);
        if (idx.Length != len) throw new InvalidDataException($"索引实际 {idx.Length} 字节，指针声明 {len}");
        lock (_metaGate)
        {
            _idx = idx;
            _idxMd5 = md5;
            _idxStamp = stamp;
            _entryMap = null;
        }
        Interlocked.Increment(ref _dataVersion);
        return idx;
    }

    /// <summary>按容器 md5 取 FileEntry（实例级缓存，索引变化后自动失效）。</summary>
    public FileEntry Locate(string containerMd5)
    {
        var idx = ReadIndex();
        lock (_metaGate)
        {
            if (_entryMap != null && _entryMap.TryGetValue(containerMd5, out var hit)) return hit;
        }
        var fe = LocateFileEntry(idx, containerMd5);
        lock (_metaGate)
        {
            _entryMap ??= new Dictionary<string, FileEntry>(StringComparer.OrdinalIgnoreCase);
            _entryMap[containerMd5] = fe;
        }
        return fe;
    }

    public static string Md5Hex(byte[] data) => Convert.ToHexString(MD5.HashData(data)).ToLowerInvariant();

    /// <summary>
    /// 按 16 字节容器摘要定位 FileEntry。
    /// 不能从 0x10 顺序遍历：FileEntry 之间夹着长度不定的尾部字段。
    /// 做法：摘要直查 + DataEntry offset 严格连续 + 末项 end == 声明 size。
    /// </summary>
    public static FileEntry LocateFileEntry(byte[] idx, string containerMd5)
    {
        byte[] target = Convert.FromHexString(containerMd5);
        int start = 8;
        while (true)
        {
            int pos = IndexOf(idx, target, start);
            if (pos < 0) throw new InvalidDataException($"索引里找不到容器摘要 {containerMd5}");
            start = pos + 1;
            if (pos < 8) continue;

            int sizePos = pos + 16, countPos = pos + 24, dataPos = pos + 28;
            if (dataPos > idx.Length) continue;
            long declared = (long)BinaryPrimitives.ReadUInt64BigEndian(idx.AsSpan(sizePos, 8));
            int count = (int)BinaryPrimitives.ReadUInt32BigEndian(idx.AsSpan(countPos, 4));
            if (count <= 0 || dataPos + (long)count * 16 > idx.Length) continue;

            var ents = new List<DataEntry>(count);
            long end = 0;
            bool ok = true;
            for (int i = 0; i < count; i++)
            {
                int q = dataPos + i * 16;
                long off = BinaryPrimitives.ReadUInt32BigEndian(idx.AsSpan(q + 12, 4));
                if (off != end) { ok = false; break; }
                int sz = (int)BinaryPrimitives.ReadUInt32BigEndian(idx.AsSpan(q + 8, 4));
                ulong hash = BinaryPrimitives.ReadUInt64BigEndian(idx.AsSpan(q, 8));
                ents.Add(new DataEntry(off, sz, hash));
                end = off + sz;
            }
            if (ok && end == declared) return new FileEntry(containerMd5, declared, ents);
        }
    }

    private static int IndexOf(byte[] hay, byte[] needle, int from)
    {
        if (needle.Length == 0 || from >= hay.Length) return -1;
        int start = Math.Max(0, from);
        int i = hay.AsSpan(start).IndexOf(needle);
        return i < 0 ? -1 : start + i;
    }

    /// <summary>容器文件实际路径：先查数据目录根，再查 cn 子目录（文本容器放在 cn 下）。</summary>
    public string? ContainerPath(string md5)
    {
        string p = Path.Combine(Dir, $"{md5}.bytes");
        if (File.Exists(p)) return p;
        string q = Path.Combine(Dir, "cn", $"{md5}.bytes");
        if (File.Exists(q)) return q;
        return null;
    }

    public byte[] Container(string md5)
    {
        lock (_gate)
        {
            if (_cache.TryGetValue(md5, out var hit))
            {
                Touch(md5);
                return hit;
            }
        }

        // 读盘放在锁外，避免大文件阻塞其它线程
        var path = ContainerPath(md5) ?? Path.Combine(Dir, $"{md5}.bytes");
        if (!File.Exists(path)) throw new FileNotFoundException($"容器不存在：{md5}", path);
        byte[] b = File.ReadAllBytes(path);

        lock (_gate)
        {
            // 双检：可能别的线程刚读完同一个
            if (_cache.TryGetValue(md5, out var again)) { Touch(md5); return again; }

            _cache[md5] = b;
            _nodes[md5] = _lru.AddFirst(md5);
            _cachedBytes += b.Length;
            Evict();
            return b;
        }
    }

    private void Touch(string md5)
    {
        if (!_nodes.TryGetValue(md5, out var node)) return;
        if (node.List == null) return;
        _lru.Remove(node);
        _lru.AddFirst(node);
    }

    /// <summary>超出预算就从头尾淘汰（刚加进来的在头部，不会被淘汰）。</summary>
    private void Evict()
    {
        while (_cachedBytes > MaxCacheBytes && _lru.Last != null)
        {
            string victim = _lru.Last.Value;
            _lru.RemoveLast();
            _nodes.Remove(victim);
            if (_cache.TryGetValue(victim, out var bytes))
            {
                _cachedBytes -= bytes.Length;
                _cache.Remove(victim);
            }
        }
    }

    /// <summary>主动压缩缓存（扫描结束后调用，回收峰值）。</summary>
    public void TrimCache()
    {
        lock (_gate) Evict();
    }

    public long CachedBytes
    {
        get { lock (_gate) return _cachedBytes; }
    }

    public void ClearCache()
    {
        lock (_gate)
        {
            _cache.Clear();
            _lru.Clear();
            _nodes.Clear();
            _cachedBytes = 0;
        }
        lock (_metaGate)
        {
            _ptrStamp = -1;
            _ptrMd5 = "";
            _ptrLen = 0;
            _idxStamp = -1;
            _idxMd5 = "";
            _idx = null;
            _entryMap = null;
        }
        Interlocked.Increment(ref _dataVersion);
    }

    public List<(string Md5, long Size)> Containers()
        => Directory.GetFiles(Dir, "*.bytes")
            .Select(p => Path.GetFileNameWithoutExtension(p))
            .Where(IsMd5Name)
            .Select(n => (n, new FileInfo(Path.Combine(Dir, n + ".bytes")).Length))
            .OrderByDescending(x => x.Item2)
            .ToList();

    /// <summary>在字节里找连续片段（返回所有起点）。用 Span.IndexOf，21MB 上也很快。</summary>
    public static List<long> FindAll(byte[] hay, byte[] needle, int from = 0)
    {
        var hits = new List<long>();
        if (needle.Length == 0 || from >= hay.Length) return hits;
        ReadOnlySpan<byte> span = hay.AsSpan();
        int pos = from;
        while (pos <= hay.Length - needle.Length)
        {
            int i = span.Slice(pos).IndexOf(needle);
            if (i < 0) break;
            hits.Add(pos + i);
            pos += i + 1;
        }
        return hits;
    }
}
