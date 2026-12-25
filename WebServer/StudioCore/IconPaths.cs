using System.IO;

namespace HsrStudio.Core;

/// <summary>
/// 图标文件路径解析（不依赖 WPF）。图标由 tools\icons\extract_icons.py 从本地游戏 Asb 包提取到
/// exe 旁 icons\ 目录：avatar\{id}.png / element\{ElementKey}.png / path\{PathKey}.png / lightcone\{id}.png。
/// 文件不存在返回 null，UI 用字徽兜底。
/// </summary>
public static class IconPaths
{
    public static string Root => Path.Combine(AppContext.BaseDirectory, "icons");

    public static string? Avatar(long id) => Exists(Path.Combine(Root, "avatar", $"{id}.png"));
    public static string? Element(string? key) => Exists(Path.Combine(Root, "element", $"{key}.png"));
    public static string? PathIcon(string? key) => Exists(Path.Combine(Root, "path", $"{key}.png"));
    public static string? LightCone(long id) => Exists(Path.Combine(Root, "lightcone", $"{id}.png"));

    private static string? Exists(string path)
        => File.Exists(path) ? path : null;
}
