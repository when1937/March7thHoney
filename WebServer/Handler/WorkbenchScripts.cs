using System.Text;

namespace March7thHoney.WebServer.Handler;

// Lua scripts for /admin/api/workbench/* — executed in the running game client through LuaBridge + "/windy load".
// Plain scripts only: never contain the hoyotoonlua bootstrap marker so the client runs them as-is.
public static class WorkbenchScripts
{
    public const string StateReceipt = "htl_workbench_state.txt";
    public const string ApplyReceipt = "htl_workbench_apply.txt";

    public sealed class WorkbenchOp
    {
        public int Index { get; set; }
        public string Field { get; set; } = "";
        public string Value { get; set; } = "";
        public string? ExpectTrigger { get; set; }
        public string? ExpectCfg { get; set; }
    }

    public sealed class WorkbenchSwap
    {
        public int A { get; set; }
        public int B { get; set; }
        public string? ExpectATrigger { get; set; }
        public string? ExpectACfg { get; set; }
        public string? ExpectBTrigger { get; set; }
        public string? ExpectBCfg { get; set; }
    }

    private const string Header = """
      local RECEIPT = "__RECEIPT__"
      local OUT = {}
      local function esc(v)
        if v == nil then return "" end
        local ok, s = pcall(tostring, v)
        if not ok then return "<err>" end
        if s == nil then return "" end
        s = string.gsub(s, "\\", "\\\\")
        s = string.gsub(s, "\t", "\\t")
        s = string.gsub(s, "\n", "\\n")
        s = string.gsub(s, "\r", "\\r")
        if #s > 400 then s = string.sub(s, 1, 400) .. "..." end
        return s
      end
      local function add(s) OUT[#OUT + 1] = s end
      local function kv(k, v) return k .. "=" .. esc(v) end
      local function flush()
        local okp, path = pcall(function() return CS.UnityEngine.Application.persistentDataPath end)
        if okp then pcall(function() CS.System.IO.File.WriteAllText(path .. "/" .. RECEIPT, table.concat(OUT, "\n") .. "\n") end) end
      end
      local function S(v)
        if v == nil then return "" end
        local ok, s = pcall(tostring, v)
        if not ok or s == nil then return "" end
        return s
      end
      local function P(obj, name)
        if obj == nil then return nil end
        local ok, v = pcall(function() return obj[name] end)
        if ok then return v end
        return nil
      end
      local function F(obj, name)
        if obj == nil then return nil end
        local ok, v = pcall(function()
          local f = obj:GetType():GetField(name, 60)
          if f == nil then return nil end
          return f:GetValue(obj)
        end)
        if ok then return v end
        return nil
      end
      local function bool01(v)
        if v == true then return "1" end
        if v == false then return "0" end
        return ""
      end
      local function enumScalar(v)
        if v == nil then return "" end
        local ok, s = pcall(tostring, v)
        if not ok or s == nil then return "" end
        local i = string.find(s, ": ", 1, true)
        if i then return string.sub(s, 1, i - 1) end
        return s
      end
      local function safeGetAny(obj, names)
        if obj == nil then return nil end
        for _, n in ipairs(names) do
          local v = P(obj, n)
          if v ~= nil then return v end
        end
        return nil
      end
      """;

    public static string StateScript()
    {
        var sb = new StringBuilder();
        sb.Append(Header.Replace("__RECEIPT__", StateReceipt));
        sb.AppendLine();
        sb.AppendLine("""
      local okAll, errAll = pcall(function()
        local ph = CS.RPG.Client.GlobalVars.s_GamePhaseManager:GetCurrentPhase()
        local pname = S(ph)
        local inBattle = string.find(pname, "BattleGamePhase", 1, true) ~= nil
        if not inBattle then
          add("head\t" .. kv("phase", pname) .. "\t" .. kv("in_battle", "0"))
          return
        end
        local bi = P(ph, "BattleInstanceRef")
        local tm = bi and P(bi, "TurnBasedGameModeRef")
        local gw = bi and P(bi, "GameWorldRef")
        local em = gw and P(gw, "EntityManagerRef")
        local turnState = ""
        local casterName = ""
        local casterRef = ""
        if tm ~= nil then
          local ok1, v = pcall(function() return tm:GetTurnState() end)
          if ok1 then turnState = enumScalar(v) end
          local ok2, e = pcall(function() return tm:GetCurrenTurnActionEntity() end)
          if ok2 and e ~= nil then
            casterRef = S(e)
            casterName = S(P(e, "Name"))
          end
        end
        add("head\t" .. kv("phase", pname) .. "\t" .. kv("in_battle", "1")
          .. "\t" .. kv("turn_state", turnState) .. "\t" .. kv("caster", casterName) .. "\t" .. kv("caster_ref", casterRef))
        if em == nil then return end
        local tSC = CS.System.Type.GetType("RPG.GameCore.SkillCharacterComponent")
        local tAD = CS.System.Type.GetType("RPG.GameCore.AvatarDataComponent")
        local enumDone = {}
        local function emitEnum(kind, v)
          if enumDone[kind] or v == nil then return end
          local okn, names = pcall(function() return CS.System.Enum.GetNames(v:GetType()) end)
          if okn and names ~= nil then
            local parts = {}
            for i = 0, names.Length - 1 do parts[#parts + 1] = S(names[i]) end
            add("enum\t" .. kv("kind", kind) .. "\t" .. kv("names", table.concat(parts, "|")))
            enumDone[kind] = true
          end
        end
        local dict = em:GetAllEnityDictionary()
        local en = dict:GetEnumerator()
        while en:MoveNext() do
          local e = en.Current.Value
          local nm = S(P(e, "Name"))
          if nm ~= "" then
            local okS, sc = pcall(function() return e:GetComponent(tSC) end)
            if okS and sc ~= nil then
              local list = P(sc, "SkillDataList")
              if list == nil then list = F(sc, "_SkillDataList") end
              local okA, ad = pcall(function() return e:GetComponent(tAD) end)
              if not okA then ad = nil end
              local row = F(ad, "_AvatarRowData")
              local aid = safeGetAny(row, { "AvatarID", "AvatarId", "ID", "Id" })
              if aid == nil then aid = safeGetAny(ad, { "AvatarID", "AvatarId" }) end
              local isAvatar = (ad ~= nil) or (string.find(nm, "Avatar_", 1, true) ~= nil)
              local count = 0
              if list ~= nil then count = list.Count end
              add("char\t" .. kv("ent", nm) .. "\t" .. kv("avatar_id", aid or "") .. "\t" .. kv("is_avatar", isAvatar and "1" or "0") .. "\t" .. kv("count", count))
              if list ~= nil then
                for i = 0, list.Count - 1 do
                  local sd = list[i]
                  if sd ~= nil then
                    local cfg = P(sd, "Config")
                    local skType = P(cfg, "SkillType")
                    local useType = P(cfg, "UseType")
                    local ui = P(sd, "UISkillIndex")
                    local ctrl = P(sd, "CurrentCtrlType")
                    local attack = P(sd, "AttackType")
                    local effect = P(sd, "SkillEffect")
                    emitEnum("skilltype", skType)
                    emitEnum("usetype", useType)
                    emitEnum("uiskillindex", ui)
                    emitEnum("ctrltype", ctrl)
                    emitEnum("attacktype", attack)
                    emitEnum("skilleffect", effect)
                    add("skill\t" .. kv("ent", nm) .. "\t" .. kv("idx", i)
                      .. "\t" .. kv("id", P(sd, "SkillConfigID"))
                      .. "\t" .. kv("trig", P(sd, "SkillTriggerKey"))
                      .. "\t" .. kv("cfg", P(cfg, "Name"))
                      .. "\t" .. kv("type", enumScalar(skType))
                      .. "\t" .. kv("use", enumScalar(useType))
                      .. "\t" .. kv("entry", P(cfg, "EntryAbility"))
                      .. "\t" .. kv("prep", P(cfg, "PrepareAbility"))
                      .. "\t" .. kv("ui", enumScalar(ui))
                      .. "\t" .. kv("ctrl", enumScalar(ctrl))
                      .. "\t" .. kv("attack", enumScalar(attack))
                      .. "\t" .. kv("effect", enumScalar(effect))
                      .. "\t" .. kv("usable", bool01(P(sd, "IsUsableConditionMeet")))
                      .. "\t" .. kv("visible", bool01(P(sd, "IsVisableCondtionMeet")))
                      .. "\t" .. kv("insert", bool01(P(sd, "IsInsertCondtionMeet"))))
                  end
                end
              end
            end
          end
        end
      end)
      if not okAll then add("error\t" .. kv("msg", errAll)) end
      flush()
      add("done\tcount=1")
      flush()
      """);
        return sb.ToString();
    }

    public static string ApplyScript(string entity, IReadOnlyList<WorkbenchOp> ops, IReadOnlyList<WorkbenchSwap> swaps)
    {
        var sb = new StringBuilder();
        sb.Append(Header.Replace("__RECEIPT__", ApplyReceipt));
        sb.AppendLine();
        sb.AppendLine("local TARGET = " + LuaQuote(entity));
        sb.AppendLine("local OPS = {");
        foreach (var op in ops)
        {
            sb.AppendLine("  { idx = " + op.Index + ", field = " + LuaQuote(op.Field) + ", value = " + LuaQuote(op.Value)
                + ", expect_trig = " + LuaQuote(op.ExpectTrigger) + ", expect_cfg = " + LuaQuote(op.ExpectCfg) + " },");
        }
        sb.AppendLine("}");
        sb.AppendLine("local SWAPS = {");
        foreach (var sw in swaps)
        {
            sb.AppendLine("  { a = " + sw.A + ", b = " + sw.B
                + ", expect_a_trig = " + LuaQuote(sw.ExpectATrigger) + ", expect_a_cfg = " + LuaQuote(sw.ExpectACfg)
                + ", expect_b_trig = " + LuaQuote(sw.ExpectBTrigger) + ", expect_b_cfg = " + LuaQuote(sw.ExpectBCfg) + " },");
        }
        sb.AppendLine("}");
        sb.AppendLine("""
      local function matchExpect(sd, trig, cfgName)
        if sd == nil then return false end
        if trig ~= nil and trig ~= "" then
          if S(P(sd, "SkillTriggerKey")) ~= trig then return false end
        end
        if cfgName ~= nil and cfgName ~= "" then
          local cfg = P(sd, "Config")
          if S(P(cfg, "Name")) ~= cfgName then return false end
        end
        return true
      end
      local okAll, errAll = pcall(function()
        local ph = CS.RPG.Client.GlobalVars.s_GamePhaseManager:GetCurrentPhase()
        if not string.find(S(ph), "BattleGamePhase", 1, true) then
          add("error\t" .. kv("msg", "not_in_battle"))
          return
        end
        local bi = P(ph, "BattleInstanceRef")
        local gw = bi and P(bi, "GameWorldRef")
        local em = gw and P(gw, "EntityManagerRef")
        if em == nil then add("error\t" .. kv("msg", "no_entity_manager")) return end
        local tSC = CS.System.Type.GetType("RPG.GameCore.SkillCharacterComponent")
        local targetSc = nil
        local en = em:GetAllEnityDictionary():GetEnumerator()
        while en:MoveNext() do
          local e = en.Current.Value
          if S(P(e, "Name")) == TARGET then
            local okS, sc = pcall(function() return e:GetComponent(tSC) end)
            if okS and sc ~= nil then targetSc = sc break end
          end
        end
        if targetSc == nil then add("error\t" .. kv("msg", "character_not_found")) return end
        local list = P(targetSc, "SkillDataList")
        if list == nil then list = F(targetSc, "_SkillDataList") end
        if list == nil then add("error\t" .. kv("msg", "no_skill_list")) return end
        local count = list.Count
        add("head\t" .. kv("entity", TARGET) .. "\t" .. kv("count", count))

        for _, sw in ipairs(SWAPS) do
          local a, b = sw.a, sw.b
          local okSwap = true
          local msg = ""
          if a < 0 or b < 0 or a >= count or b >= count or a == b then
            okSwap = false; msg = "out_of_range"
          else
            local sda, sdb = list[a], list[b]
            if sda == nil or sdb == nil then okSwap = false; msg = "nil_skill" end
            if okSwap and not matchExpect(sda, sw.expect_a_trig, sw.expect_a_cfg) then okSwap = false; msg = "stale" end
            if okSwap and not matchExpect(sdb, sw.expect_b_trig, sw.expect_b_cfg) then okSwap = false; msg = "stale" end
            if okSwap then
              local okw, errw = pcall(function()
                local ta, ca, ra = sda.SkillTriggerKey, sda.Config, sda.RowData
                local tb, cb, rb = sdb.SkillTriggerKey, sdb.Config, sdb.RowData
                sda.SkillTriggerKey = tb; sda.Config = cb; sda.RowData = rb
                sdb.SkillTriggerKey = ta; sdb.Config = ca; sdb.RowData = ra
              end)
              if not okw then okSwap = false; msg = "write_error:" .. S(errw) end
            end
          end
          local ta = ""; local tb = ""; local ca = ""; local cb = ""
          if a >= 0 and a < count and list[a] ~= nil then
            ta = S(P(list[a], "SkillTriggerKey")); ca = S(P(P(list[a], "Config"), "Name"))
          end
          if b >= 0 and b < count and list[b] ~= nil then
            tb = S(P(list[b], "SkillTriggerKey")); cb = S(P(P(list[b], "Config"), "Name"))
          end
          add("swap\t" .. kv("a", a) .. "\t" .. kv("b", b) .. "\t" .. kv("trig_a", ta) .. "\t" .. kv("trig_b", tb)
            .. "\t" .. kv("cfg_a", ca) .. "\t" .. kv("cfg_b", cb) .. "\t" .. kv("ok", okSwap and "1" or "0") .. "\t" .. kv("msg", msg))
        end

        for _, op in ipairs(OPS) do
          local idx = op.idx
          local old = ""
          local after = ""
          local okOp = true
          local msg = ""
          if idx < 0 or idx >= count then
            okOp = false; msg = "out_of_range"
          else
            local sd = list[idx]
            if sd == nil then
              okOp = false; msg = "nil_skill"
            elseif not matchExpect(sd, op.expect_trig, op.expect_cfg) then
              okOp = false; msg = "stale"
            else
              local okw, errw = pcall(function()
                if op.field == "SkillTriggerKey" then
                  old = S(P(sd, "SkillTriggerKey"))
                  sd.SkillTriggerKey = op.value
                elseif op.field == "SkillType" then
                  local cfg = P(sd, "Config")
                  if cfg == nil then error("no_config") end
                  old = enumScalar(P(cfg, "SkillType"))
                  cfg.SkillType = CS.System.Enum.Parse(P(cfg, "SkillType"):GetType(), op.value)
                elseif op.field == "UseType" then
                  local cfg = P(sd, "Config")
                  if cfg == nil then error("no_config") end
                  old = enumScalar(P(cfg, "UseType"))
                  cfg.UseType = CS.System.Enum.Parse(P(cfg, "UseType"):GetType(), op.value)
                else
                  error("unknown_field:" .. S(op.field))
                end
              end)
              if not okw then okOp = false; msg = S(errw) end
            end
          end
          if idx >= 0 and idx < count and list[idx] ~= nil then
            local sd2 = list[idx]
            if op.field == "SkillTriggerKey" then after = S(P(sd2, "SkillTriggerKey"))
            elseif op.field == "SkillType" then after = enumScalar(P(P(sd2, "Config"), "SkillType"))
            elseif op.field == "UseType" then after = enumScalar(P(P(sd2, "Config"), "UseType")) end
          end
          add("set\t" .. kv("idx", idx) .. "\t" .. kv("field", op.field) .. "\t" .. kv("value", op.value)
            .. "\t" .. kv("old", old) .. "\t" .. kv("after", after) .. "\t" .. kv("ok", okOp and "1" or "0") .. "\t" .. kv("msg", msg))
        end
      end)
      if not okAll then add("error\t" .. kv("msg", errAll)) end
      flush()
      add("done\tcount=1")
      flush()
      """);
        return sb.ToString();
    }

    private static string LuaQuote(string? value)
    {
        if (value == null) return "nil";
        var sb = new StringBuilder("\"");
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < 0x20) sb.Append('\\').Append(((int)ch).ToString("000"));
                    else sb.Append(ch);
                    break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }
}
