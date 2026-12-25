using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HsrStudio.Core;

/// <summary>
/// 游戏数据目录解析。优先级：环境变量 HSR_GAME → studio.config.json → 默认安装路径。
/// 界面说明里承诺过 HSR_GAME，这里必须真的实现，否则文案就是骗人。
/// </summary>
public static class GamePath
{
    public const string EnvVar = "HSR_GAME";

    /// <summary>默认安装路径（老用户机器上的实际位置）。</summary>
    public const string DefaultDir =
        @"E:\Star Rail\Game\StarRail_Data\Persistent\DesignData\Windows";

    public static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "studio.config.json");

    /// <summary>目录看起来是对的：存在且有 M_DesignV.bytes。</summary>
    public static bool LooksValid(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return false;
        try
        {
            return Directory.Exists(dir) && File.Exists(Path.Combine(dir, "M_DesignV.bytes"));
        }
        catch { return false; }
    }

    /// <summary>解析出目录和来源说明（来源会显示在体检页）。</summary>
    public static (string Dir, string Source) Resolve()
    {
        // 1) 环境变量优先
        string? env = Environment.GetEnvironmentVariable(EnvVar);
        if (!string.IsNullOrWhiteSpace(env))
        {
            string norm = Normalize(env);
            if (LooksValid(norm))
                return (norm, $"来自环境变量 {EnvVar}");
            StudioLog.Warn("GamePath",
                $"{EnvVar} 指向的目录无效：{norm}（缺 M_DesignV.bytes 或目录不存在），已忽略");
        }

        // 2) 配置文件
        try
        {
            if (File.Exists(ConfigPath))
            {
                var node = JsonNode.Parse(File.ReadAllText(ConfigPath))?.AsObject();
                string? cfg = (string?)node?["game_dir"];
                if (!string.IsNullOrWhiteSpace(cfg))
                {
                    string norm = Normalize(cfg);
                    if (LooksValid(norm))
                        return (norm, "来自 studio.config.json");
                    StudioLog.Warn("GamePath", $"配置里的目录无效：{norm}，已忽略");
                }
            }
        }
        catch (Exception ex)
        {
            StudioLog.Warn("GamePath", "读取 studio.config.json 失败：" + ex.Message);
        }

        // 3) 默认路径
        return (DefaultDir, LooksValid(DefaultDir) ? "默认安装路径" : "默认安装路径（未检测到数据）");
    }

    /// <summary>把用户选的目录记到配置文件（下次启动用它）。</summary>
    public static void Save(string dir)
    {
        try
        {
            var node = new JsonObject { ["game_dir"] = Normalize(dir) };
            File.WriteAllText(ConfigPath,
                node.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }), new UTF8Encoding(false));
            StudioLog.Info("GamePath", "已保存游戏目录：" + Normalize(dir));
        }
        catch (Exception ex)
        {
            StudioLog.Error("GamePath", "保存目录失败", ex);
            throw;
        }
    }

    /// <summary>去掉引号与尾随分隔符，展开环境变量。</summary>
    public static string Normalize(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return "";
        string s = dir.Trim().Trim('"').Trim();
        try { s = Environment.ExpandEnvironmentVariables(s); } catch { }
        s = s.TrimEnd('\\', '/');
        // 合并重复分隔符：C://Users//15 → C:/Users/15
        while (s.Contains("//") || s.Contains("\\\\"))
            s = s.Replace("//", "/").Replace("\\\\", "\\");
        return s;
    }

    /// <summary>
    /// 用户可能指到 DesignData 上层，或指到某个容器目录。往下探一层找真正带 M_DesignV.bytes 的目录。
    /// </summary>
    public static string? RelaxLocate(string dir)
    {
        string norm = Normalize(dir);
        if (LooksValid(norm)) return norm;
        try
        {
            if (!Directory.Exists(norm)) return null;
            // 常见误选：指到了 DesignData 或游戏根目录
            foreach (var sub in new[] { "Windows", @"client\Windows", @"DesignData\Windows" })
            {
                string p = Path.Combine(norm, sub);
                if (LooksValid(p)) return p;
            }
            // 直接搜一层
            foreach (var sub in Directory.GetDirectories(norm))
            {
                if (LooksValid(sub)) return sub;
            }
        }
        catch { }
        return null;
    }
}
