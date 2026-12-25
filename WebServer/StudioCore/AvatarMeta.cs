using System.IO;
using System.Text;
using System.Text.Json;

namespace HsrStudio.Core;

/// <summary>角色的运行时元数据（Lua 扫描缓存）：元素/命途/图标路径/已激活星魂等目录里没有的字段。</summary>
public sealed class AvatarMeta
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string PathRaw { get; set; } = "";
    public string ElementRaw { get; set; } = "";
    public string RarityRaw { get; set; } = "";
    public string MiniPath { get; set; } = "";
    public string SidePath { get; set; } = "";
    public int Eidolon { get; set; }
    /// <summary>归一化后的元素 key：Physical/Fire/Ice/Lightning/Wind/Quantum/Imaginary。</summary>
    public string ElementKey { get; set; } = "";
    /// <summary>归一化后的命途 key：Warrior/Warlock/Rogue/Shaman/Mage/Elation/Knight/Memory/Priest。</summary>
    public string PathKey { get; set; } = "";
}

/// <summary>avatar_meta.json 存取 + 元素/命途 key 归一化与中文名映射。</summary>
public sealed class AvatarMetaStore
{
    public string Time { get; set; } = "";
    public Dictionary<long, AvatarMeta> Entries { get; set; } = new();

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "avatar_meta.json");

    public static readonly (string Key, string Zh)[] Elements =
    {
        ("Physical", "物理"), ("Fire", "火"), ("Ice", "冰"), ("Lightning", "雷"),
        ("Wind", "风"), ("Quantum", "量子"), ("Imaginary", "虚数"),
    };

    public static readonly (string Key, string Zh)[] Paths =
    {
        ("Warrior", "毁灭"), ("Warlock", "虚无"), ("Rogue", "巡猎"), ("Shaman", "同谐"),
        ("Mage", "智识"), ("Elation", "欢愉"), ("Knight", "存护"), ("Memory", "记忆"), ("Priest", "丰饶"),
    };

    public static string ElementZh(string? key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        foreach (var e in Elements) if (string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase)) return e.Zh;
        return key!;
    }

    public static string PathZh(string? key)
    {
        if (string.IsNullOrEmpty(key)) return "";
        foreach (var p in Paths) if (string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)) return p.Zh;
        return key!;
    }

    /// <summary>从任意原始串（图标路径 / 枚举名）里识别元素 key；识别不了返回空串。</summary>
    public static string NormalizeElement(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        string s = raw!;
        // 先匹配长/易混的：Imaginary / Lightning / Thunder / Physical / Quantum / Wind / Ice / Fire
        if (Contains(s, "Imaginary")) return "Imaginary";
        if (Contains(s, "Lightning") || Contains(s, "Thunder")) return "Lightning";
        if (Contains(s, "Physical")) return "Physical";
        if (Contains(s, "Quantum")) return "Quantum";
        if (Contains(s, "Wind")) return "Wind";
        if (Contains(s, "Ice")) return "Ice";
        if (Contains(s, "Fire")) return "Fire";
        return "";
    }

    /// <summary>从任意原始串（AvatarBaseType / 路径图标名）里识别命途 key；识别不了返回空串。</summary>
    public static string NormalizePath(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        string s = raw!;
        foreach (var p in Paths)
            if (Contains(s, p.Key)) return p.Key;
        return "";
    }

    private static bool Contains(string haystack, string needle)
        => haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

    public AvatarMeta? Get(long id)
        => Entries.TryGetValue(id, out var m) ? m : null;

    public static AvatarMetaStore Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<AvatarMetaStore>(File.ReadAllText(path, Encoding.UTF8));
                if (s != null) { s.Entries ??= new(); return s; }
            }
        }
        catch { /* 缓存损坏按空处理 */ }
        return new AvatarMetaStore();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = false }),
            new UTF8Encoding(false));
    }
}
