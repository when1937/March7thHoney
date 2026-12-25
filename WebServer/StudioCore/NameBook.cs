using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Text.Json;

namespace HsrStudio.Core;

public sealed class SkillInfo
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class AvatarInfo
{
    public int Id { get; set; }
    public string En { get; set; } = "";
    public string Zh { get; set; } = "";
    public List<SkillInfo> Skills { get; set; } = new();

    public string Display => Id == 0 ? Zh : $"{Zh}（{Id}）";
    public string SearchKey => $"{Zh} {En} {Id}";
}

/// <summary>角色 / 技能的中文名库。数据由 names.json 提供（101 角色、706 技能）。</summary>
public static class NameBook
{
    private static List<AvatarInfo>? _avatars;
    private static Dictionary<int, AvatarInfo>? _byId;
    private static Dictionary<int, (AvatarInfo Avatar, SkillInfo Skill)>? _skillOwner;

    public static IReadOnlyList<AvatarInfo> All => Load();

    private static List<AvatarInfo> Load()
    {
        if (_avatars != null) return _avatars;

        var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        List<AvatarInfo>? list = null;

        // 1) 先读嵌进程序集的资源（单文件发布也能用）
        try
        {
            var asm = typeof(NameBook).Assembly;
            using var stream = asm.GetManifestResourceStream("HsrStudio.names.json");
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                list = JsonSerializer.Deserialize<List<AvatarInfo>>(reader.ReadToEnd(), opts);
            }
        }
        catch { }

        // 2) 退回读 exe 同目录的 names.json
        if (list == null || list.Count == 0)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "names.json");
            if (File.Exists(path))
                list = JsonSerializer.Deserialize<List<AvatarInfo>>(File.ReadAllText(path), opts);
        }

        list ??= new List<AvatarInfo>();
        _avatars = list;
        _byId = list.GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.First());
        _skillOwner = new Dictionary<int, (AvatarInfo, SkillInfo)>();
        foreach (var a in list)
            foreach (var s in a.Skills)
                _skillOwner[s.Id] = (a, s);
        return _avatars;
    }

    public static AvatarInfo? ById(int id)
    {
        Load();
        return _byId != null && _byId.TryGetValue(id, out var a) ? a : null;
    }

    public static AvatarInfo? ByEn(string en)
    {
        Load();
        return _avatars?.FirstOrDefault(a =>
            string.Equals(a.En, en, StringComparison.OrdinalIgnoreCase));
    }

    public static (AvatarInfo Avatar, SkillInfo Skill)? SkillOwner(int skillId)
    {
        Load();
        if (_skillOwner != null && _skillOwner.TryGetValue(skillId, out var v)) return v;
        return null;
    }

    public static string AvatarLabel(int id)
    {
        var a = ById(id);
        return a == null ? $"未知角色（{id}）" : $"{a.Zh}（{id}）";
    }

    public static string SkillLabel(int skillId)
    {
        var v = SkillOwner(skillId);
        return v == null ? $"技能 {skillId}" : $"{v.Value.Skill.Name}（{skillId}）";
    }

    public static IReadOnlyList<AvatarInfo> Filter(string keyword)
    {
        Load();
        if (string.IsNullOrWhiteSpace(keyword)) return _avatars!;
        string k = keyword.Trim();
        return _avatars!.Where(a =>
            a.Zh.Contains(k, StringComparison.OrdinalIgnoreCase) ||
            a.En.Contains(k, StringComparison.OrdinalIgnoreCase) ||
            a.Id.ToString().Contains(k)).ToList();
    }
}
