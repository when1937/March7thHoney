using HsrStudio.Core;
using March7thHoney.WebServer.Handler;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static March7thHoney.WebServer.Http.WebResults;

namespace March7thHoney.WebServer.Controllers;

// /admin/api/workbench/* — 当前战斗内角色技能的实时读写（#/workbench 页面）。
// 探测与写回都由 LuaBridge 生成脚本 → "/windy load" 在客户端执行 → 回执解析。
public static partial class AdminRoutes
{
    private static readonly SemaphoreSlim WorkbenchLuaLock = new(1, 1);
    private static readonly HashSet<string> WorkbenchWritableFields = new(StringComparer.Ordinal)
    {
        "SkillTriggerKey", "SkillType", "UseType",
    };

    private static void MapWorkbenchRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/admin/api/workbench/state", WorkbenchState);
        app.MapPost("/admin/api/workbench/apply", WorkbenchApply);
    }

    // ---------- state ----------

    private static IResult WorkbenchState(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;

        WorkbenchLuaLock.Wait();
        try
        {
            var cfg = LuaBridge.LoadConfig();
            const string script = "workbench_state.lua";
            cfg.Receipt = WorkbenchScripts.StateReceipt;
            LuaBridge.WriteScript(cfg.ServerDir, script, WorkbenchScripts.StateScript());
            var (reply, rec, retried) = LuaBridge.LoadAndWaitAsync(cfg, script, 8000).GetAwaiter().GetResult();
            var text = rec ?? "";
            if (text.Length == 0)
            {
                var reason = string.IsNullOrWhiteSpace(reply) ? "未收到回执（客户端离线或脚本未执行）" : "未收到回执：" + reply.Trim();
                return Success(new WorkbenchStateData(false, false, reason, "", "", "",
                    new Dictionary<string, List<string>>(), [], script, cfg.Receipt, retried));
            }

            var lines = LuaReceipt.Parse(text);
            var error = LuaReceipt.ErrorOf(lines);
            var head = lines.FirstOrDefault(l => l.Kind == "head");
            var inBattle = head?.Get("in_battle") == "1";

            var enums = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var l in lines.Where(l => l.Kind == "enum"))
            {
                var kind = (l.Get("kind") ?? "").Trim();
                if (kind.Length == 0) continue;
                var names = (l.Get("names") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();
                if (names.Count > 0) enums[kind] = names;
            }

            var characters = BuildWorkbenchCharacters(lines);
            var message = error ?? (LuaReceipt.HasDone(text) ? null : "回执不完整（脚本被中断）");
            return Success(new WorkbenchStateData(
                message == null, inBattle, message,
                head?.Get("phase") ?? "", head?.Get("turn_state") ?? "", head?.Get("caster") ?? "",
                enums, characters, script, cfg.Receipt, retried));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
        finally
        {
            WorkbenchLuaLock.Release();
        }
    }

    private static List<WorkbenchCharacter> BuildWorkbenchCharacters(List<ReceiptLine> lines)
    {
        var order = new List<(string ent, long avatarId, bool isAvatar, int count)>();
        var skillsByEnt = new Dictionary<string, List<WorkbenchSkill>>(StringComparer.Ordinal);
        foreach (var l in lines)
        {
            if (l.Kind != "char") continue;
            var ent = l.Get("ent") ?? "";
            if (ent.Length == 0 || skillsByEnt.ContainsKey(ent)) continue;
            long.TryParse(l.Get("avatar_id") ?? "", out var avatarId);
            order.Add((ent, avatarId, l.Get("is_avatar") == "1", l.GetInt("count")));
            skillsByEnt[ent] = [];
        }
        foreach (var l in lines)
        {
            if (l.Kind != "skill") continue;
            var ent = l.Get("ent") ?? "";
            if (!skillsByEnt.TryGetValue(ent, out var list)) continue;
            list.Add(new WorkbenchSkill(
                l.GetInt("idx"), ParseLong(l.Get("id")),
                l.Get("trig") ?? "", l.Get("cfg") ?? "",
                l.Get("type") ?? "", l.Get("use") ?? "",
                l.Get("entry") ?? "", l.Get("prep") ?? "",
                l.Get("ui") ?? "", l.Get("ctrl") ?? "",
                l.Get("attack") ?? "", l.Get("effect") ?? "",
                l.Get("usable") == "1", l.Get("visible") == "1", l.Get("insert") == "1"));
        }

        var wb = StudioLoadWorkbench(out _);
        var avatars = wb?.Avatars ?? [];
        var result = new List<WorkbenchCharacter>(order.Count);
        foreach (var (ent, avatarId, isAvatar, count) in order)
        {
            var skills = skillsByEnt[ent];
            var en = WorkbenchEntityEn(ent);
            var avatar = avatarId > 0 ? avatars.FirstOrDefault(a => a.Id == avatarId) : null;
            if (avatar == null && en.Length > 0)
                avatar = avatars.FirstOrDefault(a => string.Equals(a.En, en, StringComparison.OrdinalIgnoreCase));
            var nameEn = avatar?.En ?? en;
            var display = avatar?.Name ?? (nameEn.Length > 0 ? nameEn : ent);
            result.Add(new WorkbenchCharacter(ent, avatarId, isAvatar, display, nameEn, count, skills));
        }
        return result;
    }

    private static string WorkbenchEntityEn(string entity)
    {
        const string marker = "Avatar_";
        var i = entity.IndexOf(marker, StringComparison.Ordinal);
        if (i < 0) return "";
        var rest = entity[(i + marker.Length)..];
        var cut = rest.IndexOf('_');
        if (cut > 0) rest = rest[..cut];
        var dot = rest.IndexOf('.');
        if (dot > 0) rest = rest[..dot];
        return rest;
    }

    private static long ParseLong(string? value)
        => long.TryParse(value, out var n) ? n : 0;

    // ---------- apply ----------

    private static IResult WorkbenchApply(HttpContext ctx, WorkbenchApplyRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new WorkbenchApplyRequest();

        var entity = (request.entity ?? "").Trim();
        if (entity.Length == 0) return Error("entity 必填");
        if (entity.Length > 200) return Error("entity 过长");
        var ops = request.ops ?? [];
        var swaps = request.swaps ?? [];
        if (ops.Count == 0 && swaps.Count == 0) return Error("ops 与 swaps 不能同时为空");
        if (ops.Count > 64) return Error("ops 条目过多");
        if (swaps.Count > 16) return Error("swaps 条目过多");

        var opModels = new List<WorkbenchScripts.WorkbenchOp>(ops.Count);
        foreach (var o in ops)
        {
            var field = (o.field ?? "").Trim();
            if (!WorkbenchWritableFields.Contains(field)) return Error($"不支持的字段：{o.field}");
            if (o.index < 0) return Error("index 不能为负");
            var value = (o.value ?? "").Trim();
            if (value.Length == 0) return Error($"{field} 的值不能为空");
            if (value.Length > 128) return Error($"{field} 的值过长");
            opModels.Add(new WorkbenchScripts.WorkbenchOp
            {
                Index = o.index, Field = field, Value = value,
                ExpectTrigger = o.expect_trigger, ExpectCfg = o.expect_cfg,
            });
        }

        var swapModels = new List<WorkbenchScripts.WorkbenchSwap>(swaps.Count);
        foreach (var s in swaps)
        {
            if (s.a < 0 || s.b < 0 || s.a == s.b) return Error("swap 的 a/b 必须为不同且非负的下标");
            swapModels.Add(new WorkbenchScripts.WorkbenchSwap
            {
                A = s.a, B = s.b,
                ExpectATrigger = s.expect_a_trigger, ExpectACfg = s.expect_a_cfg,
                ExpectBTrigger = s.expect_b_trigger, ExpectBCfg = s.expect_b_cfg,
            });
        }

        WorkbenchLuaLock.Wait();
        try
        {
            var cfg = LuaBridge.LoadConfig();
            const string script = "workbench_apply.lua";
            cfg.Receipt = WorkbenchScripts.ApplyReceipt;
            LuaBridge.WriteScript(cfg.ServerDir, script, WorkbenchScripts.ApplyScript(entity, opModels, swapModels));
            var (reply, rec, retried) = LuaBridge.LoadAndWaitAsync(cfg, script, 10000).GetAwaiter().GetResult();
            var text = rec ?? "";
            if (text.Length == 0)
            {
                var reason = string.IsNullOrWhiteSpace(reply) ? "未收到回执（客户端离线或脚本未执行）" : "未收到回执：" + reply.Trim();
                return Success(new WorkbenchApplyData(false, reason, script, cfg.Receipt, retried, [], [], ""));
            }

            var lines = LuaReceipt.Parse(text);
            var error = LuaReceipt.ErrorOf(lines);
            var swapResults = lines.Where(l => l.Kind == "swap").Select(l => new WorkbenchSwapResult(
                l.GetInt("a"), l.GetInt("b"), l.Get("trig_a") ?? "", l.Get("trig_b") ?? "",
                l.Get("cfg_a") ?? "", l.Get("cfg_b") ?? "", l.Get("ok") == "1", l.Get("msg") ?? "")).ToList();
            var setResults = lines.Where(l => l.Kind == "set").Select(l => new WorkbenchSetResult(
                l.GetInt("idx"), l.Get("field") ?? "", l.Get("value") ?? "", l.Get("old") ?? "",
                l.Get("after") ?? "", l.Get("ok") == "1", l.Get("msg") ?? "")).ToList();

            string? itemError = null;
            if (error == null)
            {
                var failedSet = setResults.FirstOrDefault(s => !s.ok);
                var failedSwap = swapResults.FirstOrDefault(s => !s.ok);
                if (failedSwap != null) itemError = "互换失败：" + WorkbenchExplainFailure(failedSwap.msg);
                else if (failedSet != null) itemError = "写回失败：" + WorkbenchExplainFailure(failedSet.msg);
            }
            var ok = error == null && LuaReceipt.HasDone(text) && itemError == null;
            var message = error ?? itemError ?? (LuaReceipt.HasDone(text) ? null : "回执不完整（脚本被中断）");
            return Success(new WorkbenchApplyData(ok, message, script, cfg.Receipt, retried, swapResults, setResults,
                text.Length > 8000 ? text[..8000] : text));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
        finally
        {
            WorkbenchLuaLock.Release();
        }
    }

    private static string WorkbenchExplainFailure(string msg) => msg switch
    {
        "stale" => "战斗状态已变化，请刷新后重试",
        "out_of_range" => "技能下标越界，请刷新后重试",
        "nil_skill" => "技能对象为空，请刷新后重试",
        "character_not_found" => "当前战斗中找不到该角色",
        "not_in_battle" => "当前不在战斗中",
        "no_config" => "技能配置为空，无法修改该字段",
        "no_skill_list" => "该角色没有技能列表",
        "no_entity_manager" => "无法访问实体管理器",
        "" => "未知错误",
        _ => msg,
    };

    // ---------- request / response shapes ----------

    public class WorkbenchApplyRequest
    {
        public string? entity { get; set; }
        public List<WorkbenchOpRequest>? ops { get; set; }
        public List<WorkbenchSwapRequest>? swaps { get; set; }
    }

    public class WorkbenchOpRequest
    {
        public int index { get; set; }
        public string? field { get; set; }
        public string? value { get; set; }
        public string? expect_trigger { get; set; }
        public string? expect_cfg { get; set; }
    }

    public class WorkbenchSwapRequest
    {
        public int a { get; set; }
        public int b { get; set; }
        public string? expect_a_trigger { get; set; }
        public string? expect_a_cfg { get; set; }
        public string? expect_b_trigger { get; set; }
        public string? expect_b_cfg { get; set; }
    }

    public sealed record WorkbenchStateData(
        bool ok, bool inBattle, string? message, string phase, string turnState, string caster,
        Dictionary<string, List<string>> enums, List<WorkbenchCharacter> characters,
        string script, string receipt, bool retried);

    public sealed record WorkbenchCharacter(
        string entity, long avatarId, bool isAvatar, string displayName, string nameEn, int skillCount,
        List<WorkbenchSkill> skills);

    public sealed record WorkbenchSkill(
        int index, long configId, string triggerKey, string configName, string skillType, string useType,
        string entryAbility, string prepareAbility, string uiSkillIndex, string ctrlType, string attackType,
        string skillEffect, bool usable, bool visible, bool insert);

    public sealed record WorkbenchApplyData(
        bool ok, string? error, string script, string receipt, bool retried,
        List<WorkbenchSwapResult> swaps, List<WorkbenchSetResult> applied, string raw);

    public sealed record WorkbenchSwapResult(
        int a, int b, string trigA, string trigB, string cfgA, string cfgB, bool ok, string msg);

    public sealed record WorkbenchSetResult(
        int index, string field, string value, string oldValue, string after, bool ok, string msg);
}
