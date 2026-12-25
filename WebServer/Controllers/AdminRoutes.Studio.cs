using System.Diagnostics;
using HsrStudio.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using static March7thHoney.WebServer.Http.WebResults;

namespace March7thHoney.WebServer.Controllers;

// /admin/api/studio/* — HSR Studio 核心（Lua 下发桥、技能表目录、DesignData 替换、环境体检）的 HTTP 封装。
// 逻辑全部在 HsrStudio.Core（E:\GEAM DOME\_work\scratch\hsr_studio_wpf\Core，编译时链接进本程序集）。
public static partial class AdminRoutes
{
    private static void MapStudioRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/admin/api/studio/status", StudioStatus);
        app.MapGet("/admin/api/studio/workbench", StudioWorkbench);
        app.MapGet("/admin/api/studio/avatar/{id:long}", StudioAvatar);
        app.MapPost("/admin/api/studio/lua/apply", StudioLuaApply);
        app.MapPost("/admin/api/studio/skill/patch", StudioSkillPatch);
        app.MapPost("/admin/api/studio/skill/restore", StudioSkillRestore);
        app.MapPost("/admin/api/studio/skill/probe", StudioSkillProbe);
        app.MapPost("/admin/api/studio/meta/scan", StudioMetaScan);
        app.MapPost("/admin/api/studio/exrank/scan", StudioExrankScan);
        app.MapPost("/admin/api/studio/exrank/apply", StudioExrankApply);
        app.MapPost("/admin/api/studio/swap/plan", StudioSwapPlan);
        app.MapPost("/admin/api/studio/swap/apply", StudioSwapApply);
        app.MapGet("/admin/api/studio/env", StudioEnv);
        app.MapGet("/admin/api/studio/icon", StudioIcon);
        app.MapPost("/admin/api/studio/env/dir", StudioEnvDir);
        app.MapGet("/admin/api/studio/scripts", StudioScripts);
        app.MapGet("/admin/api/studio/script", StudioScriptRead);
        app.MapPut("/admin/api/studio/script", StudioScriptSave);
        app.MapDelete("/admin/api/studio/script", StudioScriptDelete);
        app.MapPost("/admin/api/studio/script/run", StudioScriptRun);
        app.MapGet("/admin/api/studio/receipts", StudioReceipts);
        app.MapGet("/admin/api/studio/receipt", StudioReceiptRead);
        app.MapDelete("/admin/api/studio/receipt", StudioReceiptDelete);
        app.MapGet("/admin/api/studio/backups", StudioBackups);
        app.MapPost("/admin/api/studio/backups/restore", StudioBackupRestore);
        app.MapGet("/admin/api/studio/inventory", StudioInventory);
        app.MapPost("/admin/api/studio/catalog/refresh", StudioCatalogRefresh);
        app.MapPost("/admin/api/studio/ai/chat", StudioAiChat);
        app.MapPost("/admin/api/studio/ai/apply", StudioAiApply);
    }

    // ---------- 技能表抓取（探针 + catalog） ----------

    private static IResult StudioCatalogRefresh(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        try
        {
            var cfg = LuaBridge.LoadConfig();
            var probeName = "studio_probe_run.lua";
            LuaBridge.WriteScript(cfg.ServerDir, probeName, LuaScripts.Probe());
            cfg.Receipt = LuaSchema.ProbeReceipt;
            var (reply1, rec1, _) = LuaBridge.LoadAndWaitAsync(cfg, probeName, 60000).GetAwaiter().GetResult();
            if (rec1 == null) return Error("探针无回执：" + reply1.Trim());
            var probe = LuaSchema.ParseProbe(rec1);
            LuaSchema.SaveProbe(probe);

            var catalogName = "studio_catalog_run.lua";
            LuaBridge.WriteScript(cfg.ServerDir, catalogName, LuaScripts.Catalog(probe));
            cfg.Receipt = LuaSchema.CatalogReceipt;
            var (reply2, rec2, _) = LuaBridge.LoadAndWaitAsync(cfg, catalogName, 90000).GetAwaiter().GetResult();
            if (rec2 == null) return Error("抓取无回执：" + reply2.Trim());
            var catalog = LuaCatalog.Parse(rec2);
            catalog.Save();
            return Success(new StudioCatalogData(
                probe.Tables.Count, probe.Tables.Count(t => t.Exists && t.Count > 0),
                catalog.Tables.Count, catalog.TotalRows, catalog.Time));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- AI 助手 ----------

    private static async Task<IResult> StudioAiChat(HttpContext ctx, StudioAiChatRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioAiChatRequest();
        if (string.IsNullOrWhiteSpace(request.message)) return Error("message 不能为空");
        try
        {
            var cfg = AiConfig.Load();
            if (!cfg.IsReady) return Error("ai.config.json 未配置 BaseUrl / ApiKey / Model");
            var catalog = LuaCatalog.Load();
            var probe = LuaSchema.LoadProbe();
            var messages = new List<AiMessage>
            {
                new("system", AiPlanner.BuildSystemPrompt(catalog, probe)),
            };
            foreach (var h in request.history ?? [])
            {
                if (string.IsNullOrWhiteSpace(h.role) || h.content == null) continue;
                messages.Add(new AiMessage(h.role!, h.content));
            }
            messages.Add(new AiMessage("user", request.message.Trim()));

            var content = await AiClient.ChatAsync(cfg, messages, ctx.RequestAborted);
            var plan = AiPlanner.Parse(content);
            var problems = new List<string>();
            var ops = AiPlanner.Validate(plan.Ops, catalog, probe, problems);
            var script = ops.Count > 0 ? AiPlanner.BuildScript(ops) : null;
            var data = new StudioAiChatData(
                plan.Reply, content, script, problems,
                ops.Select(o => new StudioLuaOp
                {
                    table = o.Table, id = o.Id, level = o.Level, field = o.Field, index = o.Index,
                    key_field = o.KeyField, key_value = o.KeyValue, value = o.Value, label = o.Label,
                }).ToList());
            return Success(data);
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioAiApply(HttpContext ctx, StudioAiApplyRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioAiApplyRequest();
        if (request.ops == null || request.ops.Count == 0) return Error("ops 不能为空");
        try
        {
            var ops = request.ops.Select(o => new LuaOp
            {
                Table = o.table ?? "", Id = o.id, Level = o.level, Field = o.field ?? "", Index = o.index,
                KeyField = string.IsNullOrWhiteSpace(o.key_field) ? null : o.key_field, KeyValue = o.key_value,
                Value = o.value ?? "", Label = o.label ?? "",
            }).ToList();
            var receipt = StudioReceiptName(request.receipt);
            var cfg = LuaBridge.LoadConfig();
            var name = StudioScriptName(request.script_name, "studio_ai_apply");
            LuaBridge.WriteScript(cfg.ServerDir, name, LuaScripts.Apply(ops, receipt));
            var (reply, rec, retried) = LuaBridge.LoadAndWaitAsync(cfg, name, 15000).GetAwaiter().GetResult();
            return Success(BuildRunData(name, receipt, reply, rec, retried));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- 状态 ----------

    private static IResult StudioStatus(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;

        var (gameDir, source) = GamePath.Resolve();
        var cfg = LuaBridge.LoadConfig();
        var serverDir = string.IsNullOrWhiteSpace(cfg.ServerDir) ? LuaBridge.ResolveServerDir() : cfg.ServerDir;
        var luaDir = LuaBridge.LuaDir(serverDir);
        var receiptDir = LuaBridge.ReceiptDir;
        var probe = LuaSchema.LoadProbe();
        var catalog = LuaCatalog.Load();
        var inventory = LuaPatch.DefaultInventoryPath;

        var data = new StudioStatusData(
            gameDir, source, GamePath.LooksValid(gameDir),
            serverDir, luaDir, Directory.Exists(luaDir),
            receiptDir, Directory.Exists(receiptDir),
            cfg.MuipUrl, cfg.Uid, cfg.Receipt,
            probe?.Time ?? "", probe?.Tables.Count ?? 0, probe?.Tables.Count(t => t.Exists && t.Count > 0) ?? 0,
            catalog?.Time ?? "", catalog?.Tables.Count ?? 0, catalog?.TotalRows ?? 0,
            inventory, File.Exists(inventory),
            Process.GetProcessesByName("March7thHoney").Length > 0,
            Process.GetProcessesByName("StarRail").Length > 0);
        return Success(data);
    }

    // ---------- 工作台 ----------

    private static WorkbenchData? StudioLoadWorkbench(out IResult? error)
    {
        error = null;
        var catalog = LuaCatalog.Load();
        if (catalog == null || catalog.TotalRows == 0)
        {
            error = Error("尚未抓取 lua_catalog.json，请先在环境体检页执行「抓取技能表」", retcode: -404, statusCode: 404);
            return null;
        }
        return new WorkbenchData(catalog);
    }

    private static IResult StudioWorkbench(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var wb = StudioLoadWorkbench(out var err);
        if (wb == null) return err!;

        var meta = AvatarMetaStore.Load();
        var texts = TextCache.Load();
        var list = wb.Avatars.Select(a =>
        {
            var m = meta.Get(a.Id);
            var ek = m?.ElementKey ?? "";
            var pk = string.IsNullOrEmpty(a.PathKey) ? (m?.PathKey ?? "") : a.PathKey;
            var pz = string.IsNullOrEmpty(a.PathZh) ? AvatarMetaStore.PathZh(pk) : a.PathZh;
            return new StudioWorkbenchAvatar(
                a.Id, a.Name, a.En, a.Rarity, pk, pz, a.MaxPromotion, a.MaxRank,
                a.Skills.Count, a.Traces.Count, a.Ranks.Count, a.LightCones.Count,
                string.Join(",", a.Row.GetList("SkillList")),
                ek, AvatarMetaStore.ElementZh(ek), m?.SidePath ?? "");
        }).ToList();
        return Success(new StudioWorkbenchData(wb.Catalog.Time, wb.Catalog.TotalRows, list.Count, wb.EquipList.Count, list,
            meta.Time, meta.Entries.Count, texts.Entries.Count));
    }

    // SkillAddLevelList 在旧目录里有一批行被写成了字典类型名（System.Collections...），这里清掉。
    private static string CleanRankSkillAdd(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        return value.Contains("System.Collections", StringComparison.Ordinal) ? "" : value;
    }

    private static readonly Dictionary<string, string> StudioFieldNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HPBase"] = "生命基础", ["HPAdd"] = "生命成长",
        ["AttackBase"] = "攻击基础", ["AttackAdd"] = "攻击成长",
        ["DefenceBase"] = "防御基础", ["DefenceAdd"] = "防御成长",
        ["BaseHP"] = "生命基础", ["BaseHPAdd"] = "生命成长",
        ["BaseAttack"] = "攻击基础", ["BaseAttackAdd"] = "攻击成长",
        ["BaseDefence"] = "防御基础", ["BaseDefenceAdd"] = "防御成长",
        ["SpeedBase"] = "速度", ["CriticalChance"] = "暴击率", ["CriticalDamage"] = "暴击伤害", ["BaseAggro"] = "嘲讽值",
        ["SPBase"] = "能量恢复", ["SPNeed"] = "消耗能量", ["BPNeed"] = "消耗战技点", ["BPAdd"] = "战技点恢复",
        ["StanceDamageDisplay"] = "削韧值", ["ShowStanceList"] = "削韧值列表",
    };

    private static readonly string[] StudioSkillFields = ["BPNeed", "SPNeed", "SPBase", "BPAdd", "StanceDamageDisplay"];
    private static readonly string[] StudioSkillListFields = ["ShowStanceList"];

    private static string StudioFieldZh(string field)
        => StudioFieldNames.TryGetValue(field, out var zh) ? zh : field;

    private static Dictionary<string, string> StudioSkillFieldLabels()
        => StudioSkillFields.Concat(StudioSkillListFields).ToDictionary(f => f, f => StudioFieldZh(f), StringComparer.Ordinal);

    private static List<StudioPromoField> StudioPromoFields(WorkbenchData wb, string table, long id, CatalogRow? row, string[] fields)
    {
        var list = new List<StudioPromoField>();
        if (row == null) return list;
        int promo = (int)(row.GetLong("Promotion") ?? 0);
        foreach (var f in fields)
        {
            string value = row.Get(f) ?? "";
            string original = wb.Original(table, id, promo, f, null) ?? value;
            list.Add(new StudioPromoField(f, StudioFieldZh(f), value, original));
        }
        return list;
    }

    private static List<StudioSkillAddInfo> StudioSkillAdds(AvatarModel avatar, string? raw)
    {
        var list = new List<StudioSkillAddInfo>();
        if (string.IsNullOrWhiteSpace(raw) || raw!.Contains("System.Collections", StringComparison.Ordinal) || !raw.Contains(':')) return list;
        foreach (var part in raw.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split(':');
            if (kv.Length != 2) continue;
            if (!long.TryParse(kv[0].Trim(), out var sid) || !int.TryParse(kv[1].Trim(), out var add)) continue;
            list.Add(new StudioSkillAddInfo(sid, avatar.Skill(sid)?.Name ?? $"技能{sid}", add));
        }
        return list;
    }

    private static string StudioTraceFallbackName(AvatarModel a, TraceNodeModel t)
    {
        if (t.PointType == 2 && t.LevelUpSkillId > 0) return a.Skill(t.LevelUpSkillId)?.Name ?? $"技能{t.LevelUpSkillId}";
        if (t.PointType == 3) return $"额外能力 {t.PointId}";
        if (t.PointType == 1) return string.IsNullOrEmpty(t.TriggerKey) ? $"属性 {t.PointId}" : $"属性 {t.TriggerKey}";
        return $"节点 {t.PointId}";
    }

    private static IResult StudioAvatar(HttpContext ctx, long id)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var wb = StudioLoadWorkbench(out var err);
        if (wb == null) return err!;
        if (!wb.ById.TryGetValue(id, out var a)) return Error($"没有 ID={id} 的角色", retcode: -404, statusCode: 404);

        var meta = AvatarMetaStore.Load().Get(id);
        var texts = TextCache.Load();
        var ek = meta?.ElementKey ?? "";
        var pk = string.IsNullOrEmpty(a.PathKey) ? (meta?.PathKey ?? "") : a.PathKey;
        var pz = string.IsNullOrEmpty(a.PathZh) ? AvatarMetaStore.PathZh(pk) : a.PathZh;

        var skills = a.Skills.Select(s => new StudioSkillInfo(
            s.Id, s.Name, s.MaxLevel,
            s.Levels.Select(l => new StudioSkillLevel(
                l.Level, l.MaxLevel, l.AttackType, l.TriggerKey, l.SPBase, l.SPNeed, l.BPNeed, l.BPAdd,
                l.StanceDamage, l.StanceDamageType, l.StanceList,
                Enumerable.Range(0, l.StanceList.Count)
                    .Select(i => wb.Original("AvatarSkillExcelTable", s.Id, l.Level, "ShowStanceList", i) ?? l.StanceList[i])
                    .ToList(),
                l.ParamRaw, l.Desc(), l.Template ?? "",
                Enumerable.Range(0, l.ParamRaw.Count)
                    .Select(i => wb.Original("AvatarSkillExcelTable", s.Id, l.Level, "ParamList", i) ?? l.ParamRaw[i])
                    .ToList(),
                StudioSkillFields.ToDictionary(f => f,
                    f => wb.Original("AvatarSkillExcelTable", s.Id, l.Level, f, null) ?? l.Row.Get(f) ?? "",
                    StringComparer.Ordinal))).ToList())).ToList();

        var traces = a.Traces.Select(t =>
        {
            string name = texts.GetOrEmpty(t.NameKey);
            if (string.IsNullOrWhiteSpace(name)) name = StudioTraceFallbackName(a, t);
            string desc = texts.GetOrEmpty(t.DescKey);
            string skillName = t.LevelUpSkillId > 0 ? (a.Skill(t.LevelUpSkillId)?.Name ?? $"技能{t.LevelUpSkillId}") : "";
            var levels = t.LevelRows.Select(r =>
            {
                int lv = (int)(r.GetLong("Level") ?? 0);
                var raw = t.ParamRaw(r);
                var orig = Enumerable.Range(0, raw.Count)
                    .Select(i => wb.Original("AvatarSkillTreeExcelTable", t.PointId, lv, "ParamList", i) ?? raw[i]).ToList();
                return new StudioTraceLevel(lv, (int)(r.GetLong("MaxLevel") ?? 0), r.Get("PointTriggerKey") ?? "",
                    string.Join("|", raw), desc, raw, orig);
            }).ToList();
            return new StudioTraceInfo(t.PointId, t.PointType, t.AnchorType, t.TriggerKey, t.LevelUpSkillId, t.MaxLevel,
                levels, name, desc, skillName);
        }).ToList();

        var ranks = a.Ranks.Select(r =>
        {
            string name = texts.GetOrEmpty(r.NameKey);
            if (string.IsNullOrWhiteSpace(name)) name = $"星魂 {r.RankId}";
            string desc = texts.GetOrEmpty(r.DescKey);
            var raw = r.ParamRaw;
            var orig = Enumerable.Range(0, raw.Count)
                .Select(i => wb.Original("AvatarRankConfigExcelTable", r.RankId, null, "Param", i) ?? raw[i]).ToList();
            return new StudioRankInfo(r.RankId, r.Rank, r.NameKey, r.DescKey, string.Join("|", raw),
                CleanRankSkillAdd(r.SkillAddLevelList), name, desc, raw, orig, StudioSkillAdds(a, r.SkillAddLevelList));
        }).ToList();

        var cones = a.LightCones.Select(e => new StudioEquipInfo(
            e.Id, e.Name, e.Rarity, e.PathKey, e.PathZh, e.SkillId, e.SkillName, e.MaxLevel,
            e.MaxRank, e.MaxPromotion,
            e.SkillLevels.Select(l =>
            {
                var raw = l.ParamRaw;
                var orig = Enumerable.Range(0, raw.Count)
                    .Select(i => wb.Original("EquipmentSkillExcelTable", e.SkillId, l.Level, "ParamList", i) ?? raw[i]).ToList();
                return new StudioEquipSkillLevel(l.Level, l.MaxLevel, l.Template ?? "", l.Desc(), raw, orig);
            }).ToList(),
            e.Promotions.Select(r => new StudioPromoInfo(
                (int)(r.GetLong("Promotion") ?? 0),
                (int)(r.GetLong("MaxLevel") ?? 0),
                StudioPromoFields(wb, "EquipmentPromotionExcelTable", e.Id, r, WorkbenchData.EquipPromoFields))).ToList())).ToList();

        var promotions = a.Promotions.Select(r => new StudioPromoInfo(
            (int)(r.GetLong("Promotion") ?? 0),
            (int)(r.GetLong("MaxLevel") ?? 0),
            StudioPromoFields(wb, "AvatarPromotionExcelTable", a.Id, r, WorkbenchData.PromoFields))).ToList();

        return Success(new StudioAvatarDetail(
            a.Id, a.Name, a.En, a.Rarity, pk, pz, a.MaxPromotion, a.MaxRank,
            skills, traces, ranks, cones,
            ek, AvatarMetaStore.ElementZh(ek), a.HiddenSkillIds, a.LightCones.Count,
            meta?.Eidolon ?? -1, promotions, StudioSkillFieldLabels()));
    }

    // ---------- 元数据 / 文本扫描（LuaMetaScripts） ----------

    private static IResult StudioMetaScan(HttpContext ctx, StudioMetaScanRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioMetaScanRequest();
        var kind = (request.kind ?? "").Trim().ToLowerInvariant();
        if (kind != "text" && kind != "avatar") return Error("kind 只能是 text 或 avatar");
        try
        {
            var wb = StudioLoadWorkbench(out var err);
            if (wb == null) return err!;
            var cfg = LuaBridge.LoadConfig();
            var receipt = StudioReceiptName(request.receipt);
            if (kind == "avatar")
            {
                var ids = wb.Avatars.Select(a => a.Id).ToList();
                var name = StudioScriptName(request.script_name, "studio_avatar_meta");
                LuaBridge.WriteScript(cfg.ServerDir, name, LuaMetaScripts.AvatarScan(receipt, ids));
                var (reply, rec, _) = LuaBridge.LoadAndWaitAsync(cfg, name, 15000).GetAwaiter().GetResult();
                var run = BuildRunData(name, receipt, reply, rec, false);
                if (!run.ok) return Success(new StudioMetaScanData(0, ids.Count, run.error ?? "扫描失败"));
                var list = LuaMetaScripts.ParseAvatarScan(LuaReceipt.Parse(rec ?? ""));
                var meta = AvatarMetaStore.Load();
                foreach (var m in list) meta.Entries[m.Id] = m;
                meta.Save();
                return Success(new StudioMetaScanData(list.Count, ids.Count, $"元数据扫描完成：{list.Count} 个角色"));
            }
            else
            {
                var keys = new List<string>();
                foreach (var av in wb.Avatars)
                {
                    foreach (var r in av.Ranks) { keys.Add(r.NameKey); keys.Add(r.DescKey); }
                    foreach (var tr in av.Traces) { keys.Add(tr.NameKey); keys.Add(tr.DescKey); }
                }
                var texts = TextCache.Load();
                var missing = texts.Missing(keys);
                if (missing.Count == 0) return Success(new StudioMetaScanData(0, 0, "文本已齐全（无需重扫）"));
                var name = StudioScriptName(request.script_name, "studio_text_scan");
                LuaBridge.WriteScript(cfg.ServerDir, name, LuaMetaScripts.TextScan(receipt, missing));
                var (reply, rec, _) = LuaBridge.LoadAndWaitAsync(cfg, name, 60000).GetAwaiter().GetResult();
                var run = BuildRunData(name, receipt, reply, rec, false);
                if (!run.ok) return Success(new StudioMetaScanData(0, missing.Count, run.error ?? "扫描失败"));
                var map = LuaMetaScripts.ParseTextScan(LuaReceipt.Parse(rec ?? ""));
                foreach (var kv in map) texts.Set(kv.Key, kv.Value);
                texts.Save();
                var got = map.Values.Count(v => !string.IsNullOrWhiteSpace(v));
                return Success(new StudioMetaScanData(got, missing.Count, $"文本扫描完成：{got}/{missing.Count} 条有内容"));
            }
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- 奇缘星魂（LuaExrankScripts） ----------

    private static IResult StudioExrankScan(HttpContext ctx, StudioExrankScanRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioExrankScanRequest();
        try
        {
            var cfg = LuaBridge.LoadConfig();
            var receipt = StudioReceiptName(request.receipt);
            var name = StudioScriptName(request.script_name, "studio_exrank_scan");
            LuaBridge.WriteScript(cfg.ServerDir, name, LuaExrankScripts.Scan(receipt));
            var (reply, rec, _) = LuaBridge.LoadAndWaitAsync(cfg, name, 12000).GetAwaiter().GetResult();
            var run = BuildRunData(name, receipt, reply, rec, false);
            if (!run.ok) return Error(run.error ?? "扫描失败");
            var rows = new List<StudioExrankRow>();
            foreach (var line in run.lines)
            {
                if (line.kind != "row") continue;
                long.TryParse(line.fields.GetValueOrDefault("aid"), out var aid);
                var raw = DescTemplate.SplitList(line.fields.GetValueOrDefault("params") ?? "");
                rows.Add(new StudioExrankRow(
                    aid,
                    line.fields.GetValueOrDefault("key") ?? "",
                    line.fields.GetValueOrDefault("dkey") ?? "",
                    line.fields.GetValueOrDefault("name") ?? "",
                    line.fields.GetValueOrDefault("desc") ?? "",
                    line.fields.GetValueOrDefault("icon") ?? "",
                    line.fields.GetValueOrDefault("item") ?? "",
                    line.fields.GetValueOrDefault("extra") ?? "",
                    (line.fields.GetValueOrDefault("has") ?? "") == "true",
                    (line.fields.GetValueOrDefault("act") ?? "") == "true",
                    (line.fields.GetValueOrDefault("can") ?? "") == "true",
                    raw, new List<string>(raw)));
            }
            return Success(new StudioExrankData(
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), rows.Count,
                rows.Select(r => r.avatar_id).Distinct().Count(), rows));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioExrankApply(HttpContext ctx, StudioExrankApplyRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioExrankApplyRequest();
        if (request.avatar_id <= 0) return Error("avatar_id 必填");
        if (request.param_index < 0) return Error("param_index 不能为负");
        if (string.IsNullOrWhiteSpace(request.value)) return Error("value 必填");
        try
        {
            var cfg = LuaBridge.LoadConfig();
            var receipt = StudioReceiptName(request.receipt);
            var name = StudioScriptName(request.script_name, "studio_exrank_apply");
            var op = new LuaExrankScripts.ExRankOp(
                request.avatar_id, request.name_key ?? "", request.param_index,
                request.value.Trim(), request.label ?? "");
            LuaBridge.WriteScript(cfg.ServerDir, name, LuaExrankScripts.Apply(new[] { op }, receipt));
            var (reply, rec, retried) = LuaBridge.LoadAndWaitAsync(cfg, name, 8000).GetAwaiter().GetResult();
            return Success(BuildRunData(name, receipt, reply, rec, retried));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- Lua 通用写入 ----------

    private static IResult StudioLuaApply(HttpContext ctx, StudioLuaApplyRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioLuaApplyRequest();
        if (request.ops == null || request.ops.Count == 0) return Error("ops 不能为空");

        try
        {
            var ops = new List<LuaOp>();
            foreach (var o in request.ops)
            {
                if (string.IsNullOrWhiteSpace(o.table) || string.IsNullOrWhiteSpace(o.field))
                    return Error("每个 op 需要 table 与 field");
                if (!LuaScripts.TryNormalizeValue(o.value ?? "", out var value, out var verr))
                    return Error($"值不合法（{o.field}）：{verr}");
                ops.Add(new LuaOp
                {
                    Table = o.table.Trim(), Id = o.id, Level = o.level, Field = o.field.Trim(), Index = o.index,
                    KeyField = string.IsNullOrWhiteSpace(o.key_field) ? null : o.key_field.Trim(), KeyValue = o.key_value,
                    Value = value, Label = o.label ?? "",
                });
            }

            var receipt = StudioReceiptName(request.receipt);
            var cfg = LuaBridge.LoadConfig();
            var script = LuaScripts.Apply(ops, receipt);
            var name = StudioScriptName(request.script_name, "studio_apply");
            LuaBridge.WriteScript(cfg.ServerDir, name, script);
            var (reply, rec, retried) = LuaBridge.LoadAndWaitAsync(cfg, name, 15000).GetAwaiter().GetResult();
            return Success(BuildRunData(name, receipt, reply, rec, retried));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- 技能参数（LuaPatch） ----------

    private static IResult StudioSkillPatch(HttpContext ctx, StudioSkillPatchRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioSkillPatchRequest();
        if (request.skill_id <= 0) return Error("skill_id 必填");
        if (request.param_index < 0) return Error("param_index 不能为负");
        if (string.IsNullOrWhiteSpace(request.value)) return Error("value 必填");

        try
        {
            var receipt = StudioReceiptName(request.receipt);
            var cfg = LuaBridge.LoadConfig();
            var name = StudioScriptName(request.script_name, "studio_patch");
            var script = LuaPatch.BuildPatchScript(name, receipt, request.skill_id, request.param_index, request.value.Trim(), request.level);
            LuaBridge.WriteScript(cfg.ServerDir, name, script);
            var (reply, rec, retried) = LuaBridge.LoadAndWaitAsync(cfg, name, 15000).GetAwaiter().GetResult();
            return Success(BuildRunData(name, receipt, reply, rec, retried));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioSkillRestore(HttpContext ctx, StudioSkillRestoreRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioSkillRestoreRequest();
        if (request.skill_id <= 0) return Error("skill_id 必填");
        if (request.entries == null || request.entries.Count == 0) return Error("entries 不能为空");

        var field = string.IsNullOrWhiteSpace(request.field) ? "ParamList" : request.field.Trim();
        var isParam = string.Equals(field, "ParamList", StringComparison.OrdinalIgnoreCase);
        if (!isParam && !StudioSkillFields.Contains(field, StringComparer.OrdinalIgnoreCase))
            return Error($"不支持的字段：{field}");

        try
        {
            var entries = request.entries
                .OrderBy(e => e.level)
                .Select(e => (level: e.level, value: e.value ?? "")).ToList();
            if (entries.Any(e => string.IsNullOrWhiteSpace(e.value))) return Error("entries 里有空值");
            var receipt = StudioReceiptName(request.receipt);
            var cfg = LuaBridge.LoadConfig();
            string name;
            string script;
            if (isParam)
            {
                if (request.param_index < 0) return Error("param_index 不能为负");
                name = StudioScriptName(request.script_name, "studio_restore");
                script = LuaPatch.BuildRestoreScript(name, receipt, request.skill_id, request.param_index, entries);
            }
            else
            {
                var ops = new List<LuaOp>();
                foreach (var e in entries)
                {
                    if (!LuaScripts.TryNormalizeValue(e.value, out var value, out var verr))
                        return Error($"值不合法（{field}）：{verr}");
                    ops.Add(new LuaOp
                    {
                        Table = "AvatarSkillExcelTable", Id = request.skill_id, Level = e.level, Field = field,
                        Value = value, Label = $"技能 {request.skill_id} Lv{e.level} {StudioFieldZh(field)} 还原",
                    });
                }
                name = StudioScriptName(request.script_name, "studio_restore");
                script = LuaScripts.Apply(ops, receipt);
            }
            LuaBridge.WriteScript(cfg.ServerDir, name, script);
            var (reply, rec, retried) = LuaBridge.LoadAndWaitAsync(cfg, name, 15000).GetAwaiter().GetResult();
            return Success(BuildRunData(name, receipt, reply, rec, retried));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioSkillProbe(HttpContext ctx, StudioSkillProbeRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioSkillProbeRequest();
        if (request.skill_id <= 0) return Error("skill_id 必填");
        var levels = (request.levels ?? []).Where(l => l > 0).Distinct().OrderBy(l => l).ToList();
        if (levels.Count == 0) levels = [1];

        try
        {
            var receipt = StudioReceiptName(request.receipt);
            var cfg = LuaBridge.LoadConfig();
            var name = StudioScriptName(request.script_name, "studio_probe");
            var script = LuaPatch.BuildProbeScript(name, receipt, request.skill_id, levels);
            LuaBridge.WriteScript(cfg.ServerDir, name, script);
            var (reply, rec, retried) = LuaBridge.LoadAndWaitAsync(cfg, name, 15000).GetAwaiter().GetResult();
            return Success(BuildRunData(name, receipt, reply, rec, retried));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- 技能替换（DesignData 容器编辑） ----------

    private static IResult StudioSwapPlan(HttpContext ctx, StudioSwapPlanRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioSwapPlanRequest();
        if (request.avatar_id <= 0 || request.old_skill_id <= 0 || request.new_skill_id <= 0)
            return Error("avatar_id / old_skill_id / new_skill_id 必填");
        if (request.old_skill_id == request.new_skill_id) return Error("两个技能不能相同");

        try
        {
            var (dir, _) = GamePath.Resolve();
            var dd = new DesignData(dir);
            var plan = SkillSwap.Plan(dd, request.avatar_id, request.old_skill_id, request.new_skill_id);
            if (!plan.Ok) return Error(plan.Message);
            var data = new StudioSwapPlanData(
                plan.Ok, plan.Message, plan.ContainerMd5, plan.AvatarId, plan.OldSkillId, plan.NewSkillId,
                plan.OldTrigger, plan.NewTrigger, plan.SameSlot, plan.AvatarHits, plan.TreeHits, plan.TreeSummary,
                plan.Edits.Select(e => new StudioSwapEditInfo(e.Table, e.TableKey, e.RecordOffset, e.AtInRecord, e.Desc)).ToList());
            return Success(data);
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioSwapApply(HttpContext ctx, StudioSwapPlanRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioSwapPlanRequest();
        if (request.avatar_id <= 0 || request.old_skill_id <= 0 || request.new_skill_id <= 0)
            return Error("avatar_id / old_skill_id / new_skill_id 必填");
        if (request.old_skill_id == request.new_skill_id) return Error("两个技能不能相同");

        try
        {
            var (dir, _) = GamePath.Resolve();
            var dd = new DesignData(dir);
            var plan = SkillSwap.Plan(dd, request.avatar_id, request.old_skill_id, request.new_skill_id);
            if (!plan.Ok) return Error(plan.Message);
            var res = SkillSwap.Apply(dd, plan);
            var verify = SkillSwap.Verify(dd, plan, res.NewContainerMd5);
            return Success(new StudioSwapApplyData(
                true, plan.Message, plan.OldTrigger, plan.NewTrigger, res.Backup, res.NewContainerMd5, res.NewIndexMd5, verify,
                plan.Edits.Select(e => new StudioSwapEditInfo(e.Table, e.TableKey, e.RecordOffset, e.AtInRecord, e.Desc)).ToList()));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- 图标（icons 目录） ----------

    private static IResult StudioIcon(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var kind = (ctx.Request.Query["kind"].ToString() ?? "").Trim().ToLowerInvariant();
        var id = (ctx.Request.Query["id"].ToString() ?? "").Trim();
        if (id.Length == 0 || id.Length > 32 || !id.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-'))
            return Results.NotFound();
        string? path = null;
        switch (kind)
        {
            case "avatar":
                if (long.TryParse(id, out var aid)) path = IconPaths.Avatar(aid);
                break;
            case "element":
                path = IconPaths.Element(id);
                break;
            case "path":
                path = IconPaths.PathIcon(id);
                break;
            case "lightcone":
                if (long.TryParse(id, out var lid)) path = IconPaths.LightCone(lid);
                break;
        }
        if (path == null) return Results.NotFound();
        return Results.File(path, "image/png");
    }

    // ---------- 环境体检 ----------

    private static IResult StudioEnv(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        try
        {
            var (dir, source) = GamePath.Resolve();
            var dd = new DesignData(dir);
            string pointerIndex = "";
            long pointerLen = 0;
            var containers = new List<string>();
            string manifestStatus = "未检查";
            string manifestHash = "";
            var valid = GamePath.LooksValid(dir);
            if (valid)
            {
                (pointerIndex, pointerLen) = dd.ReadPointer();
                containers = dd.Containers().Select(c => c.Md5).ToList();
                manifestStatus = "可用";
            }
            return Success(new StudioEnvData(
                dir, source, valid, pointerIndex, pointerLen, dd.DataVersion.ToString(), containers,
                manifestStatus, manifestHash, valid, GamePath.ConfigPath));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioEnvDir(HttpContext ctx, StudioDirRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioDirRequest();
        var dir = GamePath.Normalize(request.dir ?? "");
        if (dir.Length == 0) return Error("dir 不能为空");
        if (!GamePath.LooksValid(dir))
        {
            var relaxed = GamePath.RelaxLocate(dir);
            if (relaxed != null) dir = relaxed;
        }
        if (!GamePath.LooksValid(dir)) return Error($"目录不像 DesignData：{dir}");
        GamePath.Save(dir);
        return Success(new StudioEnvDirData(dir, true, "已保存到 studio.config.json"));
    }

    // ---------- 脚本管理 ----------

    private static IResult StudioScripts(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var cfg = LuaBridge.LoadConfig();
        var list = LuaBridge.ListScripts(cfg.ServerDir)
            .Select(s => new StudioScriptInfo(s.Name, s.Size, new DateTimeOffset(s.Modified).ToUnixTimeSeconds()))
            .ToList();
        return Success(new StudioScriptsData(list, LuaBridge.LuaDir(cfg.ServerDir), list.Count));
    }

    private static IResult StudioScriptRead(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var name = ctx.Request.Query["name"].ToString();
        if (string.IsNullOrWhiteSpace(name)) return Error("name 必填");
        try
        {
            var cfg = LuaBridge.LoadConfig();
            var n = LuaBridge.NormalizeScriptName(name);
            var content = LuaBridge.ReadScript(cfg.ServerDir, n);
            var full = Path.Combine(LuaBridge.LuaDir(cfg.ServerDir), n);
            var fi = new FileInfo(full);
            return Success(new StudioScriptContent(n, content, fi.Exists ? fi.Length : content.Length,
                fi.Exists ? new DateTimeOffset(fi.LastWriteTime).ToUnixTimeSeconds() : 0));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioScriptSave(HttpContext ctx, StudioScriptSaveRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioScriptSaveRequest();
        var name = ctx.Request.Query["name"].ToString();
        if (string.IsNullOrWhiteSpace(name)) return Error("name 必填");
        try
        {
            var cfg = LuaBridge.LoadConfig();
            var n = LuaBridge.NormalizeScriptName(name);
            LuaBridge.WriteScript(cfg.ServerDir, n, request.content ?? "");
            return Success(new StudioScriptContent(n, request.content ?? "", (request.content ?? "").Length, 0));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioScriptDelete(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var name = ctx.Request.Query["name"].ToString();
        if (string.IsNullOrWhiteSpace(name)) return Error("name 必填");
        try
        {
            var cfg = LuaBridge.LoadConfig();
            var n = LuaBridge.NormalizeScriptName(name);
            LuaBridge.DeleteScript(cfg.ServerDir, n);
            return Success(new StudioDeletedData(n));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioScriptRun(HttpContext ctx, StudioScriptRunRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioScriptRunRequest();
        if (string.IsNullOrWhiteSpace(request.name)) return Error("name 必填");
        try
        {
            var cfg = LuaBridge.LoadConfig();
            var n = LuaBridge.NormalizeScriptName(request.name);
            var receipt = StudioReceiptName(request.receipt);
            var timeout = Math.Clamp(request.timeout_ms ?? 4000, 500, 30000);
            var (reply, rec, retried) = LuaBridge.LoadAndWaitAsync(cfg, n, timeout).GetAwaiter().GetResult();
            return Success(BuildRunData(n, receipt, reply, rec, retried));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- 回执 ----------

    private static IResult StudioReceipts(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var list = LuaBridge.ListReceipts()
            .Select(s => new StudioReceiptInfo(s.Name, s.Size, new DateTimeOffset(s.Modified).ToUnixTimeSeconds()))
            .ToList();
        return Success(new StudioReceiptsData(list, LuaBridge.ReceiptDir, list.Count));
    }

    private static IResult StudioReceiptRead(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var name = ctx.Request.Query["name"].ToString();
        if (string.IsNullOrWhiteSpace(name)) return Error("name 必填");
        try
        {
            var safe = LuaBridge.SafeFileName(name);
            var content = LuaBridge.ReadReceiptFile(safe);
            return Success(new StudioReceiptContent(safe, content, content.Length, 0));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    private static IResult StudioReceiptDelete(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var name = ctx.Request.Query["name"].ToString();
        if (string.IsNullOrWhiteSpace(name)) return Error("name 必填");
        try
        {
            var safe = LuaBridge.SafeFileName(name);
            LuaBridge.DeleteReceiptFile(safe);
            return Success(new StudioDeletedData(safe));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- 快照 / 备份 ----------

    private static IResult StudioBackups(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        var list = ChainWriter.ListBackups()
            .Select(b => new StudioBackupInfo(b.Name, b.Dir, b.Summary ?? "", b.Size, b.GameDir ?? "",
                b.NewContainer ?? "", b.NewIndex ?? "", new DateTimeOffset(b.Time).ToUnixTimeSeconds()))
            .ToList();
        return Success(new StudioBackupsData(list, list.Count));
    }

    private static IResult StudioBackupRestore(HttpContext ctx, StudioBackupRestoreRequest? request)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        request ??= new StudioBackupRestoreRequest();
        if (string.IsNullOrWhiteSpace(request.name)) return Error("name 必填");
        try
        {
            var backups = ChainWriter.ListBackups();
            var match = backups.FirstOrDefault(b => b.Name == request.name || b.Dir == request.name);
            if (match == null) return Error($"没有名为 {request.name} 的快照", retcode: -404, statusCode: 404);
            var (dir, _) = GamePath.Resolve();
            var dd = new DesignData(dir);
            var msg = ChainWriter.Restore(match, dd);
            return Success(new StudioRestoreData(match.Name, msg));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- 技能清单（effect_inventory.json） ----------

    private static IResult StudioInventory(HttpContext ctx)
    {
        if (!IsAuthorized(ctx, out var unauthorized)) return unauthorized;
        try
        {
            if (!File.Exists(LuaPatch.DefaultInventoryPath))
                return Error("inventory 文件不存在：" + LuaPatch.DefaultInventoryPath, retcode: -404, statusCode: 404);
            var inv = LuaPatch.LoadInventory(LuaPatch.DefaultInventoryPath);
            var list = inv.Select(a => new StudioInventoryAvatar(
                a.Id, a.Label, a.Zh, a.En, a.Variant, a.Skills.Count)).ToList();
            return Success(new StudioInventoryData(list, list.Count));
        }
        catch (Exception ex)
        {
            return Error(ex.Message);
        }
    }

    // ---------- helpers ----------

    private static string StudioReceiptName(string? receipt)
    {
        var r = (receipt ?? "").Trim();
        if (r.Length == 0) r = LuaBridge.LoadConfig().Receipt;
        r = LuaBridge.SafeFileName(r);
        if (!r.StartsWith("htl_", StringComparison.OrdinalIgnoreCase)) r = "htl_" + r;
        if (!r.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) r += ".txt";
        return r;
    }

    private static string StudioScriptName(string? name, string fallback)
    {
        var n = (name ?? "").Trim();
        if (n.Length == 0) n = fallback;
        return LuaBridge.NormalizeScriptName(n);
    }

    private static StudioRunData BuildRunData(string script, string receipt, string reply, string? rec, bool retried)
    {
        var text = rec ?? "";
        var parsed = text.Length == 0 ? new List<ReceiptLine>() : LuaReceipt.Parse(text);
        var error = text.Length == 0 ? "未收到回执（客户端离线或脚本报错）" : LuaReceipt.ErrorOf(parsed);
        var ok = error == null && LuaReceipt.HasDone(text);
        var lines = parsed.Select(l => new StudioRunLine(l.Kind, l.Fields)).ToList();
        return new StudioRunData(script, receipt, reply.Trim(), text, text.Length > 0, ok, retried, lines, ok ? null : error);
    }

    // ---------- request / response shapes ----------

    public class StudioLuaApplyRequest
    {
        public List<StudioLuaOp>? ops { get; set; }
        public string? receipt { get; set; }
        public string? script_name { get; set; }
    }

    public class StudioLuaOp
    {
        public string table { get; set; } = "";
        public long id { get; set; }
        public int? level { get; set; }
        public string field { get; set; } = "";
        public int? index { get; set; }
        public string? key_field { get; set; }
        public int? key_value { get; set; }
        public string? value { get; set; }
        public string? label { get; set; }
    }

    public class StudioSkillPatchRequest
    {
        public int skill_id { get; set; }
        public int param_index { get; set; }
        public string? value { get; set; }
        public int? level { get; set; }
        public string? receipt { get; set; }
        public string? script_name { get; set; }
    }

    public class StudioRestoreEntry
    {
        public int level { get; set; }
        public string? value { get; set; }
    }

    public class StudioSkillRestoreRequest
    {
        public int skill_id { get; set; }
        public int param_index { get; set; }
        public string? field { get; set; }
        public List<StudioRestoreEntry>? entries { get; set; }
        public string? receipt { get; set; }
        public string? script_name { get; set; }
    }

    public class StudioSkillProbeRequest
    {
        public int skill_id { get; set; }
        public List<int>? levels { get; set; }
        public string? receipt { get; set; }
        public string? script_name { get; set; }
    }

    public class StudioMetaScanRequest
    {
        public string? kind { get; set; }
        public string? receipt { get; set; }
        public string? script_name { get; set; }
    }

    public class StudioExrankScanRequest
    {
        public string? receipt { get; set; }
        public string? script_name { get; set; }
    }

    public class StudioExrankApplyRequest
    {
        public long avatar_id { get; set; }
        public string? name_key { get; set; }
        public int param_index { get; set; }
        public string? value { get; set; }
        public string? label { get; set; }
        public string? receipt { get; set; }
        public string? script_name { get; set; }
    }

    public class StudioSwapPlanRequest
    {
        public int avatar_id { get; set; }
        public int old_skill_id { get; set; }
        public int new_skill_id { get; set; }
    }

    public class StudioScriptSaveRequest
    {
        public string? content { get; set; }
    }

    public class StudioScriptRunRequest
    {
        public string? name { get; set; }
        public string? receipt { get; set; }
        public int? timeout_ms { get; set; }
    }

    public class StudioDirRequest
    {
        public string? dir { get; set; }
    }

    public class StudioBackupRestoreRequest
    {
        public string? name { get; set; }
    }

    public class StudioAiChatRequest
    {
        public string? message { get; set; }
        public List<StudioAiHistoryEntry>? history { get; set; }
    }

    public class StudioAiHistoryEntry
    {
        public string? role { get; set; }
        public string? content { get; set; }
    }

    public class StudioAiApplyRequest
    {
        public List<StudioLuaOp>? ops { get; set; }
        public string? receipt { get; set; }
        public string? script_name { get; set; }
    }
}

public sealed record StudioSwapEditInfo(string table, string table_key, long record_offset, int at_in_record, string desc);

public sealed record StudioSwapPlanData(
    bool ok, string message, string container_md5, int avatar_id, int old_skill_id, int new_skill_id,
    string old_trigger, string new_trigger, bool same_slot, int avatar_hits, int tree_hits, string tree_summary,
    List<StudioSwapEditInfo> edits);

public sealed record StudioSwapApplyData(
    bool ok, string message, string old_trigger, string new_trigger, string backup, string new_container_md5,
    string new_index_md5, string verify, List<StudioSwapEditInfo> edits);

public sealed record StudioDeletedData(string name);

public sealed record StudioRestoreData(string name, string message);

public sealed record StudioInventoryData(List<StudioInventoryAvatar> avatars, int count);
