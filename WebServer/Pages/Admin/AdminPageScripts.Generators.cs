namespace March7thHoney.WebServer.Pages;

public static partial class AdminPageScripts
{
    private static string GeneratorsModule()
    {
        return """
      // ============================================================ generators
      // 指令生成器：常见指令 / 全部指令 / 遗器 / 角色 / 记录 / 查询 / 场景任务 / 账号邮件 / 差分宇宙 / 控制台。
      // 数据集：/admin/generators/*.js（window.SR_DATA / SR_CHARACTER_DATA / SR_CHARACTER / SR_IMPORT）；
      // 本服目录：GET /admin/api/generators/catalog；所有生成命令统一走 POST /admin/api/commands。
      ICONS["generators"] = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z"/></svg>';

      const GEN_TABS = [
        { id: "common", label: ["常见指令", "Common"] },
        { id: "commands", label: ["全部指令", "Commands"] },
        { id: "relic", label: ["遗器生成器", "Relics"] },
        { id: "character", label: ["角色配置", "Character"] },
        { id: "records", label: ["配置记录", "Records"] },
        { id: "lookup", label: ["物品查询", "Lookup"] },
        { id: "world", label: ["场景 / 任务", "Scene / Mission"] },
        { id: "account", label: ["账号 / 邮件", "Account / Mail"] },
        { id: "gameplay", label: ["差分宇宙", "Gameplay"] },
        { id: "gm", label: ["控制台", "Console"] }
      ];

      const GEN_RECORD_KEY = "m7-generators-records";
      const GEN_GM_HISTORY_KEY = "m7-generators-gm-history";
      const GEN_SLOTS = ["头部", "手部", "躯干", "脚部", "位面球", "连结绳"];
      const GEN_SLOTS_EN = ["Head", "Hands", "Body", "Feet", "Planar Sphere", "Link Rope"];
      const GEN_RESOURCES = ["星琼", "信用点", "古老梦华", "星轨专票", "星轨通票", "燃料", "遗器残骸", "自塑尘脂", "命运的足迹", "未熄的星芒", "旅伴金灵", "光锥碎忆", "提纯以太", "遗失晶块", "漫游指南", "冒险记录", "凝缩以太"];
      const GEN_GIVEALL = [
        { cmd: "/giveall avatar r6 l80", zh: "全部角色满星魂满级" },
        { cmd: "/giveall lightcone r5 l80 x1", zh: "全部光锥满叠影满级" },
        { cmd: "/giveall relic l15 x1", zh: "全部遗器满级" },
        { cmd: "/giveall material x999", zh: "全部材料 x999" },
        { cmd: "/giveall materials x999", zh: "全部养成材料 x999" },
        { cmd: "/giveall unlock", zh: "解锁全部内容" },
        { cmd: "/giveall skin", zh: "全部皮肤" },
        { cmd: "/giveall train", zh: "全部行迹" },
        { cmd: "/giveall pet x1", zh: "全部宠物" },
        { cmd: "/giveall path", zh: "全部命途" }
      ];
      const GEN_PRESETS = [
        { cmd: "/giveall avatar", zh: "获得全部角色" },
        { cmd: "/giveall lightcone l80 r5", zh: "获得全部光锥（满级满叠影）" },
        { cmd: "/avatar rank -1 0", zh: "所有角色 0 星魂" },
        { cmd: "/give 22 x999999", zh: "开拓等级满级（里程）" },
        { cmd: "/give 102 x1000", zh: "星轨专票 x1000" },
        { cmd: "/give 101 x1000", zh: "星轨通票 x1000" },
        { cmd: "/lineup heal", zh: "队伍回满" },
        { cmd: "/hero gender 1", zh: "切换男主" },
        { cmd: "/hero gender 2", zh: "切换女主" },
        { cmd: "/kick", zh: "踢出当前玩家" },
        { cmd: "/reload banner", zh: "重载卡池" },
        { cmd: "/setlevel 70", zh: "开拓等级 70" },
        { cmd: "/unstuck {uid}", zh: "解除场景卡死（使用目标 UID）" },
        { cmd: "/clear relic", zh: "清理遗器" },
        { cmd: "/clear equipment", zh: "清理光锥" }
      ];
      const GEN_SUB_PRESETS = [
        { id: "crit", ids: [8, 9, 7, 4], zh: "双暴" },
        { id: "spd_crit", ids: [8, 9, 7, 5], zh: "速度双暴" },
        { id: "break", ids: [12, 7, 8, 9], zh: "击破速度" },
        { id: "ehr", ids: [10, 7, 8, 9], zh: "命中速度" },
        { id: "hp_spd", ids: [4, 7, 8, 9], zh: "生命速度" },
        { id: "max", ids: [8, 9, 7, 4], zh: "全部满档", max: true },
        { id: "clear", ids: [], zh: "清空" }
      ];
      const GEN_LOOKUP_KINDS = [
        { id: "all", zh: "全部" },
        { id: "avatar", zh: "角色" },
        { id: "lightcone", zh: "光锥" },
        { id: "item", zh: "物品" },
        { id: "relic", zh: "遗器" },
        { id: "monster", zh: "怪物" },
        { id: "mission", zh: "任务" },
        { id: "submission", zh: "子任务" },
        { id: "prop", zh: "物件" },
        { id: "stage", zh: "关卡" },
        { id: "plane", zh: "星区" }
      ];

      const genState = {
        root: null,
        loading: false,
        loaded: false,
        loadError: null,
        catalog: null,
        tab: "common",
        target: "",
        log: [],
        common: { itemId: "1", amount: "1", level: "", rank: "" },
        commandFilter: "",
        commandInput: "",
        relic: { set: 101, slot: 0, rarity: 5, level: "15", count: "1", main: 0, subs: [], preset: "", max: false, history: [] },
        character: { avatarId: 0, level: "80", rank: "0", talent: "10", pathId: "", coneId: 0, coneLevel: "80", superimposition: "1", relics: [null, null, null, null, null, null], importText: "", importItems: [], importError: "", recordName: "", guideIndex: 0 },
        records: [],
        recordsImportText: "",
        lookup: { kind: "all", query: "" },
        world: { plane: "", entry: "", floor: "", group: "", prop: "", state: "0", entity: "", fsvName: "", fsvValue: "", gpGroup: "", gpName: "", gpValue: "", distance: "10", main: "", sub: "" },
        account: { action: "create", username: "", email: "", password: "", uid: "", role: "", duration: "7d", reason: "", verified: false, sender: "Admin", template: "100", days: "30", title: "", content: "", attach: "", mailAll: false },
        gameplay: { gold: "100", role: "", star: "", equip: "", consumable: "", orb: "", chapter: "1", stage: "1", exp: "", hp: "", maxhp: "", refresh: "", emblem: "", streak: "", augment: "", trailblaze: "" },
        gm: { text: "", history: [] }
      };

      // ------------------------------------------------------------ helpers

      function genT(zh, en) {
        return state.lang === "en" ? en : zh;
      }

      function genData() { return window.SR_DATA || null; }
      function genMath() { return window.SR_CHARACTER || null; }
      function genCharData() { return window.SR_CHARACTER_DATA || null; }
      function genImportLib() { return window.SR_IMPORT || null; }
      function genGuide() { return window.SR_GUIDE || null; }
      function genCat() { return genState.catalog || null; }

      function genIconUrl(kind, id) {
        return `/admin/api/studio/icon?kind=${encodeURIComponent(kind)}&id=${encodeURIComponent(id)}&token=${encodeURIComponent(state.token || "")}`;
      }

      function genNum(value, fallback) {
        const parsed = parseInt(value, 10);
        return Number.isFinite(parsed) ? parsed : fallback;
      }

      function genSetPath(target, path, value) {
        const keys = String(path).split(".");
        let cur = target;
        for (let i = 0; i < keys.length - 1; i++) {
          if (cur[keys[i]] === undefined || cur[keys[i]] === null) cur[keys[i]] = {};
          cur = cur[keys[i]];
        }
        cur[keys[keys.length - 1]] = value;
      }

      function genParseField(el) {
        const type = el.dataset.genType || "str";
        if (type === "int") {
          const n = parseInt(el.value, 10);
          return Number.isFinite(n) ? n : 0;
        }
        if (type === "num") {
          const n = parseInt(el.value, 10);
          return Number.isFinite(n) ? n : "";
        }
        if (type === "bool") return !!el.checked;
        return el.value;
      }

      function genSyncDom() {
        const root = genState.root;
        if (!root) return;
        for (const el of root.querySelectorAll("[data-gen]")) {
          genSetPath(genState, el.dataset.gen, genParseField(el));
        }
      }

      function genQuoteArg(value) {
        const text = String(value ?? "");
        if (!text) return "";
        return /\s/.test(text) ? `"${text.replace(/"/g, "'")}"` : text;
      }

      function genTargetUid() {
        const uid = parseInt(genState.target, 10);
        return Number.isFinite(uid) && uid > 0 ? uid : 0;
      }

      // ------------------------------------------------------------ records

      function genLoadRecords() {
        try {
          const raw = window.localStorage.getItem(GEN_RECORD_KEY);
          const list = raw ? JSON.parse(raw) : [];
          return Array.isArray(list) ? list.filter(item => item && item.config) : [];
        } catch {
          return [];
        }
      }

      function genPersistRecords() {
        try {
          window.localStorage.setItem(GEN_RECORD_KEY, JSON.stringify(genState.records));
        } catch {
          // 存储不可用时只保留内存中的记录
        }
      }

      function genLoadGmHistory() {
        try {
          const raw = window.localStorage.getItem(GEN_GM_HISTORY_KEY);
          const list = raw ? JSON.parse(raw) : [];
          return Array.isArray(list) ? list.filter(item => typeof item === "string").slice(0, 30) : [];
        } catch {
          return [];
        }
      }

      function genPersistGmHistory() {
        try {
          window.localStorage.setItem(GEN_GM_HISTORY_KEY, JSON.stringify(genState.gm.history.slice(0, 30)));
        } catch {
          // 同上
        }
      }

      // ------------------------------------------------------------ data loading

      function genLoadScript(src) {
        return new Promise((resolve, reject) => {
          const existing = document.querySelector(`script[data-gen-src="${src}"]`);
          if (existing) {
            if (existing.dataset.genLoaded === "1") {
              resolve();
              return;
            }
            existing.addEventListener("load", () => resolve(), { once: true });
            existing.addEventListener("error", () => reject(new Error("script " + src)), { once: true });
            return;
          }
          const el = document.createElement("script");
          el.src = src;
          el.async = true;
          el.dataset.genSrc = src;
          el.addEventListener("load", () => {
            el.dataset.genLoaded = "1";
            resolve();
          }, { once: true });
          el.addEventListener("error", () => reject(new Error("script " + src)), { once: true });
          document.head.appendChild(el);
        });
      }

      async function genEnsureData() {
        if (genState.loaded || genState.loading) return;
        genState.loading = true;
        genState.loadError = null;
        try {
          const catalogTask = api("/admin/api/generators/catalog");
          await genLoadScript("/admin/generators/data.js");
          await genLoadScript("/admin/generators/character-data.js");
          await genLoadScript("/admin/generators/character-config.js");
          await genLoadScript("/admin/generators/character-import.js");
          try {
            await genLoadScript("/admin/generators/guide-data.js");
          } catch {
            // Guide data is optional; the rest of the generators still work without it.
          }
          genState.catalog = await catalogTask;
          genState.loaded = !!window.SR_DATA;
          if (!genState.loaded) genState.loadError = "SR_DATA missing";
        } catch (error) {
          genState.loadError = errorMessage(error);
        } finally {
          genState.loading = false;
        }
      }

      async function genReload() {
        genState.loaded = false;
        genState.loadError = null;
        genRender();
        await genEnsureData();
        genInitDefaults();
        genRender();
      }

      registerModule({
        id: "generators",
        icon: ICONS.generators,
        async load() {
          genState.records = genLoadRecords();
          genState.gm.history = genLoadGmHistory();
          await genEnsureData();
          genInitDefaults();
        },
        render(root) {
          genState.root = root;
          genRender();
        }
      });

      // ------------------------------------------------------------ relic helpers

      function genDefaultSubs() {
        return [
          { id: 8, count: 2 },
          { id: 9, count: 1 },
          { id: 7, count: 1 },
          { id: 4, count: 1 }
        ];
      }

      function genDistribute(ids, total) {
        const list = ids.map(id => ({ id, count: 1 }));
        let extra = Math.max(0, total - list.length);
        let index = 0;
        while (extra > 0 && list.length) {
          list[index % list.length].count += 1;
          extra -= 1;
          index += 1;
        }
        return list;
      }

      function genRelicPieceFor(setId, slot, rarity) {
        const data = genData();
        if (!data) return null;
        const set = Number(setId) || 0;
        const slotNum = Number(slot) || 0;
        const rarityNum = Number(rarity) || 5;
        let list = data.relics.filter(piece => piece.set === set && piece.slot === slotNum && piece.s === rarityNum);
        if (!list.length) list = data.relics.filter(piece => piece.set === set && piece.slot === slotNum && piece.s === 5);
        if (!list.length) list = data.relics.filter(piece => piece.set === set && piece.slot === slotNum);
        return list[0] || null;
      }

      function genMainAffixes(piece) {
        if (!piece) return [];
        const data = genData();
        const cat = genCat();
        const all = data.mainAffix[piece.m] || data.mainAffix[String(piece.m)] || [];
        const allowed = cat?.mainAffix?.[String(piece.m)];
        const list = Array.isArray(allowed) && allowed.length ? all.filter(affix => allowed.includes(affix.id)) : all;
        return list.length ? list : all;
      }

      function genSubAffixes(piece) {
        if (!piece) return [];
        const data = genData();
        const cat = genCat();
        const all = data.subAffix[piece.sub] || data.subAffix[String(piece.sub)] || [];
        const allowed = cat?.subAffix?.[String(piece.sub)];
        const list = Array.isArray(allowed) && allowed.length ? all.filter(affix => allowed.includes(affix.id)) : all;
        return list.length ? list : all;
      }

      function genEnsureRelicPiece() {
        const data = genData();
        if (!data) return;
        const set = Number(genState.relic.set) || 0;
        const info = data.relicSets[set] || data.relicSets[String(set)];
        const planar = !!info?.planar;
        const slots = planar ? [4, 5] : [0, 1, 2, 3];
        if (!slots.includes(Number(genState.relic.slot))) genState.relic.slot = slots[0];
        const piece = genRelicPieceFor(genState.relic.set, genState.relic.slot, genState.relic.rarity);
        const mains = genMainAffixes(piece);
        if (!mains.some(affix => affix.id === Number(genState.relic.main))) genState.relic.main = mains[0]?.id || 1;
        const subs = genSubAffixes(piece);
        genState.relic.subs = (genState.relic.subs || [])
          .filter(sub => sub && subs.some(affix => affix.id === Number(sub.id)))
          .map(sub => ({ id: Number(sub.id), count: Math.max(0, genNum(sub.count, 1)) }));
        if (!genState.relic.subs.length) {
          genState.relic.subs = genDefaultSubs().filter(sub => subs.some(affix => affix.id === sub.id));
        }
      }

      function genInitDefaults() {
        const data = genData();
        if (!data) return;
        const cat = genCat();
        if (!genState.relic.set) {
          const sets = cat?.sets?.length ? cat.sets : Object.keys(data.relicSets || {}).map(Number);
          genState.relic.set = sets[0] || 101;
        }
        if (!genState.relic.subs.length) genState.relic.subs = genDefaultSubs();
        genEnsureRelicPiece();
        if (!genState.character.avatarId) genState.character.avatarId = data.avatars[0]?.id || 1001;
      }

      function genRelicCommand(piece, mainId, subs, level, count, maxSubAffixes) {
        if (!piece) return "";
        const parts = ["/relic", String(piece.id)];
        if (mainId) parts.push(String(mainId));
        for (const sub of subs || []) {
          if (!sub || !sub.id) continue;
          // The /relic argument counts upgrade hits: 0 is the base roll, 1 is one upgrade.
          parts.push(`${sub.id}:${Math.max(0, genNum(sub.count, 1) - 1)}`);
        }
        parts.push(`l${Math.max(0, genNum(level, 0))}`);
        parts.push(`x${Math.max(1, genNum(count, 1))}`);
        if (maxSubAffixes) parts.push("-max");
        return parts.join(" ");
      }

      // Total sub-affix hits a 4-sub relic has at this level: 4 base rolls plus one upgrade per 3 levels.
      function genRelicMaxHits(level) {
        return 4 + Math.floor(Math.max(0, genNum(level, 0)) / 3);
      }

      function genRelicSetCommands(setId, rarity, mainId, subs, level, count, maxSubAffixes) {
        const data = genData();
        if (!data) return [];
        const set = Number(setId);
        const info = data.relicSets[set] || data.relicSets[String(set)];
        const slots = info?.planar ? [4, 5] : [0, 1, 2, 3];
        const commands = [];
        for (const slot of slots) {
          const piece = genRelicPieceFor(set, slot, rarity);
          if (!piece) continue;
          const mains = genMainAffixes(piece);
          const main = mains.some(affix => affix.id === Number(mainId)) ? Number(mainId) : (mains[0]?.id || 1);
          const allowedSubs = genSubAffixes(piece);
          const useSubs = (subs || []).filter(sub => sub && allowedSubs.some(affix => affix.id === Number(sub.id)));
          commands.push(genRelicCommand(piece, main, useSubs, level, count, maxSubAffixes));
        }
        return commands;
      }

      function genAffixMainValue(affix, level) {
        if (!affix) return 0;
        return affix.b + affix.a * Math.max(0, Number(level) || 0);
      }

      function genAffixSubValue(affix, count) {
        if (!affix) return 0;
        return affix.b * Math.max(1, Number(count) || 1);
      }

      function genFormatStat(prop, value) {
        const num = Number(value) || 0;
        const key = String(prop || "");
        if (/Ratio|Base/.test(key)) return (num * 100).toFixed(1) + "%";
        return String(Math.round(num * 10) / 10);
      }

      function genRelicHistoryPush(command) {
        if (!command) return;
        genState.relic.history = [command, ...(genState.relic.history || []).filter(item => item !== command)].slice(0, 8);
      }

      // ------------------------------------------------------------ character helpers

      function genDefaultSetForSlot(slot) {
        const data = genData();
        if (!data) return 101;
        const cat = genCat();
        const avatarId = Number(genState.character.avatarId);
        const rec = cat?.recommend?.find(item => Number(item.avatar) === avatarId);
        const planar = slot >= 4;
        if (rec) {
          const list = planar ? rec.set2 : rec.set4;
          if (list && list.length) return list[0];
        }
        const sets = Object.keys(data.relicSets || {}).map(Number).sort((a, b) => a - b).filter(setId => {
          const info = data.relicSets[setId] || data.relicSets[String(setId)];
          return !!info?.planar === planar && data.relics.some(piece => piece.set === setId && piece.slot === slot && piece.s === 5);
        });
        return sets[0] || (planar ? 301 : 101);
      }

      function genSetsForSlot(slot) {
        const data = genData();
        if (!data) return [];
        const planar = slot >= 4;
        return Object.keys(data.relicSets || {}).map(Number).sort((a, b) => a - b).filter(setId => {
          const info = data.relicSets[setId] || data.relicSets[String(setId)];
          return !!info?.planar === planar && data.relics.some(piece => piece.set === setId && piece.slot === slot && piece.s === 5);
        }).map(setId => ({
          id: setId,
          name: (data.relicSets[setId] || data.relicSets[String(setId)])?.n || String(setId)
        }));
      }

      function genCharSlot(slot) {
        let entry = genState.character.relics[slot];
        if (!entry || typeof entry !== "object") {
          entry = { set: 0, main: 0, level: "15", subs: null, max: false };
          genState.character.relics[slot] = entry;
        }
        entry.max = !!entry.max;
        if (!entry.set) entry.set = genDefaultSetForSlot(slot);
        const piece = genRelicPieceFor(entry.set, slot, 5);
        const mains = genMainAffixes(piece);
        if (!mains.some(affix => affix.id === Number(entry.main))) entry.main = mains[0]?.id || 1;
        if (!Array.isArray(entry.subs)) {
          const base = (genState.relic.subs && genState.relic.subs.length) ? genState.relic.subs : genDefaultSubs();
          entry.subs = base.map(sub => ({ id: Number(sub.id) || 0, count: Math.max(0, genNum(sub.count, 1)) }));
        }
        entry.subs = [0, 1, 2, 3].map(index => {
          const sub = entry.subs[index];
          return { id: Number(sub?.id) || 0, count: Math.max(0, genNum(sub?.count, 1)) };
        });
        return entry;
      }

      function genCharSlotSubs(entry, piece) {
        const allowed = genSubAffixes(piece);
        return (entry?.subs || [])
          .filter(sub => sub && Number(sub.id) && allowed.some(affix => affix.id === Number(sub.id)))
          .map(sub => ({ id: Number(sub.id), count: Math.max(0, genNum(sub.count, 1)) }));
      }

      // Official recommendation: fill all six relic slots with the recommended sets, main affix and sub affixes.
      function genApplyOfficialRecommend() {
        const cat = genCat();
        const avatarId = Number(genState.character.avatarId);
        const rec = cat?.recommend?.find(item => Number(item.avatar) === avatarId);
        if (!rec) return { ok: false, slots: 0 };
        const fallbackProps = ["CriticalChanceBase", "CriticalDamageBase", "SpeedDelta", "AttackAddedRatio", "HPAddedRatio", "StatusResistanceBase"];
        let applied = 0;
        for (let slot = 0; slot < 6; slot++) {
          const set = genDefaultSetForSlot(slot);
          const piece = genRelicPieceFor(set, slot, 5);
          if (!piece) continue;
          const entry = genCharSlot(slot);
          const mains = genMainAffixes(piece);
          const wantMain = rec.property?.[String(slot + 1)] || "";
          const mainAffix = mains.find(affix => affix.p === wantMain) || mains[0];
          const mainProp = mainAffix?.p || "";
          const allowed = genSubAffixes(piece);
          const level = Math.max(0, Math.min(15, genNum(entry.level, 15)));
          const maxHits = genRelicMaxHits(level);
          const picked = [];
          const addSub = (affix, count) => {
            if (!affix || picked.length >= 4) return;
            if (affix.p === mainProp || picked.some(item => item.id === affix.id)) return;
            picked.push({ id: Number(affix.id), count: Math.max(1, genNum(count, 1)) });
          };
          for (const sub of (rec.slotSubs?.[String(slot + 1)] || [])) {
            addSub(allowed.find(affix => affix.p === sub.prop), sub.count);
          }
          for (const prop of fallbackProps) {
            if (picked.length >= 4) break;
            addSub(allowed.find(affix => affix.p === prop), 1);
          }
          if (picked.length) {
            // Keep the normal hit budget for the slot level: trim from the tail or pad the priority entries.
            let extra = maxHits - picked.reduce((sum, item) => sum + item.count, 0);
            for (let index = picked.length - 1; extra < 0 && index >= 0; index--) {
              const cut = Math.min(picked[index].count - 1, -extra);
              picked[index].count -= cut;
              extra += cut;
            }
            // One sub-affix can hold at most 6 hits (base roll + five upgrades).
            for (let index = 0, guard = 0; extra > 0 && guard < 64; index = (index + 1) % picked.length, guard++) {
              if (picked[index].count >= 6) continue;
              picked[index].count += 1;
              extra -= 1;
            }
          }
          entry.set = set;
          entry.main = Number(mainAffix?.id) || 1;
          // The game's own recommended relics use the top step for every hit.
          entry.max = true;
          entry.subs = [0, 1, 2, 3].map(index => picked[index] ? { id: picked[index].id, count: picked[index].count } : { id: 0, count: 1 });
          applied += 1;
        }
        return { ok: applied > 0, slots: applied };
      }

      // ------------------------------------------------------------ guide build (bilibili toy archive)

      function genGuideFor(avatarId) {
        const guide = genGuide();
        if (!guide || !guide.characters) return null;
        return guide.characters[String(Number(avatarId) || 0)] || null;
      }

      function genGuideBuild(avatarId, index) {
        const entry = genGuideFor(avatarId);
        if (!entry || !Array.isArray(entry.builds) || !entry.builds.length) return null;
        const at = Math.max(0, Math.min(entry.builds.length - 1, genNum(index, 0)));
        return { entry, build: entry.builds[at], index: at, total: entry.builds.length };
      }

      function genPropLabel(prop) {
        const data = genData();
        const key = String(prop || "");
        if (!data || !key) return key;
        for (const group of Object.values(data.mainAffix || {})) {
          const hit = (group || []).find(affix => affix.p === key);
          if (hit) return hit.n;
        }
        for (const group of Object.values(data.subAffix || {})) {
          const hit = (group || []).find(affix => affix.p === key);
          if (hit) return hit.n;
        }
        return key;
      }

      function genGuideSetName(setId) {
        const data = genData();
        const info = data?.relicSets?.[setId] || data?.relicSets?.[String(setId)];
        return info?.n || `#${setId}`;
      }

      function genGuideSetsText(build) {
        const tiers = (list) => (list || []).map(tier => tier.map(genGuideSetName).join(" / ")).filter(Boolean).join(" > ");
        const parts = [];
        const outer4 = tiers(build?.outer4);
        if (outer4) parts.push(genT("外圈 4", "Outer 4") + "：" + outer4);
        for (const plan of (build?.outer22 || [])) {
          const left = (plan?.[0] || []).map(genGuideSetName).join(" / ");
          const right = (plan?.[1] || []).map(genGuideSetName).join(" / ");
          if (left || right) parts.push(genT("外圈 2+2", "Outer 2+2") + "：" + left + " + " + right);
        }
        const inner = tiers(build?.inner);
        if (inner) parts.push(genT("内圈", "Inner") + "：" + inner);
        return parts.join("；");
      }

      // Apply one guide build: recommended sets, main affixes, sub-affix priority and the first mapped light cone.
      function genApplyGuideBuild(index) {
        const avatarId = Number(genState.character.avatarId);
        const found = genGuideBuild(avatarId, index);
        if (!found) return { ok: false, slots: 0 };
        const build = found.build;
        const data = genData();
        const hasPieces = (setId, slots) => !!setId && slots.every(slot => !!genRelicPieceFor(setId, slot, 5));
        const outer = [0, 0, 0, 0];
        let outerPlan = "";
        if (Array.isArray(build.outer4)) {
          for (const tier of build.outer4) {
            const setId = (tier || []).find(id => hasPieces(id, [0, 1, 2, 3]));
            if (setId) { outer.fill(setId); outerPlan = genGuideSetName(setId); break; }
          }
        }
        if (!outerPlan && Array.isArray(build.outer22)) {
          for (const plan of build.outer22) {
            const left = (plan?.[0] || []).find(id => hasPieces(id, [0, 1]));
            const right = (plan?.[1] || []).find(id => hasPieces(id, [2, 3]));
            if (left && right) {
              outer[0] = left; outer[1] = left; outer[2] = right; outer[3] = right;
              outerPlan = `${genGuideSetName(left)} ×2 + ${genGuideSetName(right)} ×2`;
              break;
            }
          }
        }
        let innerSet = 0;
        for (const tier of (build.inner || [])) {
          const setId = (tier || []).find(id => hasPieces(id, [4, 5]));
          if (setId) { innerSet = setId; break; }
        }
        const fallbackProps = ["CriticalChanceBase", "CriticalDamageBase", "SpeedDelta", "AttackAddedRatio", "HPAddedRatio", "DefenceAddedRatio", "StatusResistanceBase"];
        const subOrder = (build.subOrder || []).slice();
        let applied = 0;
        for (let slot = 0; slot < 6; slot++) {
          const set = (slot < 4 ? outer[slot] : innerSet) || genDefaultSetForSlot(slot);
          const piece = set ? genRelicPieceFor(set, slot, 5) : null;
          if (!piece) continue;
          const entry = genCharSlot(slot);
          const mains = genMainAffixes(piece);
          const wanted = build.main?.[String(slot)] || [];
          const mainAffix = wanted.map(prop => mains.find(affix => affix.p === prop)).find(Boolean) || mains[0];
          const mainProp = mainAffix?.p || "";
          const allowed = genSubAffixes(piece);
          const level = Math.max(0, Math.min(15, genNum(entry.level, 15)));
          const maxHits = genRelicMaxHits(level);
          const picked = [];
          const addSub = (affix) => {
            if (!affix || picked.length >= 4) return;
            if (affix.p === mainProp || picked.some(item => item.id === affix.id)) return;
            picked.push({ id: Number(affix.id), count: 1 });
          };
          for (const prop of subOrder) addSub(allowed.find(affix => affix.p === prop));
          for (const prop of fallbackProps) addSub(allowed.find(affix => affix.p === prop));
          if (picked.length) {
            // Distribute the normal hit budget for the level across the chosen sub affixes, 6 hits per affix at most.
            let extra = maxHits - picked.length;
            for (let at = 0, guard = 0; extra > 0 && guard < 64; at = (at + 1) % picked.length, guard++) {
              if (picked[at].count >= 6) continue;
              picked[at].count += 1;
              extra -= 1;
            }
          }
          entry.set = set;
          entry.main = Number(mainAffix?.id) || 1;
          entry.max = true;
          entry.subs = [0, 1, 2, 3].map(at => picked[at] ? { id: picked[at].id, count: picked[at].count } : { id: 0, count: 1 });
          applied += 1;
        }
        let coneId = 0, coneS = 1, coneName = "";
        for (const cone of (build.cones || [])) {
          if (cone && Number(cone.i) > 0 && data?.lightcones?.some(item => item.id === Number(cone.i))) {
            coneId = Number(cone.i);
            coneS = Math.max(1, Math.min(5, genNum(cone.s, 1)));
            coneName = cone.n || "";
            break;
          }
        }
        if (coneId) {
          genState.character.coneId = coneId;
          genState.character.coneLevel = "80";
          genState.character.superimposition = String(coneS);
        }
        genState.character.guideIndex = found.index;
        return { ok: applied > 0 || !!coneId, slots: applied, coneId, coneName, outer: outerPlan, inner: innerSet ? genGuideSetName(innerSet) : "" };
      }

      function genCharConfig() {
        const c = genState.character;
        const math = genMath();
        const charData = genCharData();
        const level = Math.max(1, Math.min(80, genNum(c.level, 80)));
        const promotion = math ? math.requiredPromotion(level) : 6;
        const avatarData = charData?.avatars?.[Number(c.avatarId)];
        const nodes = avatarData?.nodes || [];
        const talent = Math.max(0, Math.min(10, genNum(c.talent, 10)));
        const choices = Object.fromEntries(nodes.map(node => [node.id, talent]));
        const traces = math ? math.fitTraces(nodes, choices, level, promotion) : choices;
        const relics = [0, 1, 2, 3, 4, 5].map(slot => {
          const entry = genState.character.relics[slot];
          if (!entry || !entry.set) return null;
          const piece = genRelicPieceFor(entry.set, slot, 5);
          if (!piece) return null;
          const subList = genSubAffixes(piece);
          const subs = genCharSlotSubs(entry, piece).map(sub => {
            const affix = subList.find(item => item.id === sub.id);
            return { id: sub.id, count: sub.count, step: entry.max ? (affix?.sn ?? 2) : 0 };
          });
          return {
            relicId: piece.id,
            level: Math.max(0, Math.min(15, genNum(entry.level, 15))),
            mainId: Number(entry.main) || 0,
            max: !!entry.max,
            subs
          };
        });
        return {
          avatarId: Number(c.avatarId) || 0,
          level,
          promotion,
          rank: Math.max(0, Math.min(6, genNum(c.rank, 0))),
          fated: false,
          traces,
          coneId: Number(c.coneId) || 0,
          coneLevel: Math.max(1, Math.min(80, genNum(c.coneLevel, 80))),
          superimposition: Math.max(1, Math.min(5, genNum(c.superimposition, 1))),
          mode: "new",
          relics
        };
      }

      function genCharCommands(config) {
        const c = genState.character;
        const list = [];
        const avatarId = config.avatarId;
        if (!avatarId) return list;
        const data = genData();
        list.push(`/avatar level ${avatarId} ${config.level}`);
        list.push(`/avatar rank ${avatarId} ${config.rank}`);
        list.push(`/avatar talent ${avatarId} ${Math.max(0, Math.min(10, genNum(c.talent, 10)))}`);
        if (genNum(c.pathId, 0) > 0) list.push(`/avatar path ${avatarId} ${genNum(c.pathId, 0)}`);
        if (config.coneId) list.push(`/give ${config.coneId} l${config.coneLevel} r${config.superimposition} x1`);
        for (const relic of config.relics) {
          if (!relic) continue;
          const piece = data.relics.find(item => item.id === relic.relicId);
          if (piece) list.push(genRelicCommand(piece, relic.mainId, relic.subs, relic.level, 1, relic.max));
        }
        return list;
      }

      function genCharPreview(config) {
        const math = genMath();
        const data = genData();
        const panel = genCharData();
        if (!math || !data || !panel) return null;
        try {
          return math.calculate(config, data, panel);
        } catch {
          return null;
        }
      }

      function genFormatPanel(row) {
        const math = genMath();
        if (math?.formatPanelValue) {
          try {
            return math.formatPanelValue(row);
          } catch {
            // 回退到本地格式
          }
        }
        const values = row.values || [0, 0];
        const value = values.length > 1 ? values[1] : values[0];
        return row.percent ? `${(Number(value) * 100).toFixed(1)}%` : String(Math.round(Number(value) * 10) / 10);
      }

      function genSnapshotConfig() {
        const c = genState.character;
        return {
          avatarId: Number(c.avatarId) || 0,
          level: genNum(c.level, 80),
          rank: genNum(c.rank, 0),
          talent: genNum(c.talent, 10),
          pathId: genNum(c.pathId, 0),
          coneId: Number(c.coneId) || 0,
          coneLevel: genNum(c.coneLevel, 80),
          superimposition: genNum(c.superimposition, 1),
          relics: [0, 1, 2, 3, 4, 5].map(slot => {
            const entry = genState.character.relics[slot];
            if (!entry || !entry.set) return null;
            return {
              set: Number(entry.set),
              main: Number(entry.main) || 0,
              level: genNum(entry.level, 15),
              max: !!entry.max,
              subs: entry.subs ? entry.subs.map(sub => ({ id: Number(sub.id), count: Math.max(0, genNum(sub.count, 1)) })) : null
            };
          })
        };
      }

      function genApplySnapshot(config) {
        if (!config) return;
        const c = genState.character;
        c.avatarId = Number(config.avatarId) || c.avatarId;
        c.level = String(config.level ?? 80);
        c.rank = String(config.rank ?? 0);
        c.talent = String(config.talent ?? 10);
        c.pathId = String(config.pathId ?? "");
        c.coneId = Number(config.coneId) || 0;
        c.coneLevel = String(config.coneLevel ?? 80);
        c.superimposition = String(config.superimposition ?? 1);
        c.relics = [0, 1, 2, 3, 4, 5].map(slot => {
          const entry = Array.isArray(config.relics) ? config.relics[slot] : null;
          if (!entry || !entry.set) return null;
          return {
            set: Number(entry.set),
            main: Number(entry.main) || 0,
            level: String(entry.level ?? 15),
            max: !!entry.max,
            subs: Array.isArray(entry.subs) ? entry.subs.map(sub => ({ id: Number(sub.id), count: Math.max(0, genNum(sub.count, 1)) })) : null
          };
        });
      }

      function genSnapshotCommands(snap) {
        if (!snap || !snap.avatarId) return [];
        const data = genData();
        const list = [
          `/avatar level ${snap.avatarId} ${snap.level}`,
          `/avatar rank ${snap.avatarId} ${snap.rank}`,
          `/avatar talent ${snap.avatarId} ${snap.talent}`
        ];
        if (genNum(snap.pathId, 0) > 0) list.push(`/avatar path ${snap.avatarId} ${genNum(snap.pathId, 0)}`);
        if (snap.coneId) list.push(`/give ${snap.coneId} l${snap.coneLevel} r${snap.superimposition} x1`);
        (snap.relics || []).forEach((entry, slot) => {
          if (!entry) return;
          const piece = genRelicPieceFor(entry.set, slot, 5);
          if (piece) list.push(genRelicCommand(piece, entry.main, entry.subs, entry.level, 1, entry.max));
        });
        return list;
      }

      // ------------------------------------------------------------ exec & log

      function genPushLog(at, command, output, ok) {
        genState.log.unshift({ at, command, output: String(output || ""), ok });
        if (genState.log.length > 40) genState.log.length = 40;
      }

      function genLogHtml() {
        if (!genState.log.length) return `<div class="gen-log-empty">${genT("暂无输出", "No output yet")}</div>`;
        return genState.log.map(entry => `<div class="gen-log-item ${entry.ok ? "ok" : "bad"}"><div class="gen-log-cmd"><span class="gen-log-at">${escapeHtml(entry.at)}</span><code>${escapeHtml(entry.command)}</code></div><pre class="gen-log-out">${escapeHtml(entry.output || "(no output)")}</pre></div>`).join("");
      }

      function genRenderLog() {
        const el = genState.root && genState.root.querySelector("#gen-log");
        if (el) el.innerHTML = genLogHtml();
      }

      async function genExec(command) {
        const lines = (Array.isArray(command) ? command : String(command || "").split("\n"))
          .map(line => String(line).replace(/^\/+/, "").trim())
          .filter(Boolean);
        if (!lines.length) {
          toast(genT("没有可执行的命令", "No command to run"), "bad");
          return;
        }
        for (const line of lines) {
          const at = new Date().toLocaleTimeString(state.lang, { hour12: false });
          try {
            const data = await api("/admin/api/commands", { method: "POST", body: { command: line, target_uid: genTargetUid() } });
            genPushLog(at, "/" + line, data?.output || "", true);
          } catch (error) {
            genPushLog(at, "/" + line, errorMessage(error), false);
            break;
          }
        }
        genRenderLog();
      }

      // ------------------------------------------------------------ shell

      function genRender() {
        const root = genState.root;
        if (!root) return;
        if (!genState.loaded) {
          const error = genState.loadError;
          root.innerHTML = String(html`<div class="gen-shell">
            <div class="gen-section">
              ${error
                ? html`<div class="gen-error">${genT("数据集加载失败：", "Failed to load datasets: ")}${error}</div>
                       <button class="btn" data-gen-action="reload-data">${genT("重试", "Retry")}</button>`
                : html`<div class="empty loading">${genT("正在加载生成器数据集…", "Loading generator datasets…")}</div>`}
            </div>
          </div>`);
          return;
        }
        genBind(root);
        const tab = GEN_TABS.some(item => item.id === genState.tab) ? genState.tab : "common";
        genState.tab = tab;
        if (tab === "relic") genEnsureRelicPiece();
        if (tab === "character") {
          for (let slot = 0; slot < 6; slot++) genCharSlot(slot);
        }
        let body = "";
        switch (tab) {
          case "commands": body = genTabCommands(); break;
          case "relic": body = genTabRelic(); break;
          case "character": body = genTabCharacter(); break;
          case "records": body = genTabRecords(); break;
          case "lookup": body = genTabLookup(); break;
          case "world": body = genTabWorld(); break;
          case "account": body = genTabAccount(); break;
          case "gameplay": body = genTabGameplay(); break;
          case "gm": body = genTabGm(); break;
          default: body = genTabCommon(); break;
        }
        root.innerHTML = String(html`
          <div class="gen-shell">
            <div class="gen-tabs">
              ${GEN_TABS.map(item => html`<button class="gen-tab ${item.id === tab ? "active" : ""}" data-gen-tab="${item.id}">${genT(item.label[0], item.label[1])}</button>`)}
            </div>
            <div class="gen-bar">
              <label class="gen-bar-label">${genT("目标 UID", "Target UID")}</label>
              <input class="input gen-uid" data-gen="target" value="${genState.target}" placeholder="${genT("留空 = 0", "empty = 0")}">
              <span class="gen-bar-hint">${genT("所有生成命令都以此 UID 为目标执行", "Every generated command runs against this UID")}</span>
            </div>
            <div class="gen-body">${raw(body)}</div>
            <div class="gen-log-wrap">
              <div class="gen-log-head">
                <span>${genT("执行输出", "Output")}</span>
                <button class="btn btn-ghost btn-sm" data-gen-action="clear-log">${genT("清空", "Clear")}</button>
              </div>
              <div id="gen-log" class="gen-log">${raw(genLogHtml())}</div>
            </div>
          </div>`);
        genRenderLog();
      }

      function genBind(root) {
        if (root.__genBound) return;
        root.__genBound = true;
        root.addEventListener("click", event => {
          const tabEl = event.target.closest("[data-gen-tab]");
          if (tabEl) {
            genSyncDom();
            genState.tab = tabEl.dataset.genTab;
            genRender();
            return;
          }
          const actionEl = event.target.closest("[data-gen-action]");
          if (!actionEl) return;
          genSyncDom();
          genAction(actionEl.dataset.genAction, actionEl.dataset, actionEl);
        });
        root.addEventListener("change", event => {
          if (!event.target.closest("[data-gen]")) return;
          if (event.target.dataset.gen === "world.plane") genState.world.entry = "";
          genSyncDom();
          const subMatch = /^character\.relics\.(\d+)\.subs\.(\d+)\.id$/.exec(event.target.dataset.gen || "");
          if (subMatch) {
            const slot = genNum(subMatch[1], -1);
            const index = genNum(subMatch[2], -1);
            const entry = slot >= 0 && slot <= 5 ? genCharSlot(slot) : null;
            const picked = entry ? Number(entry.subs[index]?.id) || 0 : 0;
            if (entry && picked) {
              entry.subs.forEach((sub, i) => { if (i !== index && Number(sub.id) === picked) sub.id = 0; });
            }
          }
          if (event.target.dataset.genRerender === "1" || event.target.tagName === "SELECT") genRender();
        });
        root.addEventListener("input", event => {
          if (!event.target.closest("[data-gen]")) return;
          genSyncDom();
        });
      }

      // ------------------------------------------------------------ tab: common

      function genCommonItemCommand() {
        const itemId = genNum(genState.common.itemId, 0);
        if (!itemId) return "";
        const parts = ["/give", String(itemId)];
        const amount = Math.max(1, genNum(genState.common.amount, 1));
        const level = genNum(genState.common.level, 0);
        const rank = genNum(genState.common.rank, 0);
        if (amount > 1) parts.push(`x${amount}`);
        if (level > 0) parts.push(`l${level}`);
        if (rank > 0) parts.push(`r${rank}`);
        return parts.join(" ");
      }

      function genTabCommon() {
        const data = genData();
        const items = GEN_RESOURCES.map(name => data.items.find(item => item.n === name)).filter(Boolean);
        const amount = Math.max(1, genNum(genState.common.amount, 1));
        return String(html`
          <div class="gen-section">
            <h3>${genT("资源发放", "Resources")}</h3>
            <div class="gen-row">
              <label>${genT("数量", "Amount")}</label>
              <input class="input gen-num" type="number" min="1" data-gen="common.amount" data-gen-type="num" data-gen-rerender="1" value="${genState.common.amount}">
              <span class="gen-hint">${genT("点击资源即执行 /give <ID> x<数量>", "Click a resource to run /give <ID> x<amount>")}</span>
            </div>
            <div class="gen-chip-grid">
              ${items.map(item => html`
                <div class="gen-res">
                  <div class="gen-res-name">${item.n}<span class="gen-res-id">#${item.id}</span></div>
                  <div class="gen-res-actions">
                    <button class="btn btn-ghost btn-sm" data-gen-action="common-give" data-gen-id="${item.id}">${genT("发放", "Give")}</button>
                    <button class="btn btn-ghost btn-sm" data-gen-action="copy" data-gen-copy="/give ${item.id} x${amount}">${genT("复制", "Copy")}</button>
                  </div>
                </div>`)}
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("任意物品", "Any item")}</h3>
            <div class="gen-row gen-row-wrap">
              <label>${genT("物品 ID", "Item ID")}</label>
              <input class="input gen-num" data-gen="common.itemId" data-gen-type="num" data-gen-rerender="1" value="${genState.common.itemId}">
              <label>${genT("等级", "Level")}</label>
              <input class="input gen-num" type="number" min="1" data-gen="common.level" data-gen-type="num" data-gen-rerender="1" value="${genState.common.level}" placeholder="-">
              <label>${genT("叠影 / 星魂", "Rank")}</label>
              <input class="input gen-num" type="number" min="1" data-gen="common.rank" data-gen-type="num" data-gen-rerender="1" value="${genState.common.rank}" placeholder="-">
              <button class="btn btn-ghost btn-sm" data-gen-action="common-item-copy">${genT("复制", "Copy")}</button>
              <button class="btn btn-sm" data-gen-action="common-item-exec">${genT("执行", "Run")}</button>
            </div>
            <pre class="gen-code">${genCommonItemCommand() || genT("（无）", "(none)")}</pre>
          </div>
          <div class="gen-section">
            <h3>${genT("一键获取", "Give all")}</h3>
            <div class="gen-cmd-grid">
              ${GEN_GIVEALL.map(entry => html`
                <div class="gen-cmd-card">
                  <div class="gen-cmd-head"><code>${entry.cmd}</code></div>
                  <div class="gen-cmd-desc">${entry.zh}</div>
                  <div class="gen-cmd-actions">
                    <button class="btn btn-ghost btn-sm" data-gen-action="copy" data-gen-copy="${entry.cmd}">${genT("复制", "Copy")}</button>
                    <button class="btn btn-sm" data-gen-action="exec" data-gen-exec="${entry.cmd}">${genT("执行", "Run")}</button>
                  </div>
                </div>`)}
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("预设快捷指令", "Presets")}</h3>
            <div class="gen-cmd-grid">
              ${GEN_PRESETS.map(entry => html`
                <div class="gen-cmd-card">
                  <div class="gen-cmd-head"><code>${entry.cmd}</code></div>
                  <div class="gen-cmd-desc">${entry.zh}</div>
                  <div class="gen-cmd-actions">
                    <button class="btn btn-ghost btn-sm" data-gen-action="copy" data-gen-copy="${entry.cmd}">${genT("复制", "Copy")}</button>
                    <button class="btn btn-sm" data-gen-action="common-preset" data-gen-value="${entry.cmd}">${genT("执行", "Run")}</button>
                  </div>
                </div>`)}
            </div>
          </div>`);
      }

      // ------------------------------------------------------------ tab: commands

      function genTabCommands() {
        const cat = genCat();
        const commands = cat?.commands || [];
        const filter = String(genState.commandFilter || "").trim().toLowerCase();
        const list = commands.filter(item => {
          if (!filter) return true;
          return `${item.name} ${item.usage || ""} ${item.description || ""}`.toLowerCase().includes(filter);
        });
        return String(html`
          <div class="gen-section">
            <h3>${genT("本服命令目录", "Command catalog")} <span class="gen-hint">${list.length} / ${commands.length}</span></h3>
            <div class="gen-row">
              <input class="input gen-wide" data-gen="commandFilter" data-gen-rerender="1" value="${genState.commandFilter}" placeholder="${genT("搜索命令 / 用法 / 描述", "Search name, usage, description")}">
            </div>
            <div class="gen-cmd-grid">
              ${list.map(item => html`
                <div class="gen-cmd-card">
                  <div class="gen-cmd-head"><code>/${item.name}</code><span class="gen-cmd-usage">${item.usage || ""}</span></div>
                  <div class="gen-cmd-desc">${item.description || ""}</div>
                  <div class="gen-cmd-actions">
                    <button class="btn btn-ghost btn-sm" data-gen-action="copy" data-gen-copy="/${item.name}">${genT("复制前缀", "Copy prefix")}</button>
                    <button class="btn btn-ghost btn-sm" data-gen-action="cmd-fill" data-gen-value="/${item.name} ">${genT("填入控制台", "To console")}</button>
                  </div>
                </div>`)}
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("快速执行", "Quick run")}</h3>
            <div class="gen-row">
              <input class="input gen-wide" data-gen="commandInput" value="${genState.commandInput}" placeholder="/give 1 x100">
              <button class="btn btn-sm" data-gen-action="run-input">${genT("执行", "Run")}</button>
            </div>
          </div>`);
      }

      // ------------------------------------------------------------ tab: relic

      function genTabRelic() {
        const data = genData();
        const relic = genState.relic;
        genEnsureRelicPiece();
        const piece = genRelicPieceFor(relic.set, relic.slot, relic.rarity);
        const mains = genMainAffixes(piece);
        const subs = genSubAffixes(piece);
        const level = Math.max(0, Math.min(15, genNum(relic.level, 15)));
        const count = Math.max(1, genNum(relic.count, 1));
        const command = genRelicCommand(piece, relic.main, relic.subs, level, count, relic.max);
        const maxHits = genRelicMaxHits(level);
        const setIds = Object.keys(data.relicSets || {}).map(Number).sort((a, b) => a - b);
        const setOptions = setIds.map(setId => {
          const info = data.relicSets[setId] || data.relicSets[String(setId)] || {};
          return { id: setId, name: info.n || String(setId), planar: !!info.planar };
        });
        const currentSet = setOptions.find(item => item.id === Number(relic.set)) || setOptions[0];
        const slotList = currentSet?.planar ? [4, 5] : [0, 1, 2, 3];
        const mainAffix = mains.find(affix => affix.id === Number(relic.main)) || mains[0];
        const preview = [];
        if (mainAffix) preview.push(`${mainAffix.n} ${genFormatStat(mainAffix.p, genAffixMainValue(mainAffix, level))}`);
        for (const sub of relic.subs) {
          const affix = subs.find(item => item.id === Number(sub.id));
          if (affix) preview.push(`${affix.n} ${genFormatStat(affix.p, genAffixSubValue(affix, sub.count))}`);
        }
        const totalHits = relic.subs.reduce((sum, sub) => sum + Math.max(0, genNum(sub.count, 1)), 0);
        return String(html`
          <div class="gen-section">
            <h3>${genT("遗器生成器", "Relic generator")}</h3>
            <div class="gen-row gen-row-wrap">
              <label>${genT("套装", "Set")}</label>
              <select class="input gen-select-wide" data-gen="relic.set" data-gen-type="int" data-gen-rerender="1">
                <optgroup label="${genT("隧洞遗器", "Cavern")}">
                  ${setOptions.filter(item => !item.planar).map(item => option(item.id, `${item.name} (${item.id})`, relic.set))}
                </optgroup>
                <optgroup label="${genT("位面饰品", "Planar")}">
                  ${setOptions.filter(item => item.planar).map(item => option(item.id, `${item.name} (${item.id})`, relic.set))}
                </optgroup>
              </select>
              <label>${genT("部位", "Slot")}</label>
              <select class="input" data-gen="relic.slot" data-gen-type="int" data-gen-rerender="1">
                ${slotList.map(slot => option(slot, genT(GEN_SLOTS[slot], GEN_SLOTS_EN[slot]), relic.slot))}
              </select>
              <label>${genT("稀有度", "Rarity")}</label>
              <select class="input" data-gen="relic.rarity" data-gen-type="int" data-gen-rerender="1">
                ${[5, 4, 3, 2].map(rarity => option(rarity, `${rarity}★`, relic.rarity))}
              </select>
              <label>${genT("等级", "Level")}</label>
              <input class="input gen-num" type="number" min="0" max="15" data-gen="relic.level" data-gen-type="num" data-gen-rerender="1" value="${relic.level}">
              <label>${genT("数量", "Count")}</label>
              <input class="input gen-num" type="number" min="1" data-gen="relic.count" data-gen-type="num" data-gen-rerender="1" value="${relic.count}">
            </div>
            <div class="gen-row gen-row-wrap">
              <label>${genT("主词条", "Main affix")}</label>
              <select class="input" data-gen="relic.main" data-gen-type="int" data-gen-rerender="1">
                ${mains.map(affix => option(affix.id, `${affix.n} (${affix.id})`, relic.main))}
              </select>
              <span class="gen-hint">${piece ? `${genT("遗器 ID", "Relic ID")} ${piece.id} · ${genT("主词条组", "main group")} ${piece.m} · ${genT("副词条组", "sub group")} ${piece.sub}` : genT("当前组合无遗器", "No relic for this set/slot")}</span>
            </div>
            <div class="gen-sub-head">
              <span>${genT("副词条", "Sub affixes")} <span class="gen-hint">${genT("总命中", "total hits")} ${totalHits} / ${maxHits}</span></span>
              <span class="gen-sub-actions">
                ${GEN_SUB_PRESETS.map(preset => html`<button class="btn btn-ghost btn-sm" data-gen-action="relic-preset" data-gen-value="${preset.id}">${preset.zh}</button>`)}
                <button class="btn btn-ghost btn-sm" data-gen-action="relic-add-sub">${genT("添加副词条", "Add sub")}</button>
              </span>
            </div>
            <div class="gen-sub-grid">
              ${relic.subs.map((sub, index) => html`
                <div class="gen-sub-row">
                  <select class="input" data-gen="relic.subs.${index}.id" data-gen-type="int">
                    ${subs.map(affix => option(affix.id, `${affix.n} (${affix.id})`, sub.id))}
                  </select>
                  <input class="input gen-num" type="number" min="0" max="99" data-gen="relic.subs.${index}.count" data-gen-type="num" data-gen-rerender="1" value="${sub.count}">
                  <button class="btn btn-ghost btn-sm" data-gen-action="relic-remove-sub" data-gen-index="${index}">×</button>
                </div>`)}
            </div>
            <div class="gen-row gen-row-wrap">
              <button class="btn btn-ghost btn-sm" data-gen-action="relic-copy">${genT("复制命令", "Copy command")}</button>
              <button class="btn btn-sm" data-gen-action="relic-exec">${genT("执行", "Run")}</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="relic-set-copy">${genT("复制全套", "Copy full set")}</button>
              <button class="btn btn-sm" data-gen-action="relic-set-exec">${genT("执行全套", "Run full set")}</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="relic-to-char">${genT("套用到角色页", "Apply to character")}</button>
            </div>
            <pre class="gen-code">${command || genT("（无）", "(none)")}</pre>
            <div class="gen-preview">${preview.length ? preview.join(" · ") : genT("无预览", "No preview")}</div>
            <div class="gen-hint">${genT("说明：/relic 第 2 个参数是本服主词条 ID；副词条写作 ID:强化次数（0 = 基础值 / 未强化，1 = 强化 1 次，依此类推）。这里填的是命中次数：1 = 基础值（生成 0），2 = 强化 1 次（生成 1），也可直接填 0。总命中 = 4 + 等级/3（+15 为 9），未指定的强化由服务器随机分配；「全部满档」让每次强化都取最高档。", "Note: the 2nd /relic arg is the server main-affix id; sub affixes use ID:upgrade-count (0 = base roll / no upgrade, 1 = one upgrade, and so on). The fields here are hit counts: 1 = base roll (emits 0), 2 = one upgrade (emits 1), and 0 is accepted too. Total hits = 4 + level/3 (9 at +15); unassigned upgrades are rolled at random, and \"Max all\" makes every upgrade take the highest step.")}</div>
          </div>
          <div class="gen-section">
            <h3>${genT("最近复制", "Recent copies")}</h3>
            <div class="gen-history">
              ${(relic.history || []).length
                ? relic.history.map(item => html`
                  <div class="gen-history-row"><code>${item}</code><button class="btn btn-ghost btn-sm" data-gen-action="copy" data-gen-copy="${item}">${genT("复制", "Copy")}</button></div>`)
                : html`<div class="gen-hint">${genT("暂无记录", "No history")}</div>`}
            </div>
          </div>`);
      }

      // ------------------------------------------------------------ tab: character

      function genTabCharacter() {
        const data = genData();
        const c = genState.character;
        const avatarList = data.avatars;
        const avatar = avatarList.find(item => item.id === Number(c.avatarId)) || avatarList[0];
        const coneList = data.lightcones;
        for (let slot = 0; slot < 6; slot++) genCharSlot(slot);
        const config = genCharConfig();
        const commands = genCharCommands(config);
        const preview = genCharPreview(config);
        const guide = genGuideFor(Number(c.avatarId));
        const guideBuilds = guide?.builds || [];
        const guideAt = guideBuilds.length ? Math.max(0, Math.min(guideBuilds.length - 1, genNum(c.guideIndex, 0))) : 0;
        const guideBuild = guideBuilds[guideAt] || null;
        const guideTeams = (guide?.teams || []).filter(team => (team.members || []).some(member => member.a === Number(c.avatarId)));
        const slotBlocks = [0, 1, 2, 3, 4, 5].map(slot => {
          const entry = genCharSlot(slot);
          const piece = genRelicPieceFor(entry.set, slot, 5);
          const mains = genMainAffixes(piece);
          const sets = genSetsForSlot(slot);
          const subs = genCharSlotSubs(entry, piece);
          const subList = genSubAffixes(piece);
          const hits = subs.reduce((sum, sub) => sum + sub.count, 0);
          const maxHits = genRelicMaxHits(entry.level);
          const subRows = [0, 1, 2, 3].map(index => {
            const sub = entry.subs[index] || { id: 0, count: 1 };
            const selected = subList.some(affix => affix.id === Number(sub.id)) ? Number(sub.id) : 0;
            return html`
              <div class="gen-sub-row">
                <select class="input" data-gen="character.relics.${slot}.subs.${index}.id" data-gen-type="int">
                  <option value="0"${selected === 0 ? " selected" : ""}>${genT("— 未选择 —", "— none —")}</option>
                  ${subList.map(affix => option(affix.id, `${affix.n} (${affix.id})`, selected))}
                </select>
                <input class="input gen-num" type="number" min="0" max="99" data-gen="character.relics.${slot}.subs.${index}.count" data-gen-type="num" data-gen-rerender="1" value="${sub.count}">
              </div>`;
          });
          return html`
            <div class="gen-relic-slot">
              <div class="gen-slot-head"><strong>${genT(GEN_SLOTS[slot], GEN_SLOTS_EN[slot])}</strong><span class="gen-hint">${piece ? `#${piece.id}` : ""}</span></div>
              <select class="input" data-gen="character.relics.${slot}.set" data-gen-type="int" data-gen-rerender="1">
                ${sets.map(item => option(item.id, `${item.name} (${item.id})`, entry.set))}
              </select>
              <div class="gen-row gen-row-tight">
                <select class="input" data-gen="character.relics.${slot}.main" data-gen-type="int" data-gen-rerender="1">
                  ${mains.map(affix => option(affix.id, `${affix.n} (${affix.id})`, entry.main))}
                </select>
                <input class="input gen-num" type="number" min="0" max="15" data-gen="character.relics.${slot}.level" data-gen-type="num" data-gen-rerender="1" value="${entry.level}">
              </div>
              <div class="gen-sub-head">
                <span>${genT("副词条", "Subs")} <span class="gen-hint">${genT("命中", "hits")} ${hits} / ${maxHits}${entry.max ? ` · -max` : ""}</span></span>
                <span class="gen-sub-actions">
                  ${GEN_SUB_PRESETS.map(preset => html`<button class="btn btn-ghost btn-sm" data-gen-action="char-slot-preset" data-gen-index="${slot}" data-gen-value="${preset.id}">${preset.zh}</button>`)}
                  <button class="btn btn-ghost btn-sm" data-gen-action="char-slot-sync" data-gen-index="${slot}">${genT("用遗器页", "Use relic tab")}</button>
                </span>
              </div>
              <div class="gen-sub-grid">${subRows}</div>
            </div>`;
        });
        const previewHtml = preview
          ? html`
            <div class="gen-stats">
              <div class="gen-stats-col">
                <h4>${genT("基础属性", "Basic")}</h4>
                ${(preview.basic || []).map(row => html`<div class="gen-stat-row"><span>${row.label}</span><strong>${genFormatPanel(row)}</strong></div>`)}
              </div>
              <div class="gen-stats-col">
                <h4>${genT("进阶属性", "Advanced")}</h4>
                ${(preview.advanced || []).map(row => html`<div class="gen-stat-row"><span>${row.label}</span><strong>${genFormatPanel(row)}</strong></div>`)}
              </div>
            </div>
            ${(preview.sets || []).length
              ? html`<div class="gen-hint">${preview.sets.map(set => `${(data.relicSets[set.id] || data.relicSets[String(set.id)])?.n || set.id} ×${set.count}`).join(" · ")}</div>`
              : ""}
            ${(preview.notes || []).length ? html`<div class="gen-hint">${preview.notes.join("；")}</div>` : ""}`
          : html`<div class="gen-hint">${genT("暂无面板预览", "No preview")}</div>`;
        return String(html`
          <div class="gen-section">
            <h3>${genT("角色配置", "Character")}</h3>
            <div class="gen-row gen-row-wrap">
              <label>${genT("角色", "Avatar")}</label>
              <select class="input gen-select-wide" data-gen="character.avatarId" data-gen-type="int" data-gen-rerender="1">
                ${avatarList.map(item => option(item.id, `${item.n} (${item.id})`, c.avatarId))}
              </select>
              <img class="gen-avatar-icon" src="${genIconUrl("avatar", avatar?.id || 0)}" alt="">
              <label>${genT("等级", "Level")}</label>
              <input class="input gen-num" type="number" min="1" max="80" data-gen="character.level" data-gen-type="num" data-gen-rerender="1" value="${c.level}">
              <label>${genT("星魂", "Eidolon")}</label>
              <input class="input gen-num" type="number" min="0" max="6" data-gen="character.rank" data-gen-type="num" data-gen-rerender="1" value="${c.rank}">
              <label>${genT("行迹", "Traces")}</label>
              <input class="input gen-num" type="number" min="0" max="10" data-gen="character.talent" data-gen-type="num" data-gen-rerender="1" value="${c.talent}">
              <label>${genT("命途 ID", "Path ID")}</label>
              <input class="input gen-num" data-gen="character.pathId" data-gen-type="num" value="${c.pathId}" placeholder="-">
            </div>
            <div class="gen-row gen-row-wrap">
              <label>${genT("光锥", "Light cone")}</label>
              <select class="input gen-select-wide" data-gen="character.coneId" data-gen-type="int" data-gen-rerender="1">
                ${option(0, genT("无", "None"), c.coneId)}
                ${coneList.map(item => option(item.id, `${item.n} (${item.id})`, c.coneId))}
              </select>
              <label>${genT("光锥等级", "LC level")}</label>
              <input class="input gen-num" type="number" min="1" max="80" data-gen="character.coneLevel" data-gen-type="num" data-gen-rerender="1" value="${c.coneLevel}">
              <label>${genT("叠影", "Superimposition")}</label>
              <input class="input gen-num" type="number" min="1" max="5" data-gen="character.superimposition" data-gen-type="num" data-gen-rerender="1" value="${c.superimposition}">
              <button class="btn btn-sm" data-gen-action="char-apply-recommend">${genT("按官方推荐配置", "Apply official recommendation")}</button>
              <button class="btn btn-sm" data-gen-action="char-apply-guide">${genT("按攻略推荐配置", "Apply guide build")}</button>
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("攻略推荐", "Guide build")}</h3>
            ${guideBuild
              ? html`
                <div class="gen-row gen-row-wrap">
                  <label>${genT("方案", "Build")}</label>
                  ${guideBuilds.length > 1
                    ? html`<select class="input gen-select-wide" data-gen="character.guideIndex" data-gen-type="int" data-gen-rerender="1">
                        ${guideBuilds.map((item, index) => option(index, `${item.n}${item.v ? ` (${item.v})` : ""}`, guideAt))}
                      </select>`
                    : html`<span>${guideBuild.n}${guideBuild.v ? ` (${guideBuild.v})` : ""}</span>`}
                  <span class="gen-hint">${guide?.src || ""}${(guide?.versions || []).length ? ` · ${guide.versions.join(" / ")}` : ""}</span>
                </div>
                ${genGuideSetsText(guideBuild) ? html`<div class="gen-hint">${genT("套装", "Sets")}：${genGuideSetsText(guideBuild)}</div>` : ""}
                ${guideBuild.main && Object.keys(guideBuild.main).length
                  ? html`<div class="gen-hint">${genT("主词条", "Main stats")}：${[2, 3, 4, 5].filter(slot => (guideBuild.main[String(slot)] || []).length).map(slot => `${genT(GEN_SLOTS[slot], GEN_SLOTS_EN[slot])} ${guideBuild.main[String(slot)].map(genPropLabel).join(" > ")}`).join(" · ")}</div>`
                  : ""}
                ${(guideBuild.subOrder || []).length
                  ? html`<div class="gen-hint">${genT("副词条", "Sub stats")}：${guideBuild.subOrder.map(prop => {
                      const weight = (guideBuild.subWeights || []).find(item => item.p === prop);
                      return genPropLabel(prop) + (weight ? ` ${weight.w}` : "");
                    }).join(" > ")}</div>`
                  : ""}
                ${(guideBuild.panel || []).length
                  ? html`<div class="gen-hint">${genT("毕业面板", "Target panel")}：${guideBuild.panel.map(item => `${genPropLabel(item.p)} ${item.v}`).join(" · ")}</div>`
                  : ""}
                ${(guideBuild.cones || []).length
                  ? html`<div class="gen-hint">${genT("光锥", "Light cones")}：${guideBuild.cones.map(cone => `${cone.n}${cone.s > 1 ? ` (${genT("叠影", "S")}${cone.s})` : ""}${cone.i ? "" : genT("（未收录）", " (not in data)")}`).join(" > ")}</div>`
                  : ""}
                ${guideTeams.length
                  ? html`<div class="gen-hint">${genT("配队", "Teams")}：${guideTeams.slice(0, 4).map(team => `${team.t ? `[${team.t}] ` : ""}${team.n}（${(team.members || []).map(member => member.n).join(" / ")}）`).join("；")}</div>`
                  : ""}`
              : html`<div class="gen-hint">${genGuide() ? genT("该角色没有攻略推荐数据", "No guide build for this avatar") : genT("攻略数据未加载", "Guide data not loaded")}</div>`}
          </div>
          <div class="gen-section">
            <h3>${genT("遗器（6 件）", "Relics (6 pieces)")}</h3>
            <div class="gen-relic-grid">${slotBlocks}</div>
          </div>
          <div class="gen-section">
            <h3>${genT("战斗外面板", "Out-of-combat stats")}</h3>
            ${previewHtml}
          </div>
          <div class="gen-section">
            <h3>${genT("生成命令", "Commands")} <span class="gen-hint">${commands.length}</span></h3>
            <pre class="gen-code">${commands.join("\n") || genT("（无）", "(none)")}</pre>
            <div class="gen-row gen-row-wrap">
              <button class="btn btn-ghost btn-sm" data-gen-action="char-copy-all">${genT("复制全部", "Copy all")}</button>
              <button class="btn btn-sm" data-gen-action="char-exec-all">${genT("执行全部", "Run all")}</button>
              <input class="input gen-name" data-gen="character.recordName" value="${c.recordName}" placeholder="${genT("配置名称", "Record name")}">
              <button class="btn btn-ghost btn-sm" data-gen-action="char-save">${genT("保存记录", "Save record")}</button>
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("导入配置", "Import")}</h3>
            <div class="gen-hint">${genT("粘贴 Mihomo / Enka / HSR-Scanner / Fribbels / 米游社 JSON，解析后选择角色填入。", "Paste Mihomo / Enka / HSR-Scanner / Fribbels / Miyoushe JSON, parse, then pick a character.")}</div>
            <textarea class="input gen-textarea" rows="4" data-gen="character.importText" placeholder="{ ... }">${c.importText}</textarea>
            <div class="gen-row">
              <button class="btn btn-ghost btn-sm" data-gen-action="char-import-parse">${genT("解析", "Parse")}</button>
            </div>
            ${c.importError ? html`<div class="gen-error">${c.importError}</div>` : ""}
            ${(c.importItems || []).length
              ? html`<div class="gen-import-list">
                  ${c.importItems.map((item, index) => html`
                    <div class="gen-import-row">
                      <span>${item.roleName || item.avatarId} · Lv.${item.config?.level ?? "?"} · ${item.coneName || "-"}${item.sourceLabel ? ` · ${item.sourceLabel}` : ""}</span>
                      <button class="btn btn-ghost btn-sm" data-gen-action="char-import-apply" data-gen-index="${index}">${genT("填入", "Apply")}</button>
                    </div>`)}
                </div>`
              : ""}
          </div>`);
      }

      // ------------------------------------------------------------ tab: records

      function genTabRecords() {
        const data = genData();
        const list = genState.records || [];
        return String(html`
          <div class="gen-section">
            <h3>${genT("配置记录", "Saved records")} <span class="gen-hint">${list.length}</span></h3>
            ${list.length
              ? html`<div class="gen-record-grid">
                  ${list.map(record => {
                    const config = record.config || {};
                    const avatar = data.avatars.find(item => item.id === Number(config.avatarId));
                    const commands = genSnapshotCommands(config);
                    return html`
                      <div class="gen-record">
                        <div class="gen-record-head"><strong>${record.name || genT("未命名", "Unnamed")}</strong><span class="gen-hint">${new Date(record.savedAt || Date.now()).toLocaleString(state.lang, { hour12: false })}</span></div>
                        <div class="gen-hint">${avatar ? `${avatar.n} (${avatar.id})` : ""} · Lv.${config.level ?? "?"} · ${genT("星魂", "Eidolon")} ${config.rank ?? 0} · ${genT("行迹", "Traces")} ${config.talent ?? 0}</div>
                        <pre class="gen-code gen-code-sm">${commands.join("\n")}</pre>
                        <div class="gen-cmd-actions">
                          <button class="btn btn-ghost btn-sm" data-gen-action="record-load" data-gen-id="${record.id}">${genT("载入角色页", "Load")}</button>
                          <button class="btn btn-ghost btn-sm" data-gen-action="copy" data-gen-copy="${commands.join("\n")}">${genT("复制命令", "Copy")}</button>
                          <button class="btn btn-ghost btn-sm" data-gen-action="record-export" data-gen-id="${record.id}">${genT("导出 JSON", "Export JSON")}</button>
                          <button class="btn btn-ghost btn-sm" data-gen-action="record-delete" data-gen-id="${record.id}">${genT("删除", "Delete")}</button>
                        </div>
                      </div>`;
                  })}
                </div>`
              : html`<div class="gen-hint">${genT("暂无记录。在角色页保存配置。", "No records yet. Save one from the Character tab.")}</div>`}
          </div>
          <div class="gen-section">
            <h3>${genT("导入记录 JSON", "Import records JSON")}</h3>
            <textarea class="input gen-textarea" rows="4" data-gen="recordsImportText" placeholder='[{"name":"...","config":{...}}]'>${genState.recordsImportText}</textarea>
            <div class="gen-row">
              <button class="btn btn-ghost btn-sm" data-gen-action="records-import">${genT("导入", "Import")}</button>
            </div>
          </div>`);
      }

      // ------------------------------------------------------------ tab: lookup

      function genLookupRows() {
        const data = genData();
        const query = String(genState.lookup.query || "").trim().toLowerCase();
        const kind = genState.lookup.kind || "all";
        const rows = [];
        const hit = (id, name) => !query || String(id).includes(query) || String(name || "").toLowerCase().includes(query);
        const take = (name, items) => {
          if (kind !== "all" && kind !== name) return;
          const cap = kind === "all" ? (query ? 30 : 12) : 300;
          let count = 0;
          for (const row of items) {
            if (count >= cap || rows.length >= 400) break;
            if (!hit(row.id, row.name)) continue;
            rows.push(row);
            count += 1;
          }
        };
        take("avatar", data.avatars.map(a => ({ kind: "avatar", id: a.id, name: a.n, extra: `${a.s}★ ${a.e}` })));
        take("lightcone", data.lightcones.map(c => ({ kind: "lightcone", id: c.id, name: c.n, extra: `${c.s}★` })));
        take("item", data.items.map(i => ({ kind: "item", id: i.id, name: i.n, extra: `${i.s}★` })));
        take("relic", data.relics.map(r => {
          const setName = (data.relicSets[r.set] || data.relicSets[String(r.set)])?.n || String(r.set);
          return { kind: "relic", id: r.id, name: r.n || `${setName} · ${GEN_SLOTS[r.slot] || r.slot}`, extra: `${r.s}★ ${setName}` };
        }));
        take("monster", data.monsters.map(m => ({ kind: "monster", id: m.id, name: m.n, extra: "" })));
        take("mission", data.missions.map(m => ({ kind: "mission", id: m[0], name: m[1], extra: m[2] || "" })));
        take("submission", data.subMissions.map(m => ({ kind: "submission", id: m[0], name: m[1], extra: `main ${m[2]}` })));
        take("prop", data.props.map(p => ({ kind: "prop", id: p[0], name: p[1], extra: "" })));
        take("stage", data.stages.map(s => ({ kind: "stage", id: s[0], name: s[1], extra: `Lv.${s[2] ?? ""}` })));
        take("plane", data.planes.map(p => ({ kind: "plane", id: p.id, name: p.n, extra: (p.f || []).join(",") })));
        return rows;
      }

      function genTabLookup() {
        const rows = genLookupRows();
        return String(html`
          <div class="gen-section">
            <h3>${genT("物品查询", "Lookup")} <span class="gen-hint">${rows.length}</span></h3>
            <div class="gen-row gen-row-wrap">
              ${GEN_LOOKUP_KINDS.map(kind => html`<button class="btn btn-ghost btn-sm ${genState.lookup.kind === kind.id ? "gen-active" : ""}" data-gen-action="lookup-kind" data-gen-value="${kind.id}">${kind.zh}</button>`)}
            </div>
            <div class="gen-row">
              <input class="input gen-wide" data-gen="lookup.query" data-gen-rerender="1" value="${genState.lookup.query}" placeholder="${genT("按名称或 ID 搜索", "Search by name or ID")}">
            </div>
            <div class="gen-lookup-list">
              ${rows.map(row => html`
                <div class="gen-lookup-row">
                  <div class="gen-lookup-main"><span class="gen-lookup-id">#${row.id}</span><strong>${row.name}</strong><span class="gen-hint">${row.extra || ""}</span></div>
                  <div class="gen-lookup-actions">
                    <button class="btn btn-ghost btn-sm" data-gen-action="copy" data-gen-copy="${row.id}">${genT("复制 ID", "Copy ID")}</button>
                    ${(row.kind === "item" || row.kind === "lightcone" || row.kind === "relic")
                      ? html`<button class="btn btn-ghost btn-sm" data-gen-action="copy" data-gen-copy="/give ${row.id} x1">${genT("复制 /give", "Copy /give")}</button>`
                      : ""}
                    ${row.kind === "avatar" ? html`<button class="btn btn-ghost btn-sm" data-gen-action="lookup-avatar" data-gen-value="${row.id}">${genT("设为角色", "Set avatar")}</button>` : ""}
                    ${row.kind === "relic" ? html`<button class="btn btn-ghost btn-sm" data-gen-action="lookup-relic" data-gen-value="${row.id}">${genT("填入遗器页", "To relic tab")}</button>` : ""}
                    ${row.kind === "mission" ? html`<button class="btn btn-ghost btn-sm" data-gen-action="lookup-mission" data-gen-value="${row.id}">${genT("设为任务", "Set mission")}</button>` : ""}
                    ${row.kind === "submission" ? html`<button class="btn btn-ghost btn-sm" data-gen-action="lookup-submission" data-gen-value="${row.id}">${genT("设为子任务", "Set sub mission")}</button>` : ""}
                    ${row.kind === "prop" ? html`<button class="btn btn-ghost btn-sm" data-gen-action="lookup-prop" data-gen-value="${row.id}">${genT("设为物件", "Set prop")}</button>` : ""}
                  </div>
                </div>`)}
            </div>
          </div>`);
      }

      // ------------------------------------------------------------ tab: world

      function genTabWorld() {
        const data = genData();
        const cat = genCat();
        const cleanName = (name, id) => {
          const text = String(name ?? "").trim();
          if (!text || text === String(id) || /^\{/.test(text) || /^\d+$/.test(text)) return "";
          return text;
        };
        const planeList = (data.planes || [])
          .map(plane => ({ id: plane.id, name: cleanName(plane.n, plane.id) }))
          .filter(plane => plane.name)
          .sort((a, b) => a.id - b.id);
        const planeIds = new Set(planeList.map(plane => plane.id));
        const entrances = (cat?.entrances || [])
          .filter(entry => planeIds.has(entry.plane))
          .map(entry => ({ entry: entry.entry, plane: entry.plane, floor: entry.floor, label: `${entry.entry} · F${entry.floor}` }));
        const selectedPlane = String(genState.world.plane || "");
        const planeEntrances = selectedPlane ? entrances.filter(entry => String(entry.plane) === selectedPlane) : [];
        const entryListed = planeEntrances.some(entry => String(entry.entry) === String(genState.world.entry));
        return String(html`
          <div class="gen-section">
            <h3>${genT("当前场景", "Current scene")}</h3>
            <div class="gen-row gen-row-wrap">
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/scene cur">/scene cur</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/scene near">/scene near</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/scene reload">/scene reload</button>
              <label>${genT("前进距离", "Forward")}</label>
              <input class="input gen-num" data-gen="world.distance" value="${genState.world.distance}">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-forward">/scene forward</button>
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("传送", "Teleport")}</h3>
            <div class="gen-row gen-row-wrap">
              <select class="input gen-select-wide" data-gen="world.plane" data-gen-type="num">
                ${option("", genT("全部区域", "All areas"), selectedPlane)}
                ${planeList.map(plane => option(plane.id, `${plane.name} · ${plane.id}`, selectedPlane))}
              </select>
              <select class="input gen-select-wide" data-gen="world.entry" data-gen-type="num">
                ${option("", selectedPlane ? genT("选择入场点", "Pick an entrance") : genT("先选择区域", "Pick an area first"), entryListed ? genState.world.entry : "")}
                ${planeEntrances.map(entry => option(entry.entry, entry.label, genState.world.entry))}
              </select>
              <button class="btn btn-sm" data-gen-action="world-change">${genT("传送", "Teleport")}</button>
              <label>${genT("楼层 ID", "Floor ID")}</label>
              <input class="input gen-num" data-gen="world.floor" value="${genState.world.floor}">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-reset">/scene reset</button>
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("场景物件", "Scene props")}</h3>
            <div class="gen-row gen-row-wrap">
              <label>Group</label><input class="input gen-num" data-gen="world.group" value="${genState.world.group}">
              <label>Prop</label><input class="input gen-num" data-gen="world.prop" value="${genState.world.prop}">
              <label>State</label><input class="input gen-num" data-gen="world.state" value="${genState.world.state}">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-prop">/scene prop</button>
              <label>Entity</label><input class="input gen-num" data-gen="world.entity" value="${genState.world.entity}">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-remove">/scene remove</button>
            </div>
            <div class="gen-row gen-row-wrap">
              <label>FSV</label><input class="input" data-gen="world.fsvName" value="${genState.world.fsvName}" placeholder="name">
              <input class="input" data-gen="world.fsvValue" value="${genState.world.fsvValue}" placeholder="value">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-fsv">/scene fsv</button>
              <label>GP</label><input class="input gen-num" data-gen="world.gpGroup" value="${genState.world.gpGroup}" placeholder="group">
              <input class="input" data-gen="world.gpName" value="${genState.world.gpName}" placeholder="name">
              <input class="input" data-gen="world.gpValue" value="${genState.world.gpValue}" placeholder="value">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-gp">/scene gp</button>
            </div>
            <div class="gen-row">
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/scene unlockall">/scene unlockall</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/scene unlockallgroup">/scene unlockallgroup</button>
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("任务", "Missions")}</h3>
            <div class="gen-row gen-row-wrap">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-mission" data-gen-value="status">/mission status</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="world-mission" data-gen-value="running">/mission running</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="world-mission" data-gen-value="running -all">/mission running -all</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="world-mission" data-gen-value="pass">/mission pass</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="world-mission" data-gen-value="repair">/mission repair</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="world-mission" data-gen-value="start">/mission start</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="world-mission" data-gen-value="rollback">/mission rollback</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="world-mission" data-gen-value="next 1">/mission next 1</button>
            </div>
            <div class="gen-row gen-row-wrap">
              <label>${genT("主任务 ID", "Main mission")}</label>
              <input class="input gen-num" data-gen="world.main" value="${genState.world.main}">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-main" data-gen-value="reaccept">/mission reaccept</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="world-main" data-gen-value="finishmain">/mission finishmain</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="world-main" data-gen-value="goto">/mission goto</button>
              <label>${genT("子任务 ID", "Sub mission")}</label>
              <input class="input gen-num" data-gen="world.sub" value="${genState.world.sub}">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-finish">/mission finish</button>
            </div>
            <div class="gen-row">
              <button class="btn btn-ghost btn-sm" data-gen-action="world-unlockall-mission">/unlockall mission</button>
              <span class="gen-hint">${genT("ID 可在物品查询页按名称搜索", "Find IDs by name in the Lookup tab")}</span>
            </div>
          </div>`);
      }

      // ------------------------------------------------------------ tab: account

      function genAccountCommand() {
        const a = genState.account;
        const accountKey = String(a.username || a.uid || "").trim();
        const action = a.action || "create";
        switch (action) {
          case "create": {
            const parts = ["/account", "create", accountKey];
            if (a.email) parts.push(a.email);
            if (a.password) parts.push(genQuoteArg(a.password));
            if (a.uid) parts.push("--uid", String(a.uid));
            return parts.join(" ");
          }
          case "setpassword":
            return `/account setpassword ${accountKey} ${genQuoteArg(a.password)}`.trim();
          case "setemail":
            return `/account setemail ${accountKey} ${a.email}${a.verified ? " true" : ""}`.trim();
          case "verifyemail":
            return `/account verifyemail ${accountKey}`.trim();
          case "ban":
            return `/account ban ${accountKey} ${a.duration || "7d"} ${a.reason || ""}`.trim();
          case "unban":
            return `/account unban ${accountKey}`.trim();
          case "baninfo":
            return `/account baninfo ${accountKey}`.trim();
          case "role":
            return `/account setrole ${accountKey} ${a.role || ""}`.trim();
          case "roles":
            return "/account roles";
          case "reset":
            return `/account reset ${accountKey}`.trim();
          case "delete":
            return `/account delete ${accountKey} confirm`.trim();
          default:
            return "";
        }
      }

      function genMailCommand() {
        const a = genState.account;
        const parts = ["/mail"];
        if (a.mailAll) parts.push("all");
        parts.push(genQuoteArg(a.sender || "Admin"), a.template || "100", a.days || "30");
        parts.push("_TITLE");
        const title = genQuoteArg(a.title || "");
        if (title) parts.push(title);
        parts.push("_CONTENT");
        const content = genQuoteArg(a.content || "");
        if (content) parts.push(content);
        const attach = String(a.attach || "").trim();
        if (attach) parts.push("_ATTACH", attach);
        return parts.join(" ");
      }

      function genTabAccount() {
        const a = genState.account;
        const accountCommand = genAccountCommand();
        const mailCommand = genMailCommand();
        const actions = [
          ["create", "创建账号", "create"],
          ["setpassword", "改密码", "set password"],
          ["setemail", "改邮箱", "set email"],
          ["verifyemail", "验证邮箱", "verify email"],
          ["ban", "封禁", "ban"],
          ["unban", "解封", "unban"],
          ["baninfo", "封禁信息", "ban info"],
          ["role", "设置权限组", "set role"],
          ["roles", "权限组列表", "roles"],
          ["reset", "重置账号", "reset"],
          ["delete", "删除账号", "delete"]
        ];
        return String(html`
          <div class="gen-section">
            <h3>${genT("账号", "Account")}</h3>
            <div class="gen-row gen-row-wrap">
              <label>${genT("操作", "Action")}</label>
              <select class="input" data-gen="account.action" data-gen-rerender="1">
                ${actions.map(([id, zh, en]) => option(id, genT(zh, en), a.action))}
              </select>
              <label>${genT("用户名 / UID", "Username / UID")}</label>
              <input class="input" data-gen="account.username" value="${a.username}" placeholder="player">
              <label>${genT("邮箱", "Email")}</label>
              <input class="input" data-gen="account.email" value="${a.email}" placeholder="a@b.c">
              <label>${genT("密码", "Password")}</label>
              <input class="input" data-gen="account.password" value="${a.password}" placeholder="-">
              <label>${genT("UID", "UID")}</label>
              <input class="input gen-num" data-gen="account.uid" value="${a.uid}" placeholder="-">
            </div>
            <div class="gen-row gen-row-wrap">
              <label>${genT("时长", "Duration")}</label>
              <input class="input gen-num" data-gen="account.duration" value="${a.duration}" placeholder="7d">
              <label>${genT("原因", "Reason")}</label>
              <input class="input" data-gen="account.reason" value="${a.reason}" placeholder="-">
              <label>${genT("权限组", "Role")}</label>
              <input class="input" data-gen="account.role" value="${a.role}" placeholder="admin / user">
            </div>
            <pre class="gen-code">${accountCommand || genT("（无）", "(none)")}</pre>
            <div class="gen-row">
              <button class="btn btn-ghost btn-sm" data-gen-action="account-copy">${genT("复制", "Copy")}</button>
              <button class="btn btn-sm" data-gen-action="account-exec">${genT("执行", "Run")}</button>
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("邮件", "Mail")}</h3>
            <div class="gen-row gen-row-wrap">
              <label>${genT("发送者", "Sender")}</label>
              <input class="input" data-gen="account.sender" value="${a.sender}">
              <label>${genT("模板 ID", "Template")}</label>
              <input class="input gen-num" data-gen="account.template" value="${a.template}">
              <label>${genT("过期天数", "Expire days")}</label>
              <input class="input gen-num" data-gen="account.days" value="${a.days}">
              <label class="gen-check"><input type="checkbox" data-gen="account.mailAll" data-gen-type="bool" ${a.mailAll ? "checked" : ""}> ${genT("全员", "All players")}</label>
            </div>
            <div class="gen-row gen-row-wrap">
              <label>${genT("标题", "Title")}</label>
              <input class="input gen-wide" data-gen="account.title" value="${a.title}">
            </div>
            <div class="gen-row gen-row-wrap">
              <label>${genT("内容", "Content")}</label>
              <input class="input gen-wide" data-gen="account.content" value="${a.content}">
            </div>
            <div class="gen-row gen-row-wrap">
              <label>${genT("附件", "Attach")}</label>
              <input class="input gen-wide" data-gen="account.attach" value="${a.attach}" placeholder="1 x100 102 x10">
              <span class="gen-hint">${genT("格式：物品ID [x数量] [r叠影] [l等级] …", "Format: itemId [xCount] [rRank] [lLevel] …")}</span>
            </div>
            <pre class="gen-code">${mailCommand}</pre>
            <div class="gen-row gen-row-wrap">
              <button class="btn btn-ghost btn-sm" data-gen-action="mail-copy">${genT("复制", "Copy")}</button>
              <button class="btn btn-sm" data-gen-action="mail-exec">${genT("执行", "Run")}</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/mail welcome">/mail welcome</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/mail welcome all">/mail welcome all</button>
            </div>
          </div>`);
      }

      // ------------------------------------------------------------ tab: gameplay

      function genGridCommand(kind) {
        const g = genState.gameplay;
        const parts = ["/grid", kind];
        const push = value => {
          const text = String(value ?? "").trim();
          if (text) parts.push(text);
        };
        switch (kind) {
          case "gold": push(g.gold); break;
          case "role": push(g.role); push(g.star); break;
          case "equip": push(g.equip); break;
          case "consumable": push(g.consumable); break;
          case "orb": push(g.orb); break;
          case "section": push(g.chapter); push(g.stage); break;
          case "exp": push(g.exp); break;
          case "hp": push(g.hp); break;
          case "maxhp": push(g.maxhp); break;
          case "refresh": push(g.refresh); break;
          case "emblem": push(g.emblem); break;
          case "streak": push(g.streak); break;
          case "augment": push(g.augment); break;
          case "trailblaze": push(g.trailblaze); break;
          default: break;
        }
        return parts.join(" ");
      }

      function genTabGameplay() {
        const g = genState.gameplay;
        const rows = [
          ["gold", "金币", "gold", ["gold"]],
          ["role", "角色", "role", ["role", "star"]],
          ["equip", "装备", "equip", ["equip"]],
          ["consumable", "消耗品", "consumable", ["consumable"]],
          ["orb", "晶矿", "orb", ["orb"]],
          ["section", "章节 / 关卡", "section", ["chapter", "stage"]],
          ["exp", "经验", "exp", ["exp"]],
          ["hp", "生命", "hp", ["hp"]],
          ["maxhp", "生命上限", "maxhp", ["maxhp"]],
          ["refresh", "刷新次数", "refresh", ["refresh"]],
          ["emblem", "星徽", "emblem", ["emblem"]],
          ["streak", "连胜", "streak", ["streak"]],
          ["augment", "投资策略", "augment", ["augment"]],
          ["trailblaze", "开拓力", "trailblaze", ["trailblaze"]]
        ];
        return String(html`
          <div class="gen-section">
            <h3>${genT("差分宇宙 / 货币战争", "Grid Fight")}</h3>
            ${rows.map(([kind, zh, en, fields]) => html`
              <div class="gen-row gen-row-wrap gen-grid-row">
                <strong class="gen-grid-label">${genT(zh, en)}</strong>
                ${fields.map(field => html`<input class="input gen-num" data-gen="gameplay.${field}" data-gen-rerender="1" value="${g[field]}" placeholder="${field}">`)}
                <button class="btn btn-ghost btn-sm" data-gen-action="grid-copy" data-gen-value="${kind}">${genT("复制", "Copy")}</button>
                <button class="btn btn-sm" data-gen-action="grid-exec" data-gen-value="${kind}">${genT("执行", "Run")}</button>
                <code class="gen-grid-cmd">${genGridCommand(kind)}</code>
              </div>`)}
            <div class="gen-row">
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/grid info">/grid info</button>
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("解锁 / 命途", "Unlock / Paths")}</h3>
            <div class="gen-row gen-row-wrap">
              ${["mission", "quest", "tutorial", "rogue", "challenge", "grid"].map(kind => html`<button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/unlockall ${kind}">/unlockall ${kind}</button>`)}
            </div>
            <div class="gen-row gen-row-wrap">
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/du reset">/du reset</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="/du blessall">/du blessall</button>
            </div>
          </div>`);
      }

      // ------------------------------------------------------------ tab: gm

      function genTabGm() {
        const history = genState.gm.history || [];
        return String(html`
          <div class="gen-section">
            <h3>${genT("控制台", "Console")}</h3>
            <textarea class="input gen-textarea" rows="5" data-gen="gm.text" placeholder="${genT("每行一条命令，例如 /give 1 x100", "One command per line, e.g. /give 1 x100")}">${genState.gm.text}</textarea>
            <div class="gen-row">
              <button class="btn btn-sm" data-gen-action="gm-run">${genT("执行", "Run")}</button>
              <button class="btn btn-ghost btn-sm" data-gen-action="gm-clear">${genT("清空历史", "Clear history")}</button>
            </div>
          </div>
          <div class="gen-section">
            <h3>${genT("历史", "History")}</h3>
            ${history.length
              ? history.map(cmd => html`
                <div class="gen-history-row">
                  <code>${cmd}</code>
                  <button class="btn btn-ghost btn-sm" data-gen-action="copy" data-gen-copy="${cmd}">${genT("复制", "Copy")}</button>
                  <button class="btn btn-ghost btn-sm" data-gen-action="exec" data-gen-exec="${cmd}">${genT("执行", "Run")}</button>
                </div>`)
              : html`<div class="gen-hint">${genT("暂无历史", "No history")}</div>`}
          </div>`);
      }

      // ------------------------------------------------------------ actions

      function genAction(name, data) {
        switch (name) {
          case "reload-data":
            genReload();
            return;
          case "clear-log":
            genState.log = [];
            genRenderLog();
            return;
          case "copy":
            copyText(data.genCopy || "");
            return;
          case "exec":
            genExec(data.genExec || "");
            return;
          case "cmd-fill":
            genState.gm.text = data.genValue || "";
            genState.tab = "gm";
            genRender();
            return;
          case "run-input":
            genExec(genState.commandInput || "");
            return;
          case "common-give":
            genExec(`/give ${data.genId} x${Math.max(1, genNum(genState.common.amount, 1))}`);
            return;
          case "common-item-copy":
          case "common-item-exec": {
            const command = genCommonItemCommand();
            if (!command) return;
            if (name === "common-item-copy") copyText(command);
            else genExec(command);
            return;
          }
          case "common-preset":
            genExec(String(data.genValue || "").replace("{uid}", String(genTargetUid())));
            return;

          // ---- relic
          case "relic-preset": {
            const preset = GEN_SUB_PRESETS.find(item => item.id === data.genValue);
            if (!preset) return;
            const piece = genRelicPieceFor(genState.relic.set, genState.relic.slot, genState.relic.rarity);
            const allowed = genSubAffixes(piece).map(affix => affix.id);
            const ids = preset.ids.filter(id => allowed.includes(id));
            genState.relic.max = !!preset.max;
            if (!ids.length) {
              genState.relic.subs = [];
            } else {
              const level = Math.max(0, genNum(genState.relic.level, 15));
              genState.relic.subs = genDistribute(ids, ids.length + Math.floor(level / 3));
            }
            genState.relic.preset = preset.id;
            genRender();
            return;
          }
          case "relic-add-sub": {
            const piece = genRelicPieceFor(genState.relic.set, genState.relic.slot, genState.relic.rarity);
            const subs = genSubAffixes(piece);
            if (genState.relic.subs.length >= 4 || !subs.length) return;
            const used = new Set(genState.relic.subs.map(sub => Number(sub.id)));
            const next = subs.find(affix => !used.has(affix.id)) || subs[0];
            genState.relic.subs.push({ id: next.id, count: 1 });
            genRender();
            return;
          }
          case "relic-remove-sub": {
            const index = genNum(data.genIndex, -1);
            if (index >= 0 && index < genState.relic.subs.length) genState.relic.subs.splice(index, 1);
            genRender();
            return;
          }
          case "relic-copy":
          case "relic-exec": {
            const piece = genRelicPieceFor(genState.relic.set, genState.relic.slot, genState.relic.rarity);
            const command = genRelicCommand(piece, genState.relic.main, genState.relic.subs, genState.relic.level, genState.relic.count, genState.relic.max);
            if (!command) return;
            genRelicHistoryPush(command);
            if (name === "relic-copy") {
              copyText(command);
              genRender();
            } else {
              genExec(command);
              genRender();
            }
            return;
          }
          case "relic-set-copy":
          case "relic-set-exec": {
            const commands = genRelicSetCommands(genState.relic.set, genState.relic.rarity, genState.relic.main, genState.relic.subs, genState.relic.level, genState.relic.count, genState.relic.max);
            if (!commands.length) return;
            commands.forEach(genRelicHistoryPush);
            if (name === "relic-set-copy") {
              copyText(commands.join("\n"));
              genRender();
            } else {
              genExec(commands);
              genRender();
            }
            return;
          }
          case "relic-to-char": {
            const relic = genState.relic;
            const info = genData().relicSets[relic.set] || genData().relicSets[String(relic.set)];
            const slots = info?.planar ? [4, 5] : [0, 1, 2, 3];
            for (const slot of slots) {
              genState.character.relics[slot] = {
                set: Number(relic.set),
                main: Number(relic.main) || 0,
                level: String(relic.level ?? 15),
                max: !!relic.max,
                subs: (relic.subs || []).map(sub => ({ id: Number(sub.id), count: Math.max(0, genNum(sub.count, 1)) }))
              };
            }
            genState.tab = "character";
            genRender();
            return;
          }

          // ---- character
          case "char-slot-preset": {
            const slot = genNum(data.genIndex, -1);
            if (slot < 0 || slot > 5) return;
            const preset = GEN_SUB_PRESETS.find(item => item.id === data.genValue);
            if (!preset) return;
            const entry = genCharSlot(slot);
            const piece = genRelicPieceFor(entry.set, slot, 5);
            const allowed = genSubAffixes(piece).map(affix => affix.id);
            const ids = preset.ids.filter(id => allowed.includes(id));
            entry.max = !!preset.max;
            let list = [];
            if (ids.length) {
              const level = Math.max(0, genNum(entry.level, 15));
              list = genDistribute(ids, ids.length + Math.floor(level / 3));
            }
            entry.subs = [0, 1, 2, 3].map(index => list[index]
              ? { id: Number(list[index].id), count: Math.max(0, genNum(list[index].count, 1)) }
              : { id: 0, count: 1 });
            genRender();
            return;
          }
          case "char-slot-sync": {
            const slot = genNum(data.genIndex, -1);
            if (slot < 0 || slot > 5) return;
            const entry = genCharSlot(slot);
            entry.max = !!genState.relic.max;
            entry.subs = (genState.relic.subs || []).map(sub => ({ id: Number(sub.id), count: Math.max(0, genNum(sub.count, 1)) }));
            genRender();
            return;
          }
          case "char-apply-recommend": {
            const result = genApplyOfficialRecommend();
            if (!result.ok) {
              toast(genT("该角色没有可用的官方推荐数据", "No usable official recommendation for this avatar"), "bad");
              return;
            }
            toast(result.slots < 6
              ? genT(`已套用官方推荐（${result.slots} 个部位，${6 - result.slots} 个部位无推荐遗器）`, `Applied official recommendation (${result.slots} slots, ${6 - result.slots} without a recommended piece)`)
              : genT("已套用官方推荐配置", "Applied official recommendation"), "good");
            genRender();
            return;
          }
          case "char-apply-guide": {
            const result = genApplyGuideBuild(genNum(genState.character.guideIndex, 0));
            if (!result.ok) {
              toast(genT("该角色没有可用的攻略数据", "No usable guide build for this avatar"), "bad");
              return;
            }
            const parts = [];
            if (result.outer) parts.push(result.outer);
            if (result.inner) parts.push(result.inner);
            if (result.coneId) parts.push(result.coneName);
            toast(genT(`已套用攻略推荐（${result.slots} 个部位${parts.length ? "：" + parts.join(" / ") : ""}）`, `Applied guide build (${result.slots} slots${parts.length ? ": " + parts.join(" / ") : ""})`), "good");
            genRender();
            return;
          }
          case "char-copy-all":
          case "char-exec-all": {
            const commands = genCharCommands(genCharConfig());
            if (!commands.length) return;
            if (name === "char-copy-all") copyText(commands.join("\n"));
            else genExec(commands);
            return;
          }
          case "char-save": {
            const config = genSnapshotConfig();
            if (!config.avatarId) return;
            const avatar = genData().avatars.find(item => item.id === config.avatarId);
            const name = String(genState.character.recordName || "").trim() || `${avatar?.n || config.avatarId} Lv.${config.level}`;
            const record = { id: "r" + Date.now().toString(36) + Math.random().toString(36).slice(2, 6), name, savedAt: Date.now(), config };
            genState.records.unshift(record);
            genState.records = genState.records.slice(0, 100);
            genPersistRecords();
            toast(genT("已保存记录", "Record saved"), "good");
            genRender();
            return;
          }
          case "char-import-parse": {
            const lib = genImportLib();
            genState.character.importItems = [];
            genState.character.importError = "";
            const text = String(genState.character.importText || "").trim();
            if (!text) return;
            if (!lib?.parseImportPayload) {
              genState.character.importError = genT("导入模块未加载", "Import module not loaded");
              genRender();
              return;
            }
            try {
              const parsed = lib.parseImportPayload(text, genData(), genCharData());
              genState.character.importItems = parsed?.items || [];
              if (!genState.character.importItems.length) genState.character.importError = genT("未识别到角色", "No character recognized");
            } catch (error) {
              genState.character.importError = errorMessage(error);
            }
            genRender();
            return;
          }
          case "char-import-apply": {
            const index = genNum(data.genIndex, -1);
            const item = genState.character.importItems[index];
            if (!item || !item.config) return;
            genApplyImportedConfig(item.config);
            genState.character.importItems = [];
            genRender();
            return;
          }

          // ---- records
          case "record-load": {
            const record = genState.records.find(item => item.id === data.genId);
            if (!record) return;
            genApplySnapshot(record.config);
            genState.tab = "character";
            genRender();
            return;
          }
          case "record-export": {
            const record = genState.records.find(item => item.id === data.genId);
            if (!record) return;
            copyText(JSON.stringify(record));
            return;
          }
          case "record-delete": {
            if (!window.confirm(genT("删除这条记录？", "Delete this record?"))) return;
            genState.records = genState.records.filter(item => item.id !== data.genId);
            genPersistRecords();
            genRender();
            return;
          }
          case "records-import": {
            const text = String(genState.recordsImportText || "").trim();
            if (!text) return;
            try {
              const parsed = JSON.parse(text);
              const list = Array.isArray(parsed) ? parsed : [parsed];
              let added = 0;
              for (const item of list) {
                const config = item?.config || item;
                if (!config || !config.avatarId) continue;
                genState.records.unshift({
                  id: "r" + Date.now().toString(36) + Math.random().toString(36).slice(2, 6),
                  name: String(item?.name || `${config.avatarId} Lv.${config.level ?? "?"}`),
                  savedAt: Number(item?.savedAt) || Date.now(),
                  config
                });
                added += 1;
              }
              genState.records = genState.records.slice(0, 100);
              genPersistRecords();
              genState.recordsImportText = "";
              toast(genT(`已导入 ${added} 条`, `Imported ${added}`), added ? "good" : "bad");
            } catch (error) {
              toast(errorMessage(error), "bad");
            }
            genRender();
            return;
          }

          // ---- lookup
          case "lookup-kind":
            genState.lookup.kind = data.genValue || "all";
            genRender();
            return;
          case "lookup-avatar":
            genState.character.avatarId = genNum(data.genValue, genState.character.avatarId);
            genState.tab = "character";
            genRender();
            return;
          case "lookup-relic": {
            const piece = genData().relics.find(item => item.id === genNum(data.genValue, 0));
            if (!piece) return;
            genState.relic.set = piece.set;
            genState.relic.slot = piece.slot;
            genState.relic.rarity = piece.s;
            genState.relic.main = 0;
            genState.relic.subs = [];
            genEnsureRelicPiece();
            genState.tab = "relic";
            genRender();
            return;
          }
          case "lookup-mission":
            genState.world.main = String(genNum(data.genValue, 0));
            genState.tab = "world";
            genRender();
            return;
          case "lookup-submission":
            genState.world.sub = String(genNum(data.genValue, 0));
            genState.tab = "world";
            genRender();
            return;
          case "lookup-prop":
            genState.world.prop = String(genNum(data.genValue, 0));
            genState.tab = "world";
            genRender();
            return;

          // ---- world
          case "world-forward":
            genExec(`/scene forward ${genNum(genState.world.distance, 10)}`);
            return;
          case "world-change":
            if (!genNum(genState.world.entry, 0)) {
              toast(genT("先选择入场点", "Pick an entrance first"), "bad");
              return;
            }
            genExec(`/scene change ${genNum(genState.world.entry, 0)}`);
            return;
          case "world-reset":
            genExec(`/scene reset ${genNum(genState.world.floor, 0)}`);
            return;
          case "world-prop":
            genExec(`/scene prop ${genNum(genState.world.group, 0)} ${genNum(genState.world.prop, 0)} ${genNum(genState.world.state, 0)}`);
            return;
          case "world-remove":
            genExec(`/scene remove ${genNum(genState.world.entity, 0)}`);
            return;
          case "world-fsv":
            genExec(`/scene fsv ${genQuoteArg(genState.world.fsvName)} ${genQuoteArg(genState.world.fsvValue)}`);
            return;
          case "world-gp":
            genExec(`/scene gp ${genNum(genState.world.gpGroup, 0)} ${genQuoteArg(genState.world.gpName)} ${genQuoteArg(genState.world.gpValue)}`);
            return;
          case "world-mission":
            genExec(`/mission ${data.genValue || "status"}`);
            return;
          case "world-main":
            if (!genNum(genState.world.main, 0)) {
              toast(genT("填写主任务 ID", "Enter a main mission ID"), "bad");
              return;
            }
            genExec(`/mission ${data.genValue || "goto"} ${genNum(genState.world.main, 0)}`);
            return;
          case "world-finish":
            if (!genNum(genState.world.sub, 0)) {
              toast(genT("填写子任务 ID", "Enter a sub mission ID"), "bad");
              return;
            }
            genExec(`/mission finish ${genNum(genState.world.sub, 0)}`);
            return;
          case "world-unlockall-mission": {
            if (!window.confirm(genT("解锁全部任务？此操作不可撤销。", "Unlock every mission? This cannot be undone."))) return;
            if (!window.confirm(genT("再确认一次：执行 /unlockall mission", "Confirm again: run /unlockall mission"))) return;
            genExec("/unlockall mission");
            return;
          }

          // ---- account
          case "account-copy":
            copyText(genAccountCommand());
            return;
          case "account-exec":
            genExec(genAccountCommand());
            return;
          case "mail-copy":
            copyText(genMailCommand());
            return;
          case "mail-exec":
            genExec(genMailCommand());
            return;

          // ---- gameplay
          case "grid-copy":
            copyText(genGridCommand(data.genValue || ""));
            return;
          case "grid-exec":
            genExec(genGridCommand(data.genValue || ""));
            return;

          // ---- gm
          case "gm-run": {
            const text = String(genState.gm.text || "").trim();
            if (!text) return;
            const lines = text.split("\n").map(line => line.trim()).filter(Boolean);
            genState.gm.history = [...lines.map(line => (line.startsWith("/") ? line : "/" + line)), ...genState.gm.history].slice(0, 30);
            genPersistGmHistory();
            genState.gm.text = "";
            genExec(lines);
            genRender();
            return;
          }
          case "gm-clear":
            genState.gm.history = [];
            genPersistGmHistory();
            genRender();
            return;
          default:
            return;
        }
      }

      function genApplyImportedConfig(config) {
        if (!config) return;
        const c = genState.character;
        c.avatarId = Number(config.avatarId) || c.avatarId;
        c.level = String(config.level ?? 80);
        c.rank = String(config.rank ?? 0);
        c.coneId = Number(config.coneId) || 0;
        c.coneLevel = String(config.coneLevel ?? 80);
        c.superimposition = String(config.superimposition ?? 1);
        const math = genMath();
        const nodes = genCharData()?.avatars?.[Number(c.avatarId)]?.nodes || [];
        if (math?.uniformTraceLevel && nodes.length && config.traces) {
          const stage = math.uniformTraceLevel(nodes, config.traces);
          if (stage !== null && stage !== undefined) c.talent = String(stage);
        }
        c.relics = [0, 1, 2, 3, 4, 5].map(slot => {
          const relic = Array.isArray(config.relics) ? config.relics[slot] : null;
          if (!relic || !relic.relicId) return null;
          const piece = genData().relics.find(item => item.id === Number(relic.relicId));
          if (!piece) return null;
          const subs = Array.isArray(relic.subs)
            ? relic.subs.filter(sub => sub && sub.id).map(sub => ({ id: Number(sub.id), count: Math.max(0, genNum(sub.count, 1)) }))
            : null;
          return { set: piece.set, main: Number(relic.mainId) || 0, level: String(relic.level ?? 15), subs };
        });
      }
      """;
    }
}
