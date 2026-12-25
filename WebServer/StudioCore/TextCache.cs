using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HsrStudio.Core;

/// <summary>
/// 文本缓存（texts.json）：Textmap 按字符串 key 解析出来的中文文本，
/// 用于星魂名/描述（AvatarRankName_* / AvatarRankDesc_*）、行迹额外能力描述等目录里只存 key 的字段。
/// </summary>
public sealed class TextCache
{
    public Dictionary<string, string> Entries { get; set; } = new(StringComparer.Ordinal);

    [JsonIgnore] public string FilePath { get; private set; } = "";

    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "texts.json");

    public static TextCache Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var c = JsonSerializer.Deserialize<TextCache>(File.ReadAllText(path, Encoding.UTF8));
                if (c != null)
                {
                    c.FilePath = path;
                    c.Entries = new Dictionary<string, string>(c.Entries ?? new(), StringComparer.Ordinal);
                    return c;
                }
            }
        }
        catch { /* 缓存损坏按空缓存处理 */ }
        return new TextCache { FilePath = path };
    }

    public void Save(string? path = null)
    {
        path ??= string.IsNullOrEmpty(FilePath) ? DefaultPath : FilePath;
        FilePath = path;
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = false }),
            new UTF8Encoding(false));
    }

    public string? Get(string? key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        return Entries.TryGetValue(key, out string? v) && v.Length > 0 ? v : null;
    }

    public string GetOrEmpty(string? key) => Get(key) ?? "";

    public bool Has(string key) => Get(key) != null;

    /// <summary>返回尚未缓存的 key（去重、保序）。</summary>
    public List<string> Missing(IEnumerable<string> keys)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var k in keys)
        {
            if (string.IsNullOrEmpty(k) || !seen.Add(k)) continue;
            if (!Has(k)) list.Add(k);
        }
        return list;
    }

    public void Set(string key, string text)
    {
        if (string.IsNullOrEmpty(key)) return;
        Entries[key] = text ?? "";
    }
}
