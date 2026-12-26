using March7thHoney.Data;
using March7thHoney.Util;
using March7thHoney.WebServer.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static March7thHoney.WebServer.Http.WebResults;
using March7thHoney.WebServer.Services;

namespace March7thHoney.WebServer.Controllers;

// /admin/generators/* + /admin/api/generators/* — 指令生成器（#/generators 页面）。
// 数据集（data.js / character-data.js / character-config.js / character-import.js / guide-data.js）放在 Config/Generators/ 下，
// 由页面按需加载；目录由本服 GameData 派生，供遗器、角色、入场点等表单校验和取值。
public static partial class AdminRoutes
{
    private static readonly string[] GeneratorAssets =
    [
        "data.js",
        "character-data.js",
        "character-config.js",
        "character-import.js",
        "guide-data.js",
    ];

    private static void MapGeneratorRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/admin/generators/{name}", GeneratorAsset);
        app.MapGet("/admin/api/generators/catalog", GeneratorCatalog);
    }

    private static string GeneratorDir
    {
        get
        {
            // ConfigPath 在 Config.json 里是相对路径（"Config"）；Results.File 需要绝对路径。
            var configured = ConfigManager.Config.Path.ConfigPath;
            var root = Path.IsPathRooted(configured) ? configured : Path.Combine(AppContext.BaseDirectory, configured);
            return Path.Combine(root, "Generators");
        }
    }

    // 公开静态数据集：页面首次打开时用 <script> 拉取，文件不存在直接 404。
    private static IResult GeneratorAsset(HttpContext ctx, string name)
    {
        var file = GeneratorAssets.FirstOrDefault(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
        if (file == null) return Results.NotFound();
        var path = Path.Combine(GeneratorDir, file);
        if (!File.Exists(path)) return Results.NotFound();
        ctx.Response.Headers.CacheControl = "public, max-age=3600";
        return Results.File(path, "text/javascript; charset=utf-8");
    }

    // 本服目录：角色/光锥/遗器 ID、主副词条组、入场点、遗器推荐与套装。
    private static IResult GeneratorCatalog(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        try
        {
            var avatars = GameData.AvatarConfigData.Keys.OrderBy(x => x).ToList();
            var lightcones = GameData.EquipmentConfigData.Keys.OrderBy(x => x).ToList();
            var relics = GameData.RelicConfigData.Values
                .Select(r => new GeneratorRelicInfo(
                    r.ID,
                    r.SetID,
                    (int)r.Type - 1,
                    r.MainAffixGroup,
                    r.SubAffixGroup,
                    Math.Max(2, (int)r.Rarity - 4),
                    r.MaxLevel))
                .OrderBy(r => r.Id)
                .ToList();
            var mainAffix = GameData.RelicMainAffixData
                .OrderBy(kv => kv.Key)
                .ToDictionary(kv => kv.Key.ToString(), kv => kv.Value.Keys.OrderBy(x => x).ToList());
            var subAffix = GameData.RelicSubAffixData
                .OrderBy(kv => kv.Key)
                .ToDictionary(kv => kv.Key.ToString(), kv => kv.Value.Keys.OrderBy(x => x).ToList());
            var entrances = GameData.MapEntranceData.Values
                .Select(e => new GeneratorEntranceInfo(e.ID, e.PlaneID, e.FloorID))
                .OrderBy(e => e.Entry)
                .ToList();
            var recommend = GameData.AvatarRelicRecommendData.Values
                .Select(r => new GeneratorRecommendInfo(
                    r.AvatarID,
                    r.Set4IDList.Select(x => (int)x).ToList(),
                    r.Set2IDList.Select(x => (int)x).ToList(),
                    r.PropertyList.ToDictionary(p => (int)p.RelicType, p => p.PropertyType.ToString()),
                    AvatarRelicRecommendHelper.GetSlotSubAffixes(r.AvatarID)
                        .ToDictionary(kv => kv.Key, kv => kv.Value.Select(x => new GeneratorRecommendSubInfo(x.Prop, x.Count)).ToList())))
                .OrderBy(r => r.Avatar)
                .ToList();
            var sets = GameData.RelicConfigData.Values.Select(r => r.SetID).Distinct().OrderBy(x => x).ToList();
            var commands = (MuipManager.CommandCatalogProvider?.Invoke() ?? [])
                .Select(entry => new CommandCatalogItem(
                    entry.Name,
                    entry.Description,
                    entry.Usage,
                    entry.Permission,
                    entry.Aliases.ToList(),
                    entry.Subcommands.ToList()))
                .OrderBy(entry => entry.name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            return Success(new GeneratorCatalogData(avatars, lightcones, relics, mainAffix, subAffix, entrances, recommend, sets, commands));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    public sealed record GeneratorCatalogData(
        List<int> Avatars,
        List<int> Lightcones,
        List<GeneratorRelicInfo> Relics,
        Dictionary<string, List<int>> MainAffix,
        Dictionary<string, List<int>> SubAffix,
        List<GeneratorEntranceInfo> Entrances,
        List<GeneratorRecommendInfo> Recommend,
        List<int> Sets,
        List<CommandCatalogItem> Commands);

    public sealed record GeneratorRelicInfo(
        int Id,
        int Set,
        int Slot,
        int MainAffixGroup,
        int SubAffixGroup,
        int Rarity,
        int MaxLevel);

    public sealed record GeneratorEntranceInfo(int Entry, int Plane, int Floor);

    public sealed record GeneratorRecommendInfo(
        uint Avatar,
        List<int> Set4,
        List<int> Set2,
        Dictionary<int, string> Property,
        Dictionary<int, List<GeneratorRecommendSubInfo>> SlotSubs);

    public sealed record GeneratorRecommendSubInfo(string Prop, int Count);

    private static bool IsAuthorized(HttpContext ctx, out IResult error)
    {
        if (AdminSessionManager.IsAuthorized(GetAdminToken(ctx)))
        {
            error = Success(new EmptyData());
            return true;
        }

        error = Error("Not authorized", statusCode: StatusCodes.Status401Unauthorized);
        return false;
    }

}
