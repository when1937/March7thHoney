namespace March7thHoney.WebServer.Pages;

public static partial class AdminPageScripts
{
    // HSR Studio web integration: workbench, skill swap, env check, scripts, receipts, AI assistant.
    private static string StudioModule()
    {
        return """
      // ================================================================ studio
      ICONS.studio = '<svg viewBox="0 0 20 20"><path d="M3 3h6v6H3zm8 0h6v6h-6zM3 11h6v6H3zm8 0h6v6h-6z"/></svg>';
      ICONS["studio-swap"] = '<svg viewBox="0 0 20 20"><path d="M4 6h10l-2.5-2.5M16 14H6l2.5 2.5"/></svg>';
      ICONS["studio-env"] = '<svg viewBox="0 0 20 20"><path d="M10 2l7 4v8l-7 4-7-4V6zm0 6v8m0-8L3 6m7 2l7-2"/></svg>';
      ICONS["studio-scripts"] = '<svg viewBox="0 0 20 20"><path d="M6 3h8l3 3v11H6zM4 6v11h10M8 9h5m-5 3h5"/></svg>';
      ICONS["studio-receipts"] = '<svg viewBox="0 0 20 20"><path d="M5 2h10v16l-2-1.5L11 18l-2-1.5L7 18l-2-1.5zM8 6h4m-4 3h4m-4 3h2"/></svg>';
      ICONS["studio-ai"] = '<svg viewBox="0 0 20 20"><path d="M10 2l1.8 4.2L16 8l-4.2 1.8L10 14l-1.8-4.2L4 8l4.2-1.8zM15 13l.9 2.1L18 16l-2.1.9L15 19l-.9-2.1L12 16l2.1-.9z"/></svg>';

      const studioState = {
        status: null,
        workbench: null,
        filter: "",
        element: "",
        pathKey: "",
        avatarId: 0,
        detail: null,
        tab: "avatar",
        level: {},
        openSkill: 0,
        skillId: 0,
        skillAll: false,
        traceId: 0,
        traceLevel: {},
        promo: {},
        coneId: 0,
        coneLevel: 0,
        conePromo: {},
        exrank: null,
        lastRun: null,
        showOutput: false,
        swap: { avatarId: 0, oldSkillId: 0, newSkillId: 0, skills: [], plan: null, result: null },
        env: null,
        inventory: null,
        scripts: null,
        scriptName: "",
        scriptContent: "",
        scriptDirty: false,
        receipts: null,
        receiptName: "",
        receiptContent: null,
        backups: null,
        ai: { messages: [], reply: null, busy: false }
      };

      // ---------------------------------------------------------- studio shared
      function studioFieldsText(fields) {
        return Object.entries(fields || {}).map(([key, value]) => `${key}=${value}`).join("  ");
      }

      function studioRunHtml(run) {
        if (!run) return "";
        const lines = run.lines || [];
        return html`
          <section class="panel">
            <div class="panel-head">
              <h3>${t("studio.receipt")} · <span class="mono">${run.script || "-"}</span></h3>
              ${chip(run.ok ? t("studio.done") : (run.error || t("studio.no_receipt")), run.ok ? "good" : "bad")}
            </div>
            <div class="panel-body">
              <div class="muted small mono">${run.receipt || "-"} · ${run.reply || "-"}</div>
              ${lines.length
                ? html`<div class="table-wrap short"><table><thead><tr><th>${t("studio.kind")}</th><th>${t("studio.fields")}</th></tr></thead><tbody>
                    ${lines.map(line => html`<tr><td class="mono">${line.kind}</td><td class="mono small">${studioFieldsText(line.fields)}</td></tr>`)}
                  </tbody></table></div>`
                : html`<pre class="mono small pre-wrap">${run.receipt_text || ""}</pre>`}
            </div>
          </section>`;
      }

      function studioStatusHtml(status) {
        return html`
          <div class="metric-grid">
            ${metric(t("studio.game_dir"), status.game_dir_valid ? t("studio.ok") : t("studio.bad"), { kind: status.game_dir_valid ? "good" : "bad", hint: status.game_dir || "-" })}
            ${metric(t("studio.client"), status.client_running ? t("studio.running") : t("studio.stopped"), { kind: status.client_running ? "good" : "warn" })}
            ${metric(t("studio.server"), status.server_running ? t("studio.running") : t("studio.stopped"), { kind: status.server_running ? "good" : "warn" })}
            ${metric(t("studio.catalog"), `${status.catalog_rows || 0}`, { hint: status.catalog_time || "-" })}
          </div>`;
      }

      async function studioReloadStatus() {
        studioState.status = await api("/admin/api/studio/status").catch(() => null);
        return studioState.status;
      }

      // ---------------------------------------------------------- studio workbench
      const STUDIO_TABS = [
        ["avatar", "studio.tab_avatar", "角色"],
        ["trace", "studio.tab_trace", "行迹"],
        ["rank", "studio.tab_rank", "星魂"],
        ["skill", "studio.tab_skill", "技能"],
        ["exrank", "studio.tab_exrank", "奇缘"],
        ["lc", "studio.tab_lc", "光锥"]
      ];
      const STUDIO_ELEMENTS = [
        ["Physical", "物理"], ["Fire", "火"], ["Ice", "冰"], ["Lightning", "雷"],
        ["Wind", "风"], ["Quantum", "量子"], ["Imaginary", "虚数"]
      ];
      const STUDIO_PATHS = [
        ["Warrior", "毁灭"], ["Warlock", "虚无"], ["Rogue", "巡猎"], ["Shaman", "同谐"], ["Mage", "智识"],
        ["Elation", "欢愉"], ["Knight", "存护"], ["Memory", "记忆"], ["Priest", "丰饶"]
      ];
      const STUDIO_TEMPLATE_HINT = "（#N[i] 数值×100 去尾零，#N[f1] 保留 1 位，带 % 为百分号）";

      function studioText(key, fallback) {
        const value = t(key);
        return value === key ? fallback : value;
      }

      function studioIconUrl(kind, id) {
        return `/admin/api/studio/icon?kind=${encodeURIComponent(kind)}&id=${encodeURIComponent(id)}&token=${encodeURIComponent(state.token || "")}`;
      }

      function studioTemplateRefs(template) {
        const refs = new Set();
        const re = /#(\d+)(?:\[([^\]]+)\])?(%?)/g;
        let match;
        while ((match = re.exec(String(template || "")))) {
          const n = Number(match[1]);
          if (n > 0) refs.add(n - 1);
        }
        return Array.from(refs).sort((a, b) => a - b);
      }

      function studioHideBrokenIcons(host) {
        for (const image of $$("img.studio-icon", host)) {
          image.addEventListener("error", () => { image.style.visibility = "hidden"; });
        }
      }

      let studioDescRefresh = null;

      registerModule({
        id: "studio",
        icon: ICONS.studio,
        async load({ force } = {}) {
          if (!studioState.status || force) {
            studioState.status = await api("/admin/api/studio/status").catch(() => null);
          }
          if (!studioState.workbench || force) {
            studioState.workbench = await api("/admin/api/studio/workbench").catch(() => null);
          }
        },
        render(root) { renderStudioWorkbench(root); }
      });

      function studioNum(value) {
        const n = Number(value);
        if (!isFinite(n)) return String(value ?? "-");
        return String(Math.round(n * 100) / 100);
      }

      function studioFmt1(value) {
        const n = Number(value);
        if (!isFinite(n)) return "-";
        return String(Math.round(n * 10) / 10);
      }

      function studioAttackTypeZh(type) {
        switch (type) {
          case "Normal": return "普攻";
          case "BPSkill": return "战技";
          case "Ultra": return "终结技";
          case "Unknown": return "天赋";
          case "Assist": case "Maze": return "秘技";
          case "MazeNormal": return "普攻";
          case "ElationDamage": return "欢愉伤害";
          default: return "—";
        }
      }

      function studioTraceTypeZh(type) {
        switch (type) {
          case 1: return "属性加成";
          case 2: return "技能等级";
          case 3: return "额外能力";
          default: return "其他";
        }
      }

      function studioRenderDesc(template, params, overrides) {
        if (!template) return "（无描述）";
        const values = (params || []).map(item => {
          const text = String(item ?? "").trim();
          if (!text) return NaN;
          const n = Number(text);
          return isFinite(n) ? n : NaN;
        });
        const ov = overrides || {};
        let out = String(template).replace(/#(\d+)(?:\[([^\]]+)\])?(%?)/g, (whole, digits, spec, pct) => {
          const index = Number(digits) - 1;
          if (index < 0) return whole;
          let value = Object.prototype.hasOwnProperty.call(ov, index) ? ov[index] : values[index];
          if (value === undefined || value === null || !isFinite(value)) return whole;
          const fmt = String(spec || "i").trim().toLowerCase() || "i";
          if (pct) value = value * 100;
          let text;
          if (fmt === "f0") text = value.toFixed(0);
          else if (fmt === "f1") text = value.toFixed(1);
          else if (fmt === "f2") text = value.toFixed(2);
          else if (fmt === "f3") text = value.toFixed(3);
          else {
            const sign = value < 0 ? -1 : 1;
            const rounded = sign * Math.round(Math.abs(value) * 100 + 1e-9) / 100;
            text = String(rounded === 0 ? 0 : rounded);
          }
          return pct ? text + "%" : text;
        });
        out = out.replace(/\\n/g, "\n").replace(/\\r/g, "").replace(/<[^>]+>/g, "").replace(/&nbsp;/g, " ");
        return out;
      }

      function studioReadOverrides(host, attr) {
        const overrides = {};
        for (const input of $$(`input[${attr}]`, host)) {
          const index = Number(input.getAttribute(attr));
          if (!isFinite(index)) continue;
          const text = input.value.trim();
          if (!text) continue;
          const n = Number(text);
          if (isFinite(n)) overrides[index] = n;
        }
        return overrides;
      }

      function studioReportRun(data, okMessage) {
        studioState.lastRun = data;
        studioState.showOutput = !!data;
        const ok = !!(data && data.ok);
        if (ok) toast(okMessage, "good");
        else toast((data && data.error) || t("studio.no_receipt"), "bad");
        return ok;
      }

      async function studioApplyOps(ops, scriptName) {
        return api("/admin/api/studio/lua/apply", { method: "POST", body: { ops, script_name: scriptName } });
      }

      function studioUpdatePromoField(promo, field, value) {
        const item = (promo.fields || []).find(entry => entry.field === field);
        if (item) item.value = value;
      }

      function studioOutputHtml() {
        const run = studioState.lastRun;
        const status = run
          ? (run.ok ? studioText("studio.done", "完成") : (run.error || studioText("studio.no_receipt", "未收到回执")))
          : studioText("studio.ready", "就绪");
        return html`
          <div class="studio-statusbar">
            <button type="button" class="btn ghost small" data-studio-output-toggle ${run ? "" : "disabled"}>${studioText("studio.output", "输出")} ${studioState.showOutput ? "▴" : "▾"}</button>
            ${chip(status, run ? (run.ok ? "good" : "bad") : "subtle")}
            <span class="muted small mono">${run ? `${run.script || "-"} · ${run.receipt || "-"}` : ""}</span>
          </div>
          ${run && studioState.showOutput ? html`<div class="studio-output">${studioRunHtml(run)}</div>` : ""}`;
      }

      function studioAvatarMatches(avatar, query) {
        if (studioState.element && (avatar.element_key || "") !== studioState.element) return false;
        if (studioState.pathKey && (avatar.path_key || "") !== studioState.pathKey) return false;
        const kw = String(query || "").trim().toLowerCase();
        if (!kw) return true;
        const haystack = [avatar.id, avatar.name, avatar.en, avatar.path_zh, avatar.element_zh].join(" ").toLowerCase();
        return haystack.includes(kw);
      }

      function fillStudioFilters() {
        const elementHost = $("#studio-filter-element");
        const pathHost = $("#studio-filter-path");
        if (elementHost) {
          const chips = [["", studioText("studio.filter_all", "全部")]].concat(
            STUDIO_ELEMENTS.map(([key]) => [key, studioText(`studio.el_${key}`, key)]));
          elementHost.innerHTML = chips.map(([value, label]) => html`
            <button type="button" class="chip-btn ${studioState.element === value ? "active" : ""}" data-studio-element="${value}">${label}</button>`).join("");
          for (const button of $$("[data-studio-element]", elementHost)) {
            button.addEventListener("click", () => {
              studioState.element = button.getAttribute("data-studio-element") || "";
              fillStudioFilters();
              fillStudioAvatarList();
            });
          }
        }
        if (pathHost) {
          const chips = [["", studioText("studio.filter_all_paths", "全部命途")]].concat(
            STUDIO_PATHS.map(([key]) => [key, studioText(`studio.path_${key}`, key)]));
          pathHost.innerHTML = chips.map(([value, label]) => html`
            <button type="button" class="chip-btn ${studioState.pathKey === value ? "active" : ""}" data-studio-path="${value}">${label}</button>`).join("");
          for (const button of $$("[data-studio-path]", pathHost)) {
            button.addEventListener("click", () => {
              studioState.pathKey = button.getAttribute("data-studio-path") || "";
              fillStudioFilters();
              fillStudioAvatarList();
            });
          }
        }
      }

      function fillStudioAvatarList() {
        const host = $("#studio-avatar-list");
        const count = $("#studio-list-count");
        const workbench = studioState.workbench;
        if (!host) return;
        const all = workbench?.avatars || [];
        const avatars = all.filter(avatar => studioAvatarMatches(avatar, studioState.filter));
        if (count) count.textContent = `${avatars.length} / ${all.length}`;
        if (!avatars.length) {
          host.innerHTML = String(emptyState(workbench ? studioText("studio.no_avatars", "没有匹配的角色") : studioText("studio.no_catalog", "尚未生成技能目录")));
          return;
        }
        host.innerHTML = avatars.map(avatar => {
          const sub = [avatar.id, avatar.element_zh, avatar.path_zh].filter(Boolean).join(" · ");
          const stars = "★".repeat(Math.max(0, Math.min(5, avatar.rarity || 0)));
          return html`
            <button type="button" class="studio-avatar-item ${avatar.id === studioState.avatarId ? "active" : ""}" data-studio-avatar="${avatar.id}">
              <img class="studio-icon studio-avatar-icon" src="${studioIconUrl("avatar", avatar.id)}" alt="">
              <span class="studio-avatar-text">
                <span class="studio-avatar-name">${avatar.name}</span>
                <span class="studio-avatar-sub">${sub}</span>
              </span>
              <span class="studio-avatar-star">${stars}</span>
            </button>`;
        }).join("");
        studioHideBrokenIcons(host);
        for (const button of $$("[data-studio-avatar]", host)) {
          button.addEventListener("click", () => openStudioAvatar(Number(button.getAttribute("data-studio-avatar"))));
        }
      }

      async function openStudioAvatar(id) {
        studioState.avatarId = id;
        studioState.detail = null;
        studioState.openSkill = 0;
        studioState.skillId = 0;
        studioState.skillAll = false;
        studioState.traceId = 0;
        studioState.traceLevel = {};
        studioState.promo = {};
        studioState.coneId = 0;
        studioState.coneLevel = 0;
        studioState.conePromo = {};
        studioState.lastRun = null;
        studioState.showOutput = false;
        fillStudioAvatarList();
        await studioReloadDetail();
      }

      async function studioReloadDetail() {
        if (!studioState.avatarId) return;
        const host = $("#studio-detail");
        if (host && !studioState.detail) host.innerHTML = String(loadingState());
        try {
          studioState.detail = await api(`/admin/api/studio/avatar/${studioState.avatarId}`);
        } catch (error) {
          studioState.detail = null;
          if (host) host.innerHTML = String(emptyState(errorMessage(error)));
          return;
        }
        fillStudioDetail();
      }

      function fillStudioDetail() {
        const host = $("#studio-detail");
        if (!host) return;
        if (!studioState.detail) { host.innerHTML = String(emptyState(studioText("studio.pick_avatar", "从左侧选择角色"))); return; }
        const detail = studioState.detail;
        const avatar = (studioState.workbench?.avatars || []).find(item => item.id === detail.id) || {};
        studioDescRefresh = null;
        host.innerHTML = String(html`
          ${studioAvatarHeaderHtml(detail, avatar)}
          <div class="studio-tabs">
            ${STUDIO_TABS.map(([key, labelKey, label]) => html`
              <button type="button" class="studio-tab ${studioState.tab === key ? "active" : ""}" data-studio-tab="${key}">${studioText(labelKey, label)}</button>`)}
          </div>
          <div class="studio-tab-body">${studioTabBodyHtml(detail)}</div>
          ${studioOutputHtml()}`);
        studioHideBrokenIcons(host);
        for (const button of $$("[data-studio-tab]", host)) {
          button.addEventListener("click", () => {
            studioState.tab = button.getAttribute("data-studio-tab") || "avatar";
            fillStudioDetail();
          });
        }
        bindStudioTabEvents(host, detail);
        if (studioDescRefresh) studioDescRefresh();
      }

      function studioAvatarHeaderHtml(detail, avatar) {
        const elementKey = detail.element_key || avatar.element_key || "";
        const elementZh = detail.element_zh || avatar.element_zh || "";
        const rarity = detail.rarity || avatar.rarity || 0;
        const summary = [
          `命途 ${detail.path_zh || "-"}`,
          `属性 ${elementZh || "未扫描"}`,
          `晋阶上限 ${detail.max_promotion ?? "-"}`,
          `星魂上限 ${detail.max_rank ?? "-"}`,
          `技能 ${(detail.skills || []).length}`,
          `行迹 ${(detail.traces || []).length}`,
          `光锥 ${detail.light_cone_count ?? (detail.light_cones || []).length}`
        ].join(" · ");
        return html`
          <div class="studio-head">
            <img class="studio-icon studio-head-icon" src="${studioIconUrl("avatar", detail.id)}" alt="">
            <div class="studio-head-info">
              <div class="studio-head-name">${detail.name}<span class="mono muted small">#${detail.id}</span></div>
              <div class="row">
                ${chip("★".repeat(Math.max(0, Math.min(5, rarity))), "warn")}
                ${elementZh ? chip(elementZh, "accent") : ""}
                ${detail.path_zh ? chip(detail.path_zh, "subtle") : ""}
              </div>
              <div class="studio-head-summary muted small">${summary}</div>
            </div>
            <div class="row studio-head-actions">
              <button type="button" class="btn ghost small" data-studio-rescan="text">${studioText("studio.rescan_text", "重扫文本")}</button>
              <button type="button" class="btn ghost small" data-studio-rescan="avatar">${studioText("studio.rescan_meta", "重扫元数据")}</button>
              <button type="button" class="btn primary small" data-studio-exrank-scan>${studioText("studio.scan_exrank", "扫描奇缘")}</button>
            </div>
          </div>`;
      }

      function studioTabBodyHtml(detail) {
        switch (studioState.tab) {
          case "trace": return studioTraceTabHtml(detail);
          case "rank": return studioRankTabHtml(detail);
          case "skill": return studioSkillTabHtml(detail);
          case "exrank": return studioExrankTabHtml(detail);
          case "lc": return studioConeTabHtml(detail);
          default: return studioProfileTabHtml(detail);
        }
      }

      // ---------------------------------------------------------- avatar tab
      function studioProfileTabHtml(detail) {
        const skills = detail.skills || [];
        const hidden = detail.hidden_skill_ids || [];
        const cones = detail.light_cones || [];
        const promos = detail.promotions || [];
        const skillText = skills.length ? skills.map(skill => `${skill.id} ${skill.name}`).join(" / ") : studioText("studio.none", "无");
        let promoIdx = studioState.promo[detail.id] ?? -1;
        if (promoIdx < 0) promoIdx = detail.max_promotion || 0;
        const promo = promos.find(item => item.promo === promoIdx) || promos[promos.length - 1] || null;
        const maxLv = promo ? (promo.max_level || 80) : 80;
        let preview = "";
        if (promo) {
          const fieldValue = name => Number((promo.fields || []).find(item => item.field === name)?.value ?? 0) || 0;
          const span = Math.max(0, maxLv - 1);
          const hp = fieldValue("HPBase") + fieldValue("HPAdd") * span;
          const atk = fieldValue("AttackBase") + fieldValue("AttackAdd") * span;
          const def = fieldValue("DefenceBase") + fieldValue("DefenceAdd") * span;
          const spd = fieldValue("SpeedBase");
          preview = `满级预览：生命 ${studioFmt1(hp)} · 攻击 ${studioFmt1(atk)} · 防御 ${studioFmt1(def)} · 速度 ${studioFmt1(spd)}`;
        }
        return html`
          <div class="studio-card">
            <div class="studio-card-head">
              <div class="studio-card-title">${detail.name}</div>
              <div class="row">
                ${chip(`ID ${detail.id}`, "subtle")}
                ${chip("★".repeat(Math.max(0, Math.min(5, detail.rarity || 0))), "warn")}
                ${chip(detail.path_zh || studioText("studio.none", "无"), "accent")}
                ${chip(detail.element_zh || "未扫描", "subtle")}
                ${chip(`${studioText("studio.max_promotion", "晋阶上限")} ${detail.max_promotion ?? "-"}`, "subtle")}
                ${chip(`${studioText("studio.max_rank", "星魂上限")} ${detail.max_rank ?? "-"}`, "subtle")}
              </div>
            </div>
            <div class="studio-desc small">技能：${skillText}</div>
            ${hidden.length ? html`<div class="studio-desc small">隐藏技能（空描述）：${hidden.join(" / ")}</div>` : ""}
            <div class="studio-desc small">可用光锥：${cones.length} 个${detail.path_zh ? `（${detail.path_zh}）` : ""}</div>
          </div>
          ${promos.length ? html`
            <div class="studio-card">
              <div class="studio-card-head">
                <div class="studio-card-title">晋阶基础属性</div>
                <div class="row studio-inline-select">
                  <span class="muted small">晋阶</span>
                  <select id="studio-promo-select">
                    ${Array.from({ length: (detail.max_promotion || 0) + 1 }, (_, index) => option(index, `晋阶 ${index}`, promo ? promo.promo : 0))}
                  </select>
                </div>
              </div>
              ${promo ? html`
                <div class="muted small">公式：生命/攻击/防御 = 基础 + 成长 × (等级 − 1)；本档最高 ${maxLv} 级。${preview}</div>
                <div class="studio-param-list">
                  ${(promo.fields || []).map(field => html`
                    <div class="studio-field-row">
                      <span class="studio-field-label">${field.label}</span>
                      <input type="text" class="mono" data-studio-promo-field="${field.field}" value="${field.value}">
                      <button type="button" class="btn small primary" data-studio-promo-apply="${field.field}">${studioText("studio.write_back", "写回")}</button>
                      <button type="button" class="btn ghost small" data-studio-promo-restore="${field.field}" data-original="${field.original}">${studioText("studio.restore", "还原")}</button>
                    </div>`)}
                </div>`
              : html`<div class="muted small">没有找到晋阶 ${promoIdx} 的行。</div>`}
            </div>` : html`<div class="muted small">这个角色没有晋阶属性行（AvatarPromotionExcelTable 缺失）。</div>`}`;
      }

      function bindStudioProfileEvents(host, detail) {
        const promos = detail.promotions || [];
        let promoIdx = studioState.promo[detail.id] ?? -1;
        if (promoIdx < 0) promoIdx = detail.max_promotion || 0;
        const promo = promos.find(item => item.promo === promoIdx) || promos[promos.length - 1] || null;
        const promoSelect = $("#studio-promo-select", host);
        if (promoSelect) promoSelect.addEventListener("change", () => {
          studioState.promo[detail.id] = Number(promoSelect.value);
          fillStudioDetail();
        });
        if (!promo) return;
        for (const button of $$("[data-studio-promo-apply]", host)) {
          button.addEventListener("click", async () => {
            const field = button.getAttribute("data-studio-promo-apply");
            const input = $(`input[data-studio-promo-field="${field}"]`, host);
            const value = input ? input.value.trim() : "";
            if (!value) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "AvatarPromotionExcelTable", id: detail.id, field,
                key_field: "Promotion", key_value: promo.promo, value,
                label: `${detail.name} 晋阶${promo.promo} ${field}`
              }], "studio_wb_apply.lua");
              if (studioReportRun(data, studioText("studio.written", "已写回"))) studioUpdatePromoField(promo, field, value);
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-promo-restore]", host)) {
          button.addEventListener("click", async () => {
            const field = button.getAttribute("data-studio-promo-restore");
            const original = button.getAttribute("data-original") || "";
            if (!original) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "AvatarPromotionExcelTable", id: detail.id, field,
                key_field: "Promotion", key_value: promo.promo, value: original,
                label: `${detail.name} 晋阶${promo.promo} ${field} 还原`
              }], "studio_wb_restore.lua");
              if (studioReportRun(data, studioText("studio.restored", "已还原"))) studioUpdatePromoField(promo, field, original);
              fillStudioDetail();
            });
          });
        }
      }

      // ---------------------------------------------------------- trace tab
      function studioTraceNodesSorted(detail) {
        const order = { 3: 0, 2: 1, 1: 2, 4: 3 };
        return (detail.traces || []).slice().sort((a, b) => {
          const oa = order[a.point_type] ?? 9;
          const ob = order[b.point_type] ?? 9;
          if (oa !== ob) return oa - ob;
          return a.point_id - b.point_id;
        });
      }

      function studioTraceLabel(trace) {
        if (trace.point_type === 2 && trace.level_up_skill_id > 0)
          return `${trace.skill_name || ("技能" + trace.level_up_skill_id)} Lv${Math.max(1, trace.max_level || 1)}`;
        return trace.name || `节点 ${trace.point_id}`;
      }

      function studioTraceSelected(detail) {
        const traces = studioTraceNodesSorted(detail);
        if (!traces.length) return null;
        return traces.find(trace => trace.point_id === studioState.traceId) || traces[0];
      }

      function studioTraceLevelOf(selected) {
        const maxLv = Math.max(1, selected.max_level || 1);
        let lv = studioState.traceLevel[selected.point_id] || 1;
        if (lv < 1) lv = 1;
        if (lv > maxLv) lv = maxLv;
        return lv;
      }

      function studioTraceTabHtml(detail) {
        const traces = studioTraceNodesSorted(detail);
        if (!traces.length) return emptyState("这个角色没有行迹节点");
        const selected = studioTraceSelected(detail);
        const groups = [3, 2, 1, 4];
        const maxLv = Math.max(1, selected.max_level || 1);
        const lv = studioTraceLevelOf(selected);
        const levels = selected.levels || [];
        const level = levels.find(item => item.level === lv) || levels[levels.length - 1] || null;
        const raw = level ? (level.param_list || []) : [];
        const originals = level ? (level.originals || []) : [];
        const isSkillNode = selected.point_type === 2;
        const hasSkill = isSkillNode && (detail.skills || []).some(skill => skill.id === selected.level_up_skill_id);
        let descText;
        if (!selected.desc) descText = raw.length ? "（描述文本未缓存：点右上「重扫文本」）" : "（该节点没有描述文本）";
        else descText = studioRenderDesc(selected.desc, raw, {});
        return html`
          <div class="studio-card">
            <div class="studio-card-title">行迹节点（${traces.length}）</div>
            ${groups.map(group => {
              const list = traces.filter(trace => trace.point_type === group);
              if (!list.length) return "";
              return html`
                <div class="muted small studio-node-group">${studioTraceTypeZh(group)}（${list.length}）</div>
                <div class="studio-node-list">
                  ${list.map(trace => html`
                    <button type="button" class="studio-node-btn ${trace.point_id === selected.point_id ? "active" : ""}" data-studio-trace="${trace.point_id}">${studioTraceLabel(trace)}</button>`)}
                </div>`;
            })}
          </div>
          <div class="studio-card">
            <div class="studio-card-head">
              <div class="studio-card-title">${selected.name || ("行迹节点 " + selected.point_id)}</div>
              <div class="row">
                ${chip(studioTraceTypeZh(selected.point_type), "accent")}
                ${chip(`PointID ${selected.point_id}`, "subtle")}
                ${selected.trigger_key ? chip(selected.trigger_key, "subtle") : ""}
                ${selected.anchor_type ? chip(`锚点 ${selected.anchor_type}`, "subtle") : ""}
              </div>
            </div>
            ${isSkillNode ? html`
              <div class="muted small">技能等级节点：关联技能 ${selected.skill_name || selected.level_up_skill_id}（${selected.level_up_skill_id}），等级上限 ${maxLv} 级。该表只记录等级行，参数在技能页修改。</div>
              ${hasSkill ? html`<div class="row"><button type="button" class="btn primary small" data-studio-goto-skill="${selected.level_up_skill_id}">去技能页</button></div>` : ""}`
            : html`
              ${maxLv > 1 ? html`
                <div class="row studio-inline-select">
                  <span class="muted small">等级</span>
                  <select id="studio-trace-level">
                    ${Array.from({ length: maxLv }, (_, index) => option(index + 1, `Lv ${index + 1}`, lv))}
                  </select>
                </div>` : ""}
              ${level ? html`
                <div class="studio-desc small" id="studio-desc">${descText}</div>
                ${raw.length ? html`
                  <div class="studio-param-list">
                    ${raw.map((value, index) => html`
                      <div class="input-row studio-param-row">
                        <span class="mono small studio-param-idx">p${index}</span>
                        <input type="text" class="mono" data-studio-trace-param="${index}" value="${value}">
                        <button type="button" class="btn small primary" data-studio-trace-apply="${index}">${studioText("studio.write_back", "写回")}</button>
                        <button type="button" class="btn ghost small" data-studio-trace-restore="${index}" data-original="${originals[index] ?? value}">${studioText("studio.restore", "还原")}</button>
                      </div>`)}
                  </div>`
                : html`<div class="muted small">该节点没有可编辑参数（ParamList 为空）。</div>`}`
              : html`<div class="muted small">没有找到 Lv${lv} 的行迹行。</div>`}`}
          </div>`;
      }

      function bindStudioTraceEvents(host, detail) {
        const selected = studioTraceSelected(detail);
        if (!selected) return;
        const lv = studioTraceLevelOf(selected);
        const levels = selected.levels || [];
        const level = levels.find(item => item.level === lv) || levels[levels.length - 1] || null;
        const raw = level ? (level.param_list || []) : [];
        studioDescRefresh = () => {
          const el = $("#studio-desc", host);
          if (!el) return;
          if (!selected.desc) { el.textContent = raw.length ? "（描述文本未缓存：点右上「重扫文本」）" : "（该节点没有描述文本）"; return; }
          el.textContent = studioRenderDesc(selected.desc, raw, studioReadOverrides(host, "data-studio-trace-param"));
        };
        for (const button of $$("[data-studio-trace]", host)) {
          button.addEventListener("click", () => {
            studioState.traceId = Number(button.getAttribute("data-studio-trace"));
            studioState.traceLevel[studioState.traceId] = 1;
            fillStudioDetail();
          });
        }
        const levelSelect = $("#studio-trace-level", host);
        if (levelSelect) levelSelect.addEventListener("change", () => {
          studioState.traceLevel[selected.point_id] = Number(levelSelect.value);
          fillStudioDetail();
        });
        for (const button of $$("[data-studio-goto-skill]", host)) {
          button.addEventListener("click", () => {
            const skillId = Number(button.getAttribute("data-studio-goto-skill"));
            studioState.tab = "skill";
            studioState.openSkill = skillId;
            studioState.skillId = skillId;
            studioState.skillAll = false;
            studioState.level[skillId] = 1;
            fillStudioDetail();
          });
        }
        if (!level) return;
        for (const input of $$("input[data-studio-trace-param]", host)) {
          input.addEventListener("input", () => { if (studioDescRefresh) studioDescRefresh(); });
        }
        for (const button of $$("[data-studio-trace-apply]", host)) {
          button.addEventListener("click", async () => {
            const index = Number(button.getAttribute("data-studio-trace-apply"));
            const input = $(`input[data-studio-trace-param="${index}"]`, host);
            const value = input ? input.value.trim() : "";
            if (!value) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "AvatarSkillTreeExcelTable", id: selected.point_id, level: lv,
                field: "ParamList", index, key_field: "Level", key_value: lv,
                value, label: `${detail.name} 行迹 ${selected.point_id} Lv${lv} p${index}`
              }], "studio_wb_apply.lua");
              if (studioReportRun(data, studioText("studio.written", "已写回"))) {
                if (level.param_list) level.param_list[index] = value;
              }
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-trace-restore]", host)) {
          button.addEventListener("click", async () => {
            const index = Number(button.getAttribute("data-studio-trace-restore"));
            const original = button.getAttribute("data-original") || "";
            if (!original) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "AvatarSkillTreeExcelTable", id: selected.point_id, level: lv,
                field: "ParamList", index, key_field: "Level", key_value: lv,
                value: original, label: `${detail.name} 行迹 ${selected.point_id} Lv${lv} p${index} 还原`
              }], "studio_wb_restore.lua");
              if (studioReportRun(data, studioText("studio.restored", "已还原"))) {
                if (level.param_list) level.param_list[index] = original;
              }
              fillStudioDetail();
            });
          });
        }
      }

      // ---------------------------------------------------------- rank tab
      function studioRankTabHtml(detail) {
        const ranks = detail.ranks || [];
        if (!ranks.length) return emptyState("这个角色没有星魂行（MaxRank 0 或目录缺失）");
        const eidolon = detail.eidolon ?? -1;
        return ranks.map(rank => {
          const raw = rank.param_list || [];
          const originals = rank.originals || [];
          const adds = rank.skill_adds || [];
          const descText = rank.desc ? studioRenderDesc(rank.desc, raw, {}) : "（描述文本未缓存：点右上「重扫文本」）";
          return html`
            <div class="studio-card">
              <div class="studio-card-head">
                <div class="studio-card-title">E${rank.rank} · ${rank.name || ("星魂 " + rank.rank_id)}</div>
                <div class="row">
                  ${eidolon >= 0 ? chip(eidolon >= rank.rank ? "已激活" : "未激活", eidolon >= rank.rank ? "good" : "subtle") : ""}
                  ${chip(`RankID ${rank.rank_id}`, "subtle")}
                </div>
              </div>
              <div class="studio-desc small" id="studio-desc-rank-${rank.rank_id}">${descText}</div>
              ${raw.length ? html`
                <div class="studio-param-list">
                  ${raw.map((value, index) => html`
                    <div class="input-row studio-param-row">
                      <span class="mono small studio-param-idx">p${index}</span>
                      <input type="text" class="mono" data-studio-rank-param="${index}" data-rank="${rank.rank_id}" value="${value}">
                      <button type="button" class="btn small primary" data-studio-rank-apply="${index}" data-rank="${rank.rank_id}">${studioText("studio.write_back", "写回")}</button>
                      <button type="button" class="btn ghost small" data-studio-rank-restore="${index}" data-rank="${rank.rank_id}" data-original="${originals[index] ?? value}">${studioText("studio.restore", "还原")}</button>
                    </div>`)}
                </div>` : ""}
              ${adds.length ? html`
                <div class="row studio-skill-adds">
                  <span class="muted small">技能等级加成</span>
                  ${adds.map(add => chip(`${add.skill_name} +${add.add}`, "accent"))}
                </div>` : ""}
              ${!raw.length && !adds.length ? html`<div class="muted small">该星魂没有可编辑参数（Param 为空）。</div>` : ""}
            </div>`;
        });
      }

      function bindStudioRankEvents(host, detail) {
        const ranks = detail.ranks || [];
        studioDescRefresh = () => {
          for (const rank of ranks) {
            const el = $(`#studio-desc-rank-${rank.rank_id}`, host);
            if (!el) continue;
            const raw = rank.param_list || [];
            if (!rank.desc) { el.textContent = "（描述文本未缓存：点右上「重扫文本」）"; continue; }
            const overrides = {};
            for (const input of $$(`input[data-studio-rank-param][data-rank="${rank.rank_id}"]`, host)) {
              const index = Number(input.getAttribute("data-studio-rank-param"));
              const text = input.value.trim();
              if (!text) continue;
              const n = Number(text);
              if (isFinite(n)) overrides[index] = n;
            }
            el.textContent = studioRenderDesc(rank.desc, raw, overrides);
          }
        };
        for (const input of $$("input[data-studio-rank-param]", host)) {
          input.addEventListener("input", () => { if (studioDescRefresh) studioDescRefresh(); });
        }
        for (const button of $$("[data-studio-rank-apply]", host)) {
          button.addEventListener("click", async () => {
            const rankId = Number(button.getAttribute("data-rank"));
            const index = Number(button.getAttribute("data-studio-rank-apply"));
            const rank = ranks.find(item => item.rank_id === rankId);
            const input = $(`input[data-studio-rank-param="${index}"][data-rank="${rankId}"]`, host);
            const value = input ? input.value.trim() : "";
            if (!value) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "AvatarRankConfigExcelTable", id: rankId, field: "Param", index, value,
                label: `${detail.name} 星魂 E${rank ? rank.rank : "?"} p${index}`
              }], `studio_wb_rank_${rankId}.lua`);
              if (studioReportRun(data, studioText("studio.written", "已写回")) && rank) {
                if (rank.param_list) rank.param_list[index] = value;
              }
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-rank-restore]", host)) {
          button.addEventListener("click", async () => {
            const rankId = Number(button.getAttribute("data-rank"));
            const index = Number(button.getAttribute("data-studio-rank-restore"));
            const original = button.getAttribute("data-original") || "";
            const rank = ranks.find(item => item.rank_id === rankId);
            if (!original) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "AvatarRankConfigExcelTable", id: rankId, field: "Param", index, value: original,
                label: `${detail.name} 星魂 E${rank ? rank.rank : "?"} p${index} 还原`
              }], `studio_wb_rank_restore_${rankId}.lua`);
              if (studioReportRun(data, studioText("studio.restored", "已还原")) && rank) {
                if (rank.param_list) rank.param_list[index] = original;
              }
              fillStudioDetail();
            });
          });
        }
      }

      // ---------------------------------------------------------- skill tab
      // ---------------------------------------------------------- skill tab

      // [字段名, level 属性名, 兜底中文名]；中文名以 detail.skill_field_labels（后端 StudioFieldNames）为准。
      const STUDIO_SKILL_FIELDS = [
        ["BPNeed", "bp_need", "消耗战技点"],
        ["SPNeed", "sp_need", "消耗能量"],
        ["SPBase", "sp_base", "能量恢复"],
        ["BPAdd", "bp_add", "战技点恢复"],
        ["StanceDamageDisplay", "stance_damage", "削韧值"]
      ];
      const STUDIO_SKILL_LIST_FIELD = "ShowStanceList";

      function studioSkillFieldLabel(detail, field, fallback) {
        const labels = (detail && detail.skill_field_labels) || {};
        return labels[field] || fallback || field;
      }

      function studioSkillFieldText(level, key) {
        if (!level) return "";
        return String(studioNum(level[key]));
      }

      function studioSkillTabHtml(detail) {
        const skills = detail.skills || [];
        if (!skills.length) return emptyState("这个角色没有可用技能（SkillList 为空或技能行缺失）");
        if (studioState.openSkill) {
          const target = skills.find(item => item.id === studioState.openSkill);
          if (target) {
            studioState.skillId = target.id;
            studioState.skillAll = false;
            studioState.level[target.id] = 1;
          }
          studioState.openSkill = 0;
        }
        const skill = skills.find(item => item.id === studioState.skillId) || skills[0];
        studioState.skillId = skill.id;
        const levels = skill.levels || [];
        if (!levels.length) return emptyState("该技能没有等级行");
        const maxLevel = skill.max_level || levels[levels.length - 1].level;
        const batch = !!studioState.skillAll;
        const wanted = studioState.level[skill.id] || 0;
        const levelValue = batch ? 0 : (wanted >= 1 && wanted <= maxLevel ? wanted : maxLevel);
        const previewLv = batch ? 1 : levelValue;
        const current = levels.find(item => item.level === previewLv) || levels[0];
        const params = current.param_raw || [];
        const originals = current.originals || [];
        const refs = studioTemplateRefs(current.template);
        const descText = current.template
          ? studioRenderDesc(current.template, params, {})
          : (params.length ? "（无描述文本）" : studioText("studio.no_desc", "（该技能没有描述文本）"));
        const hidden = (detail.hidden_skill_ids || []).length;
        const levelAttr = batch ? "all" : String(levelValue);
        const fieldRows = STUDIO_SKILL_FIELDS.map(([field, key, fallback]) => {
          const label = studioSkillFieldLabel(detail, field, fallback);
          const value = studioSkillFieldText(current, key);
          const original = (current.field_originals && current.field_originals[field] !== undefined)
            ? current.field_originals[field] : value;
          return html`
            <div class="studio-skill-field" data-skill-field-row="${field}">
              <span class="studio-field-label">${label}</span>
              <input type="text" class="mono" data-studio-skill-field="${field}" data-skill="${skill.id}" data-level="${levelAttr}" value="${value}">
              <button type="button" class="btn small primary" data-studio-skill-field-apply="${field}" data-skill="${skill.id}" data-level="${levelAttr}">${studioText("studio.write_back", "写回")}</button>
              <button type="button" class="btn ghost small" data-studio-skill-field-restore="${field}" data-skill="${skill.id}" data-level="${levelAttr}" data-original="${original}">${studioText("studio.restore", "还原")}</button>
            </div>`;
        });
        const stanceList = current.stance_list || [];
        const stanceOriginals = current.stance_list_originals || stanceList;
        const stanceLabel = studioSkillFieldLabel(detail, STUDIO_SKILL_LIST_FIELD, "削韧值列表");
        const listRow = stanceList.length ? html`
          <div class="studio-skill-field" data-skill-list-row="${STUDIO_SKILL_LIST_FIELD}">
            <span class="studio-field-label">${stanceLabel}</span>
            ${stanceList.map((value, index) => html`<input type="text" class="mono studio-stance-input" data-studio-skill-list="${index}" data-skill="${skill.id}" data-level="${levelAttr}" value="${value}">`)}
            <button type="button" class="btn small primary" data-studio-skill-list-apply="${STUDIO_SKILL_LIST_FIELD}" data-skill="${skill.id}" data-level="${levelAttr}">${studioText("studio.write_back", "写回")}</button>
            <button type="button" class="btn ghost small" data-studio-skill-list-restore="${STUDIO_SKILL_LIST_FIELD}" data-skill="${skill.id}" data-level="${levelAttr}" data-original="${stanceOriginals.join("|")}">${studioText("studio.restore", "还原")}</button>
          </div>` : "";
        const wholeText = `${studioText("studio.skill_whole", "整条写回")}（${batch ? studioText("studio.all_levels", "全部等级（批量）") : `Lv${levelValue}`}）`;
        return html`
          <div class="row studio-skill-pick">
            <select id="studio-skill-select">
              ${skills.map(item => option(item.id, `${item.name}  ·  ${studioAttackTypeZh((item.levels[0] || {}).attack_type)}  (${item.id})`, skill.id))}
            </select>
            <select id="studio-level-select">
              ${option("all", studioText("studio.all_levels", "全部等级（批量）"), batch ? "all" : "")}
              ${levels.map(item => option(item.level, `Lv ${item.level}`, batch ? "" : levelValue))}
            </select>
            <span class="muted small">最高 ${maxLevel} 级 · 隐藏子技能 ${hidden} 个</span>
          </div>
          <div class="studio-card">
            <div class="studio-card-head">
              <div class="studio-card-title">${skill.name}</div>
              <div class="row">
                ${chip(studioAttackTypeZh(current.attack_type), "accent")}
                ${chip(`技能 ${skill.id}`, "subtle")}
                ${current.trigger_key ? chip(current.trigger_key, "subtle") : ""}
              </div>
            </div>
            <div class="studio-skill-fields">${fieldRows}${listRow}</div>
            <div class="muted small">${studioText("studio.skill_field_hint", "消耗战技点/消耗能量为 -1 表示无消耗；削韧值列表对应各目标削韧（削韧值 = 列表中最大值 ÷ 3）。")}</div>
            <div class="studio-skill-actions">
              <button type="button" class="btn small primary" data-studio-skill-whole data-skill="${skill.id}" data-level="${levelAttr}">${wholeText}</button>
            </div>
            <div class="muted small">${batch
              ? `批量模式：写回/还原会作用于 Lv1 ~ Lv${maxLevel} 全部等级（描述预览用 Lv1 参数，其余等级按各自参数渲染）。`
              : `Lv${levelValue} / ${maxLevel} · 改参数后游戏内描述按等级实时联动。`}</div>
            <div class="studio-desc small" id="studio-desc">${descText}</div>
            ${refs.length ? html`<div class="muted small">${studioText("studio.template_refs", "描述模板引用：")}${refs.map(index => "#" + (index + 1)).join("  ")}${STUDIO_TEMPLATE_HINT}</div>` : ""}
            ${params.length ? html`
              <div class="studio-param-list">
                ${params.map((value, index) => html`
                  <div class="input-row studio-param-row">
                    <span class="mono small studio-param-idx">p${index}</span>
                    <input type="text" class="mono" data-studio-param="${index}" data-skill="${skill.id}" data-level="${levelAttr}" value="${value}">
                    <button type="button" class="btn small primary" data-studio-patch="${index}" data-skill="${skill.id}" data-level="${levelAttr}">${studioText("studio.write_back", "写回")}</button>
                    <button type="button" class="btn ghost small" data-studio-restore="${index}" data-skill="${skill.id}" data-level="${levelAttr}" data-original="${originals[index] ?? value}">${studioText("studio.restore", "还原")}</button>
                  </div>`)}
              </div>`
            : html`<div class="muted small">${studioText("studio.no_params", "该技能没有可编辑参数（ParamList 为空）")}</div>`}
          </div>`;
      }

      function bindStudioSkillEvents(host, detail) {
        const skills = detail.skills || [];
        if (!skills.length) return;
        const skill = skills.find(item => item.id === studioState.skillId) || skills[0];
        const levels = skill.levels || [];
        if (!levels.length) return;
        const maxLevel = skill.max_level || levels[levels.length - 1].level;
        const batch = !!studioState.skillAll;
        const wanted = studioState.level[skill.id] || 0;
        const levelValue = batch ? 0 : (wanted >= 1 && wanted <= maxLevel ? wanted : maxLevel);
        const previewLv = batch ? 1 : levelValue;
        const current = levels.find(item => item.level === previewLv) || levels[0];
        const params = current.param_raw || [];
        const levelNum = batch ? null : Number(levelValue);
        const levelTag = batch ? "全部等级" : `Lv${levelValue}`;
        const levelAttr = batch ? "all" : String(levelValue);
        studioDescRefresh = () => {
          const el = $("#studio-desc", host);
          if (!el) return;
          if (!current.template) { el.textContent = params.length ? "（无描述文本）" : studioText("studio.no_desc", "（该技能没有描述文本）"); return; }
          el.textContent = studioRenderDesc(current.template, params, studioReadOverrides(host, "data-studio-param"));
        };
        const skillSelect = $("#studio-skill-select", host);
        if (skillSelect) skillSelect.addEventListener("change", () => {
          const next = Number(skillSelect.value);
          studioState.skillId = next;
          studioState.skillAll = false;
          studioState.level[next] = 0;
          fillStudioDetail();
        });
        const levelSelect = $("#studio-level-select", host);
        if (levelSelect) levelSelect.addEventListener("change", () => {
          const raw = levelSelect.value;
          if (raw === "all") {
            studioState.skillAll = true;
          } else {
            studioState.skillAll = false;
            studioState.level[skill.id] = Number(raw);
          }
          fillStudioDetail();
        });
        for (const input of $$("input[data-studio-param]", host)) {
          input.addEventListener("input", () => { if (studioDescRefresh) studioDescRefresh(); });
        }
        for (const input of $$("input[data-studio-skill-field]", host)) {
          input.addEventListener("input", () => { if (studioDescRefresh) studioDescRefresh(); });
        }

        // ---- 标量字段：消耗战技点/消耗能量/能量恢复/战技点恢复/削韧值 ----
        for (const button of $$("[data-studio-skill-field-apply]", host)) {
          button.addEventListener("click", async () => {
            const field = button.getAttribute("data-studio-skill-field-apply");
            const entry = STUDIO_SKILL_FIELDS.find(item => item[0] === field);
            const key = entry ? entry[1] : field;
            const label = studioSkillFieldLabel(detail, field, entry ? entry[2] : field);
            const input = $(`input[data-studio-skill-field="${field}"]`, host);
            const value = input ? input.value.trim() : "";
            if (!value) { toast(t("studio.value_required"), "warn"); return; }
            const skillId = skill.id;
            const target = skills.find(item => item.id === skillId);
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "AvatarSkillExcelTable", id: skillId, level: levelNum, field, value,
                label: `${detail.name} 技能 ${skillId} ${levelTag} ${label}`
              }], `studio_wb_skill_${skillId}_${batch ? "all" : levelValue}.lua`);
              if (studioReportRun(data, t("studio.patch_done", { skill: skill.name, index: label, value }))) {
                const num = Number(value);
                for (const item of (target ? target.levels : [])) {
                  if (!batch && item.level !== levelValue) continue;
                  item[key] = num;
                }
              }
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-skill-field-restore]", host)) {
          button.addEventListener("click", async () => {
            const field = button.getAttribute("data-studio-skill-field-restore");
            const entry = STUDIO_SKILL_FIELDS.find(item => item[0] === field);
            const key = entry ? entry[1] : field;
            const label = studioSkillFieldLabel(detail, field, entry ? entry[2] : field);
            const original = button.getAttribute("data-original") || "";
            const skillId = skill.id;
            const target = skills.find(item => item.id === skillId);
            if (!target) return;
            if (batch) {
              const entries = (target.levels || []).map(item => {
                const orig = (item.field_originals && item.field_originals[field] !== undefined)
                  ? item.field_originals[field] : String(studioNum(item[key]));
                return { level: item.level, value: orig };
              }).filter(item => item.value !== "");
              if (!entries.length) { toast(t("studio.value_required"), "warn"); return; }
              await run(button, async () => {
                const data = await api("/admin/api/studio/skill/restore", {
                  method: "POST",
                  body: { skill_id: skillId, field, entries }
                });
                if (studioReportRun(data, studioText("studio.restored", "已还原"))) {
                  for (const item of entries) {
                    const level = (target.levels || []).find(row => row.level === item.level);
                    if (level) level[key] = Number(item.value);
                  }
                }
                fillStudioDetail();
              });
            } else {
              if (!original) { toast(t("studio.value_required"), "warn"); return; }
              await run(button, async () => {
                const data = await studioApplyOps([{
                  table: "AvatarSkillExcelTable", id: skillId, level: levelNum, field, value: original,
                  label: `${detail.name} 技能 ${skillId} Lv${levelValue} ${label} 还原`
                }], `studio_wb_skill_restore_${skillId}_${levelValue}.lua`);
                if (studioReportRun(data, studioText("studio.restored", "已还原"))) {
                  const item = (target.levels || []).find(row => row.level === levelValue);
                  if (item) item[key] = Number(original);
                }
                fillStudioDetail();
              });
            }
          });
        }

        // ---- 削韧值列表（ShowStanceList 数组，按索引写回）----
        for (const button of $$("[data-studio-skill-list-apply]", host)) {
          button.addEventListener("click", async () => {
            const field = button.getAttribute("data-studio-skill-list-apply") || STUDIO_SKILL_LIST_FIELD;
            const label = studioSkillFieldLabel(detail, field, "削韧值列表");
            const inputs = $$(`input[data-studio-skill-list][data-skill="${skill.id}"][data-level="${levelAttr}"]`, host);
            const values = inputs.map(input => input.value.trim());
            if (!values.length || values.some(value => value === "")) { toast(t("studio.value_required"), "warn"); return; }
            const skillId = skill.id;
            const target = skills.find(item => item.id === skillId);
            await run(button, async () => {
              const ops = values.map((value, index) => ({
                table: "AvatarSkillExcelTable", id: skillId, level: levelNum, field, index, value,
                label: `${detail.name} 技能 ${skillId} ${levelTag} ${label}[${index}]`
              }));
              const data = await studioApplyOps(ops, `studio_wb_skill_${skillId}_${batch ? "all" : levelValue}.lua`);
              if (studioReportRun(data, t("studio.patch_done", { skill: skill.name, index: label, value: values.join("|") }))) {
                for (const item of (target ? target.levels : [])) {
                  if (!batch && item.level !== levelValue) continue;
                  item.stance_list = values.slice();
                }
              }
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-skill-list-restore]", host)) {
          button.addEventListener("click", async () => {
            const field = button.getAttribute("data-studio-skill-list-restore") || STUDIO_SKILL_LIST_FIELD;
            const label = studioSkillFieldLabel(detail, field, "削韧值列表");
            const skillId = skill.id;
            const target = skills.find(item => item.id === skillId);
            if (!target) return;
            const levelsToRestore = (target.levels || []).filter(item => batch || item.level === levelValue);
            const ops = [];
            const nextValues = new Map();
            for (const item of levelsToRestore) {
              const orig = (item.stance_list_originals || item.stance_list || []).slice();
              if (!orig.length) continue;
              nextValues.set(item.level, orig);
              orig.forEach((value, index) => {
                ops.push({
                  table: "AvatarSkillExcelTable", id: skillId, level: item.level, field, index, value,
                  label: `${detail.name} 技能 ${skillId} Lv${item.level} ${label}[${index}] 还原`
                });
              });
            }
            if (!ops.length) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps(ops, `studio_wb_skill_restore_${skillId}_${batch ? "all" : levelValue}.lua`);
              if (studioReportRun(data, studioText("studio.restored", "已还原"))) {
                for (const [lv, values] of nextValues) {
                  const item = (target.levels || []).find(row => row.level === lv);
                  if (item) item.stance_list = values;
                }
              }
              fillStudioDetail();
            });
          });
        }

        // ---- ParamList 参数 ----
        for (const button of $$("[data-studio-patch]", host)) {
          button.addEventListener("click", async () => {
            const skillId = Number(button.getAttribute("data-skill"));
            const levelRaw = button.getAttribute("data-level") || "all";
            const index = Number(button.getAttribute("data-studio-patch"));
            const input = $(`input[data-studio-param="${index}"][data-skill="${skillId}"][data-level="${levelRaw}"]`, host);
            const value = input ? input.value.trim() : "";
            if (!value) { toast(t("studio.value_required"), "warn"); return; }
            const target = skills.find(item => item.id === skillId);
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "AvatarSkillExcelTable", id: skillId, level: levelNum, field: "ParamList", index, value,
                label: `${detail.name} 技能 ${skillId} ${levelTag} p${index}`
              }], `studio_wb_skill_${skillId}_${batch ? "all" : levelValue}.lua`);
              if (studioReportRun(data, t("studio.patch_done", { skill: skill.name, index, value }))) {
                for (const item of (target ? target.levels : [])) {
                  if (!batch && item.level !== levelValue) continue;
                  if (!item.param_raw) item.param_raw = [];
                  if (index < item.param_raw.length) item.param_raw[index] = value;
                }
              }
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-restore]", host)) {
          button.addEventListener("click", async () => {
            const skillId = Number(button.getAttribute("data-skill"));
            const levelRaw = button.getAttribute("data-level") || "all";
            const index = Number(button.getAttribute("data-studio-restore"));
            const original = button.getAttribute("data-original") || "";
            const target = skills.find(item => item.id === skillId);
            if (!target) return;
            if (levelRaw === "all") {
              const entries = (target.levels || []).map(item => {
                const orig = (item.originals && item.originals[index] !== undefined) ? item.originals[index] : ((item.param_raw || [])[index] ?? "");
                return { level: item.level, value: orig };
              }).filter(entry => entry.value !== "");
              if (!entries.length) { toast(t("studio.value_required"), "warn"); return; }
              await run(button, async () => {
                const data = await api("/admin/api/studio/skill/restore", {
                  method: "POST",
                  body: { skill_id: skillId, param_index: index, entries }
                });
                if (studioReportRun(data, studioText("studio.restored", "已还原"))) {
                  for (const entry of entries) {
                    const item = (target.levels || []).find(level => level.level === entry.level);
                    if (!item) continue;
                    if (!item.param_raw) item.param_raw = [];
                    if (index < item.param_raw.length) item.param_raw[index] = entry.value;
                  }
                }
                fillStudioDetail();
              });
            } else {
              if (!original) { toast(t("studio.value_required"), "warn"); return; }
              await run(button, async () => {
                const data = await studioApplyOps([{
                  table: "AvatarSkillExcelTable", id: skillId, level: Number(levelRaw),
                  field: "ParamList", index, value: original,
                  label: `${detail.name} 技能 ${skillId} Lv${levelRaw} p${index} 还原`
                }], `studio_wb_skill_restore_${skillId}_${levelRaw}.lua`);
                if (studioReportRun(data, studioText("studio.restored", "已还原"))) {
                  const item = (target.levels || []).find(level => level.level === Number(levelRaw));
                  if (item) { if (!item.param_raw) item.param_raw = []; if (index < item.param_raw.length) item.param_raw[index] = original; }
                }
                fillStudioDetail();
              });
            }
          });
        }

        // ---- 整条写回：五个标量字段 + 削韧值列表 + 全部 ParamList 索引用一个 OPS 脚本写回 ----
        const wholeButton = $("[data-studio-skill-whole]", host);
        if (wholeButton) {
          wholeButton.addEventListener("click", async () => {
            const skillId = skill.id;
            const target = skills.find(item => item.id === skillId);
            const ops = [];
            const scalars = [];
            for (const [field, key, fallback] of STUDIO_SKILL_FIELDS) {
              const input = $(`input[data-studio-skill-field="${field}"]`, host);
              const value = (input ? input.value.trim() : "") || studioSkillFieldText(current, key);
              if (!value) { toast(t("studio.value_required"), "warn"); return; }
              scalars.push([field, key, value]);
              ops.push({
                table: "AvatarSkillExcelTable", id: skillId, level: levelNum, field, value,
                label: `${detail.name} 技能 ${skillId} ${levelTag} ${studioSkillFieldLabel(detail, field, fallback)}`
              });
            }
            for (const input of $$("input[data-studio-param]", host)) {
              const index = Number(input.getAttribute("data-studio-param"));
              const value = input.value.trim();
              if (!value) { toast(t("studio.value_required"), "warn"); return; }
              ops.push({
                table: "AvatarSkillExcelTable", id: skillId, level: levelNum, field: "ParamList", index, value,
                label: `${detail.name} 技能 ${skillId} ${levelTag} p${index}`
              });
            }
            const stanceLabel = studioSkillFieldLabel(detail, STUDIO_SKILL_LIST_FIELD, "削韧值列表");
            const stanceValues = $$("input[data-studio-skill-list]", host).map(input => input.value.trim());
            for (let index = 0; index < stanceValues.length; index++) {
              const value = stanceValues[index];
              if (!value) { toast(t("studio.value_required"), "warn"); return; }
              ops.push({
                table: "AvatarSkillExcelTable", id: skillId, level: levelNum, field: STUDIO_SKILL_LIST_FIELD, index, value,
                label: `${detail.name} 技能 ${skillId} ${levelTag} ${stanceLabel}[${index}]`
              });
            }
            await run(wholeButton, async () => {
              const data = await studioApplyOps(ops, `studio_wb_skill_${skillId}_${batch ? "all" : levelValue}.lua`);
              if (studioReportRun(data, studioText("studio.skill_whole_done", "整条写回完成"))) {
                for (const [field, key, value] of scalars) {
                  const num = Number(value);
                  for (const item of (target ? target.levels : [])) {
                    if (!batch && item.level !== levelValue) continue;
                    item[key] = num;
                  }
                }
                for (const op of ops) {
                  if (op.field !== "ParamList") continue;
                  for (const item of (target ? target.levels : [])) {
                    if (!batch && item.level !== levelValue) continue;
                    if (!item.param_raw) item.param_raw = [];
                    if (op.index < item.param_raw.length) item.param_raw[op.index] = op.value;
                  }
                }
                if (stanceValues.length) {
                  for (const item of (target ? target.levels : [])) {
                    if (!batch && item.level !== levelValue) continue;
                    item.stance_list = stanceValues.slice();
                  }
                }
              }
              fillStudioDetail();
            });
          });
        }
      }

      // ---------------------------------------------------------- exrank tab
      function studioExrankRows(detail) {
        return ((studioState.exrank && studioState.exrank.rows) || []).filter(row => row.avatar_id === detail.id);
      }

      function studioExrankTabHtml(detail) {
        const data = studioState.exrank;
        if (!data) {
          return html`
            <div class="empty studio-exrank-empty">
              <div class="muted small">${studioText("studio.exrank_hint", "扫描后列出该角色的奇缘星魂参数（写回改的是客户端行对象，内存生效）")}</div>
              <button type="button" class="btn primary small" data-studio-exrank-scan>${studioText("studio.scan_exrank", "扫描奇缘")}</button>
            </div>`;
        }
        const rows = studioExrankRows(detail);
        const header = html`
          <div class="row">
            ${chip(`${studioText("studio.exrank_time", "扫描时间")} ${data.time || "-"}`, "subtle")}
            ${chip(`${studioText("studio.exrank_total", "共")} ${rows.length} ${studioText("studio.exrank_rows", "行")}`, "subtle")}
            <button type="button" class="btn ghost small" data-studio-exrank-scan>${studioText("studio.scan_exrank", "扫描奇缘")}</button>
          </div>`;
        if (!rows.length) {
          return html`${header}<div class="muted small">${studioText("studio.exrank_none", "该角色没有奇缘星魂")}（${studioText("studio.exrank_done", "扫描已完成")}）</div>`;
        }
        return html`
          ${header}
          ${rows.map(row => studioExrankRowHtml(row))}
          <div class="muted small">${studioText("studio.exrank_total", "共")} ${rows.length} ${studioText("studio.exrank_rows", "行")} · 写回改的是客户端行对象 Param（内存生效，重启还原）</div>`;
      }

      function studioExrankRowHtml(row) {
        const raw = row.param_raw || [];
        const originals = row.originals || [];
        const name = row.name || row.name_key || row.desc_key || "-";
        const stateChip = row.has
          ? chip(row.activated ? "已拥有·已激活" : "已拥有·未激活", row.activated ? "good" : "subtle")
          : chip(row.can_activate ? "未拥有 · 可激活" : "未拥有", row.can_activate ? "warn" : "subtle");
        const descText = row.desc ? studioRenderDesc(row.desc, raw, {}) : "（无描述文本）";
        return html`
          <div class="studio-card studio-exrank-row">
            <div class="studio-exrank-head">
              <strong>${name}</strong>
              ${stateChip}
              <span class="mono small muted">${row.name_key}</span>
              ${row.item ? html`<span class="muted small">道具 ${row.item}</span>` : ""}
            </div>
            ${row.extra ? html`<div class="muted small mono">ExtraEffectIDList: ${row.extra}</div>` : ""}
            <div class="studio-desc small" data-studio-exrank-desc="${row.name_key}">${descText}</div>
            ${raw.length ? html`
              <div class="studio-param-list">
                ${raw.map((value, index) => html`
                  <div class="input-row studio-param-row">
                    <span class="mono small studio-param-idx">p${index}</span>
                    <input type="text" class="mono" data-studio-exrank-param="${index}" data-exrank-key="${row.name_key}" value="${value}">
                    <button type="button" class="btn small primary" data-studio-exrank-apply="${index}" data-exrank-key="${row.name_key}">${studioText("studio.write_back", "写回")}</button>
                    <button type="button" class="btn ghost small" data-studio-exrank-restore="${index}" data-exrank-key="${row.name_key}" data-original="${originals[index] ?? value}">${studioText("studio.restore", "还原")}</button>
                  </div>`)}
              </div>`
            : html`<div class="muted small">该奇缘星魂没有可编辑参数（Param 为空）。</div>`}
          </div>`;
      }

      function bindStudioExrankEvents(host, detail) {
        const rows = studioExrankRows(detail);
        studioDescRefresh = () => {
          for (const row of rows) {
            const el = $(`[data-studio-exrank-desc="${row.name_key}"]`, host);
            if (!el) continue;
            const raw = row.param_raw || [];
            if (!row.desc) { el.textContent = "（无描述文本）"; continue; }
            const overrides = {};
            for (const input of $$(`input[data-studio-exrank-param][data-exrank-key="${row.name_key}"]`, host)) {
              const index = Number(input.getAttribute("data-studio-exrank-param"));
              const text = input.value.trim();
              if (!text) continue;
              const n = Number(text);
              if (isFinite(n)) overrides[index] = n;
            }
            el.textContent = studioRenderDesc(row.desc, raw, overrides);
          }
        };
        for (const input of $$("input[data-studio-exrank-param]", host)) {
          input.addEventListener("input", () => { if (studioDescRefresh) studioDescRefresh(); });
        }
        for (const button of $$("[data-studio-exrank-apply]", host)) {
          button.addEventListener("click", async () => {
            const key = button.getAttribute("data-exrank-key") || "";
            const index = Number(button.getAttribute("data-studio-exrank-apply"));
            const row = rows.find(item => item.name_key === key);
            const input = $(`input[data-studio-exrank-param="${index}"][data-exrank-key="${key}"]`, host);
            const value = input ? input.value.trim() : "";
            if (!value) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await api("/admin/api/studio/exrank/apply", {
                method: "POST",
                body: { avatar_id: detail.id, name_key: key, param_index: index, value, label: `${detail.name} 奇缘 ${key} p${index}` }
              });
              if (studioReportRun(data, studioText("studio.exrank_applied", "已写回")) && row) {
                if (!row.param_raw) row.param_raw = [];
                row.param_raw[index] = value;
              }
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-exrank-restore]", host)) {
          button.addEventListener("click", async () => {
            const key = button.getAttribute("data-exrank-key") || "";
            const index = Number(button.getAttribute("data-studio-exrank-restore"));
            const original = button.getAttribute("data-original") || "";
            const row = rows.find(item => item.name_key === key);
            if (!original) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await api("/admin/api/studio/exrank/apply", {
                method: "POST",
                body: { avatar_id: detail.id, name_key: key, param_index: index, value: original, label: `${detail.name} 奇缘 ${key} p${index} 还原` }
              });
              if (studioReportRun(data, studioText("studio.restored", "已还原")) && row) {
                if (!row.param_raw) row.param_raw = [];
                row.param_raw[index] = original;
              }
              fillStudioDetail();
            });
          });
        }
      }

      // ---------------------------------------------------------- light cone tab
      function studioConeSelected(detail) {
        const cones = detail.light_cones || [];
        if (!cones.length) return null;
        let cone = cones.find(item => item.id === studioState.coneId);
        if (!cone) {
          cone = cones[0];
          studioState.coneId = cone.id;
          studioState.coneLevel = 0;
          studioState.conePromo[cone.id] = -1;
        }
        return cone;
      }

      function studioConeLevelOf(cone) {
        const maxLevel = Math.max(1, cone.max_level || 1);
        let level = studioState.coneLevel || 0;
        if (level < 1 || level > maxLevel) level = maxLevel;
        studioState.coneLevel = level;
        return level;
      }

      function studioConePromoOf(cone) {
        const promos = cone.promotions || [];
        let promoIdx = studioState.conePromo[cone.id] ?? -1;
        if (promoIdx < 0) promoIdx = cone.max_promotion || 0;
        return promos.find(item => item.promo === promoIdx) || promos[promos.length - 1] || null;
      }

      function studioConePromoPreview(cone, promo) {
        if (!promo) return "";
        const fieldValue = name => Number((promo.fields || []).find(item => item.field === name)?.value ?? 0) || 0;
        const span = Math.max(0, (promo.max_level || 80) - 1);
        const hp = fieldValue("BaseHP") + fieldValue("BaseHPAdd") * span;
        const atk = fieldValue("BaseAttack") + fieldValue("BaseAttackAdd") * span;
        const def = fieldValue("BaseDefence") + fieldValue("BaseDefenceAdd") * span;
        return `该档满级 Lv${promo.max_level || 80} 预览：生命 ${studioFmt1(hp)} · 攻击 ${studioFmt1(atk)} · 防御 ${studioFmt1(def)}（基础 + 成长 ×(等级-1)）`;
      }

      function studioConeTabHtml(detail) {
        const cones = detail.light_cones || [];
        if (!cones.length) return emptyState(`没有找到命途为「${detail.path_zh || detail.path_key || "-"}」的光锥`);
        const cone = studioConeSelected(detail);
        const maxLevel = Math.max(1, cone.max_level || 1);
        const level = studioConeLevelOf(cone);
        const skillLevels = cone.skill_levels || [];
        const levelRow = skillLevels.find(item => item.level === level) || skillLevels[skillLevels.length - 1] || null;
        const raw = levelRow ? (levelRow.param_raw || []) : [];
        const originals = levelRow ? (levelRow.originals || []) : [];
        const descText = levelRow ? (levelRow.template ? studioRenderDesc(levelRow.template, raw, {}) : "（无描述文本）") : "";
        const promos = cone.promotions || [];
        const promo = studioConePromoOf(cone);
        return html`
          <div class="row studio-skill-pick">
            <select id="studio-cone-select">
              ${cones.map(item => option(item.id, `${item.name}  ·  ${item.rarity}★  (${item.id})`, cone.id))}
            </select>
            <span class="muted small">同命途 ${cones.length} 张 · 技能 ${skillLevels.length} 级 · 突破 ${promos.length} 档</span>
          </div>
          <div class="studio-card">
            <div class="studio-card-head">
              <div class="studio-card-title">${cone.name}</div>
              <div class="row">
                ${chip(`${cone.rarity}★`, "accent")}
                ${chip(cone.path_zh || cone.path_key || "-", "subtle")}
                ${chip(`光锥 ${cone.id}`, "subtle")}
                ${chip(`技能 ${cone.skill_id}`, "subtle")}
                ${cone.skill_name ? chip(cone.skill_name, "subtle") : ""}
                ${chip(`叠影上限 ${cone.max_rank ?? "-"}`, "subtle")}
              </div>
            </div>
            <div class="muted small">技能名与技能等级行来自 EquipmentSkillExcelTable；突破属性来自 EquipmentPromotionExcelTable。</div>
          </div>
          ${skillLevels.length ? html`
            <div class="studio-card">
              <div class="studio-card-head">
                <div class="studio-card-title">光锥技能参数</div>
                <div class="row studio-inline-select">
                  <span class="muted small">等级</span>
                  <select id="studio-cone-level">
                    ${Array.from({ length: maxLevel }, (_, index) => option(index + 1, `Lv ${index + 1}`, level))}
                  </select>
                </div>
              </div>
              ${levelRow ? html`
                <div class="studio-desc small" id="studio-desc-cone">${descText}</div>
                ${raw.length ? html`
                  <div class="studio-param-list">
                    ${raw.map((value, index) => html`
                      <div class="input-row studio-param-row">
                        <span class="mono small studio-param-idx">p${index}</span>
                        <input type="text" class="mono" data-studio-cone-param="${index}" value="${value}">
                        <button type="button" class="btn small primary" data-studio-cone-apply="${index}">${studioText("studio.write_back", "写回")}</button>
                        <button type="button" class="btn ghost small" data-studio-cone-restore="${index}" data-original="${originals[index] ?? value}">${studioText("studio.restore", "还原")}</button>
                      </div>`)}
                  </div>`
                : html`<div class="muted small">该等级没有可编辑参数（ParamList 为空）。</div>`}`
              : html`<div class="muted small">没有找到 Lv${level} 的技能行。</div>`}
            </div>` : ""}
          ${promos.length ? html`
            <div class="studio-card">
              <div class="studio-card-head">
                <div class="studio-card-title">光锥突破属性</div>
                <div class="row studio-inline-select">
                  <span class="muted small">晋阶</span>
                  <select id="studio-cone-promo">
                    ${Array.from({ length: (cone.max_promotion || 0) + 1 }, (_, index) => option(index, `晋阶 ${index}`, promo ? promo.promo : 0))}
                  </select>
                </div>
              </div>
              ${promo ? html`
                <div class="muted small">${studioConePromoPreview(cone, promo)}</div>
                <div class="studio-param-list">
                  ${(promo.fields || []).map(field => html`
                    <div class="studio-field-row">
                      <span class="studio-field-label">${field.label}</span>
                      <input type="text" class="mono" data-studio-cone-field="${field.field}" value="${field.value}">
                      <button type="button" class="btn small primary" data-studio-cone-field-apply="${field.field}">${studioText("studio.write_back", "写回")}</button>
                      <button type="button" class="btn ghost small" data-studio-cone-field-restore="${field.field}" data-original="${field.original}">${studioText("studio.restore", "还原")}</button>
                    </div>`)}
                </div>`
              : html`<div class="muted small">没有找到晋阶 ${cone.max_promotion || 0} 的突破行。</div>`}
            </div>` : ""}`;
      }

      function bindStudioConeEvents(host, detail) {
        const cones = detail.light_cones || [];
        const cone = studioConeSelected(detail);
        if (!cone) return;
        const level = studioConeLevelOf(cone);
        const skillLevels = cone.skill_levels || [];
        const levelRow = skillLevels.find(item => item.level === level) || skillLevels[skillLevels.length - 1] || null;
        const raw = levelRow ? (levelRow.param_raw || []) : [];
        const promo = studioConePromoOf(cone);
        studioDescRefresh = () => {
          const el = $("#studio-desc-cone", host);
          if (!el || !levelRow) return;
          if (!levelRow.template) { el.textContent = "（无描述文本）"; return; }
          el.textContent = studioRenderDesc(levelRow.template, raw, studioReadOverrides(host, "data-studio-cone-param"));
        };
        const coneSelect = $("#studio-cone-select", host);
        if (coneSelect) coneSelect.addEventListener("change", () => {
          const next = Number(coneSelect.value);
          studioState.coneId = next;
          studioState.coneLevel = 0;
          studioState.conePromo[next] = -1;
          fillStudioDetail();
        });
        const levelSelect = $("#studio-cone-level", host);
        if (levelSelect) levelSelect.addEventListener("change", () => {
          studioState.coneLevel = Number(levelSelect.value);
          fillStudioDetail();
        });
        const promoSelect = $("#studio-cone-promo", host);
        if (promoSelect) promoSelect.addEventListener("change", () => {
          studioState.conePromo[cone.id] = Number(promoSelect.value);
          fillStudioDetail();
        });
        for (const input of $$("input[data-studio-cone-param]", host)) {
          input.addEventListener("input", () => { if (studioDescRefresh) studioDescRefresh(); });
        }
        for (const button of $$("[data-studio-cone-apply]", host)) {
          button.addEventListener("click", async () => {
            const index = Number(button.getAttribute("data-studio-cone-apply"));
            const input = $(`input[data-studio-cone-param="${index}"]`, host);
            const value = input ? input.value.trim() : "";
            if (!value) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "EquipmentSkillExcelTable", id: cone.skill_id, level,
                field: "ParamList", index, key_field: "Level", key_value: level, value,
                label: `${cone.name} 技能 Lv${level} p${index}`
              }], `studio_wb_lc_skill_${cone.skill_id}_${level}.lua`);
              if (studioReportRun(data, studioText("studio.written", "已写回")) && levelRow) {
                if (levelRow.param_raw) levelRow.param_raw[index] = value;
              }
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-cone-restore]", host)) {
          button.addEventListener("click", async () => {
            const index = Number(button.getAttribute("data-studio-cone-restore"));
            const original = button.getAttribute("data-original") || "";
            if (!original) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "EquipmentSkillExcelTable", id: cone.skill_id, level,
                field: "ParamList", index, key_field: "Level", key_value: level, value: original,
                label: `${cone.name} 技能 Lv${level} p${index} 还原`
              }], `studio_wb_lc_skill_restore_${cone.skill_id}_${level}.lua`);
              if (studioReportRun(data, studioText("studio.restored", "已还原")) && levelRow) {
                if (levelRow.param_raw) levelRow.param_raw[index] = original;
              }
              fillStudioDetail();
            });
          });
        }
        if (!promo) return;
        for (const button of $$("[data-studio-cone-field-apply]", host)) {
          button.addEventListener("click", async () => {
            const field = button.getAttribute("data-studio-cone-field-apply");
            const input = $(`input[data-studio-cone-field="${field}"]`, host);
            const value = input ? input.value.trim() : "";
            if (!value) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "EquipmentPromotionExcelTable", id: cone.id, field,
                key_field: "Promotion", key_value: promo.promo, value,
                label: `${cone.name} 突破 ${promo.promo} ${field}`
              }], `studio_wb_lc_promo_${cone.id}_${promo.promo}.lua`);
              if (studioReportRun(data, studioText("studio.written", "已写回"))) studioUpdatePromoField(promo, field, value);
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-cone-field-restore]", host)) {
          button.addEventListener("click", async () => {
            const field = button.getAttribute("data-studio-cone-field-restore");
            const original = button.getAttribute("data-original") || "";
            if (!original) { toast(t("studio.value_required"), "warn"); return; }
            await run(button, async () => {
              const data = await studioApplyOps([{
                table: "EquipmentPromotionExcelTable", id: cone.id, field,
                key_field: "Promotion", key_value: promo.promo, value: original,
                label: `${cone.name} 突破 ${promo.promo} ${field} 还原`
              }], `studio_wb_lc_promo_restore_${cone.id}_${promo.promo}.lua`);
              if (studioReportRun(data, studioText("studio.restored", "已还原"))) studioUpdatePromoField(promo, field, original);
              fillStudioDetail();
            });
          });
        }
      }

      // ---------------------------------------------------------- tab events
      function bindStudioTabEvents(host, detail) {
        for (const button of $$("[data-studio-rescan]", host)) {
          button.addEventListener("click", async () => {
            const kind = button.getAttribute("data-studio-rescan") || "text";
            const status = await studioReloadStatus();
            if (!status || !status.client_running) {
              toast(studioText("studio.client_offline", "游戏客户端未运行，无法下发 Lua 脚本"), "warn");
              return;
            }
            await run(button, async () => {
              const data = await api("/admin/api/studio/meta/scan", { method: "POST", body: { kind } });
              toast(data.message || (kind === "text" ? "文本扫描完成" : "元数据扫描完成"), data.updated > 0 ? "good" : "warn");
              studioState.workbench = await api("/admin/api/studio/workbench").catch(() => studioState.workbench);
              studioState.status = await api("/admin/api/studio/status").catch(() => studioState.status);
              fillStudioFilters();
              fillStudioAvatarList();
              await studioReloadDetail();
            });
          });
        }
        for (const button of $$("[data-studio-exrank-scan]", host)) {
          button.addEventListener("click", async () => {
            const status = await studioReloadStatus();
            if (!status || !status.client_running) {
              toast(studioText("studio.client_offline", "游戏客户端未运行，无法下发 Lua 脚本"), "warn");
              return;
            }
            await run(button, async () => {
              const data = await api("/admin/api/studio/exrank/scan", { method: "POST", body: {} });
              studioState.exrank = data;
              studioState.tab = "exrank";
              toast(studioText("studio.exrank_done", "奇缘扫描完成"), "good");
              fillStudioDetail();
            });
          });
        }
        for (const button of $$("[data-studio-output-toggle]", host)) {
          button.addEventListener("click", () => {
            studioState.showOutput = !studioState.showOutput;
            fillStudioDetail();
          });
        }
        switch (studioState.tab) {
          case "trace": bindStudioTraceEvents(host, detail); break;
          case "rank": bindStudioRankEvents(host, detail); break;
          case "skill": bindStudioSkillEvents(host, detail); break;
          case "exrank": bindStudioExrankEvents(host, detail); break;
          case "lc": bindStudioConeEvents(host, detail); break;
          default: bindStudioProfileEvents(host, detail); break;
        }
      }

      function renderStudioWorkbench(root) {
        const status = studioState.status;
        if (!status) { root.innerHTML = String(loadingState()); return; }
        root.innerHTML = String(html`
          ${studioStatusHtml(status)}
          <div class="split studio-split">
            <section class="panel studio-list-panel">
              <div class="panel-head">
                <h3>${t("studio.avatars")}</h3>
                <div class="row">
                  <span class="muted small" id="studio-list-count"></span>
                  <button class="btn ghost small" type="button" data-studio-catalog>${t("studio.refresh_catalog")}</button>
                </div>
              </div>
              <div class="panel-body studio-filters">
                <input id="studio-search" type="search" placeholder="${t("studio.search")}" value="${studioState.filter}">
                <div class="chip-list studio-filter-row" id="studio-filter-element"></div>
                <div class="chip-list studio-filter-row" id="studio-filter-path"></div>
              </div>
              <div class="studio-avatar-list" id="studio-avatar-list"></div>
            </section>
            <section class="panel studio-detail-panel" id="studio-detail"></section>
          </div>`);
        fillStudioFilters();
        fillStudioAvatarList();
        fillStudioDetail();
        on(root, "#studio-search", "input", debounce(event => {
          studioState.filter = event.target.value;
          fillStudioAvatarList();
        }, 140));
        on(root, "[data-studio-catalog]", "click", async event => {
          const button = event.currentTarget;
          await run(button, async () => {
            const data = await api("/admin/api/studio/catalog/refresh", { method: "POST", body: {} });
            toast(t("studio.catalog_done", { rows: data.catalog_rows, tables: data.catalog_tables }), "good");
            studioState.workbench = null;
            studioState.status = null;
            await activateModule("studio", {}, { force: true });
          });
        });
      }

      // ---------------------------------------------------------- studio swap
      registerModule({
        id: "studio-swap",
        icon: ICONS["studio-swap"],
        async load({ force } = {}) {
          if (!studioState.workbench || force) {
            studioState.workbench = await api("/admin/api/studio/workbench").catch(() => null);
          }
          const avatars = studioState.workbench?.avatars || [];
          if (!studioState.swap.avatarId && avatars.length) {
            await studioSwapPickAvatar(avatars[0].id);
          }
        },
        render(root) { renderStudioSwap(root); }
      });

      async function studioSwapPickAvatar(id) {
        const swap = studioState.swap;
        swap.avatarId = id;
        swap.plan = null;
        swap.result = null;
        swap.skills = [];
        swap.oldSkillId = 0;
        swap.newSkillId = 0;
        try {
          const detail = await api(`/admin/api/studio/avatar/${id}`);
          swap.skills = (detail.skills || []).map(skill => ({ id: skill.id, name: skill.name, trigger: (skill.levels?.[0]?.trigger_key) || "" }));
          const first = swap.skills.find(skill => skill.trigger === "Skill01") || swap.skills[0];
          const second = swap.skills.find(skill => skill.trigger === "Skill03") || swap.skills.find(skill => skill !== first);
          swap.oldSkillId = first ? first.id : 0;
          swap.newSkillId = second ? second.id : 0;
        } catch (error) {
          toast(errorMessage(error), "bad");
        }
      }

      function renderStudioSwap(root) {
        const swap = studioState.swap;
        const avatars = studioState.workbench?.avatars || [];
        root.innerHTML = String(html`
          <section class="panel">
            <div class="panel-head">
              <h3>${t("studio.swap_title")}</h3>
              ${chip(t("studio.swap_hint"), "subtle")}
            </div>
            <div class="panel-body">
              <div class="row">
                <select id="studio-swap-avatar">
                  ${avatars.map(avatar => option(avatar.id, `${avatar.id} · ${avatar.name || avatar.en}`, swap.avatarId))}
                </select>
                <select id="studio-swap-old">
                  ${(swap.skills || []).map(skill => option(skill.id, `${skill.id} · ${skill.name} (${skill.trigger || "-"})`, swap.oldSkillId))}
                </select>
                <span class="muted">⇄</span>
                <select id="studio-swap-new">
                  ${(swap.skills || []).map(skill => option(skill.id, `${skill.id} · ${skill.name} (${skill.trigger || "-"})`, swap.newSkillId))}
                </select>
              </div>
              <div class="row">
                <button class="btn small" type="button" id="studio-swap-plan">${t("studio.swap_plan")}</button>
                <button class="btn primary small" type="button" id="studio-swap-apply">${t("studio.swap_apply")}</button>
              </div>
              ${swap.plan ? studioSwapPlanHtml(swap.plan) : ""}
              ${swap.result ? studioSwapResultHtml(swap.result) : ""}
            </div>
          </section>
          ${studioState.lastRun ? studioRunHtml(studioState.lastRun) : ""}`);

        on(root, "#studio-swap-avatar", "change", async event => {
          await studioSwapPickAvatar(Number(event.target.value));
          renderStudioSwap(root);
        });
        on(root, "#studio-swap-old", "change", event => { swap.oldSkillId = Number(event.target.value); });
        on(root, "#studio-swap-new", "change", event => { swap.newSkillId = Number(event.target.value); });
        on(root, "#studio-swap-plan", "click", async event => {
          const button = event.currentTarget;
          await run(button, async () => {
            swap.plan = await api("/admin/api/studio/swap/plan", {
              method: "POST",
              body: { avatar_id: swap.avatarId, old_skill_id: swap.oldSkillId, new_skill_id: swap.newSkillId }
            });
            swap.result = null;
            renderStudioSwap(root);
          });
        });
        on(root, "#studio-swap-apply", "click", async event => {
          const button = event.currentTarget;
          const ok = await confirmDialog({
            title: t("studio.swap_apply"),
            message: t("studio.swap_confirm"),
            requireText: "APPLY",
            danger: true,
            confirmLabel: t("studio.swap_apply")
          });
          if (!ok) return;
          await run(button, async () => {
            swap.result = await api("/admin/api/studio/swap/apply", {
              method: "POST",
              body: { avatar_id: swap.avatarId, old_skill_id: swap.oldSkillId, new_skill_id: swap.newSkillId }
            });
            swap.plan = null;
            toast(t("studio.swap_done"), "good");
            renderStudioSwap(root);
          });
        });
      }

      function studioSwapPlanHtml(plan) {
        return html`
          <div class="kv-grid">
            ${kv(t("studio.swap_trigger"), `${plan.old_trigger || "-"} → ${plan.new_trigger || "-"}`, { mono: true })}
            ${kv(t("studio.swap_hits"), `avatar ${plan.avatar_hits} · tree ${plan.tree_hits}`, { mono: true })}
            ${kv(t("studio.swap_same_slot"), plan.same_slot ? t("studio.yes") : t("studio.no"))}
            ${kv(t("studio.swap_tree"), plan.tree_summary || "-", { mono: true })}
          </div>
          <div class="small muted">${plan.message || ""}</div>
          ${(plan.edits || []).length
            ? html`<div class="table-wrap short"><table>
                <thead><tr><th>Table</th><th>Key</th><th>Offset</th><th>At</th><th>Desc</th></tr></thead>
                <tbody>${plan.edits.map(edit => html`<tr>
                  <td class="mono small">${edit.table}</td>
                  <td class="mono small">${edit.table_key}</td>
                  <td class="mono">${edit.record_offset}</td>
                  <td class="mono">${edit.at_in_record}</td>
                  <td class="small">${edit.desc}</td>
                </tr>`)}</tbody>
              </table></div>`
            : ""}`;
      }

      function studioSwapResultHtml(result) {
        return html`
          <div class="kv-grid">
            ${kv(t("studio.swap_trigger"), `${result.old_trigger || "-"} → ${result.new_trigger || "-"}`, { mono: true })}
            ${kv(t("studio.backup"), result.backup || "-", { mono: true })}
            ${kv(t("studio.swap_verify"), result.verify || "-", { mono: true })}
            ${kv("md5", `${result.new_container_md5 || "-"} / ${result.new_index_md5 || "-"}`, { mono: true })}
          </div>
          <div class="small muted">${result.message || ""}</div>`;
      }

      // ---------------------------------------------------------- studio env
      registerModule({
        id: "studio-env",
        icon: ICONS["studio-env"],
        async load({ force } = {}) {
          if (!studioState.env || force) studioState.env = await api("/admin/api/studio/env").catch(() => null);
          if (studioState.inventory === null) studioState.inventory = await api("/admin/api/studio/inventory").catch(() => null);
        },
        render(root) { renderStudioEnv(root); }
      });

      function renderStudioEnv(root) {
        const env = studioState.env;
        if (!env) { root.innerHTML = String(loadingState()); return; }
        const containers = env.containers || [];
        const inventory = studioState.inventory;
        root.innerHTML = String(html`
          <section class="panel">
            <div class="panel-head">
              <h3>${t("studio.env_title")}</h3>
              <div class="row">
                ${chip(env.usable ? t("studio.env_usable") : t("studio.env_unusable"), env.usable ? "good" : "bad")}
                <button class="btn small" type="button" id="studio-env-refresh">${t("common.refresh")}</button>
                <button class="btn ghost small" type="button" id="studio-env-pick">${t("studio.env_pick")}</button>
              </div>
            </div>
            <div class="panel-body">
              <div class="kv-grid">
                ${kv(t("studio.env_dir"), env.game_dir || "-", { mono: true })}
                ${kv(t("studio.env_source"), env.game_dir_source || "-", { mono: true })}
                ${kv(t("studio.env_pointer"), `${env.pointer_index || "-"} · ${env.pointer_len || 0}`, { mono: true })}
                ${kv(t("studio.env_version"), env.data_version || "-", { mono: true })}
                ${kv(t("studio.env_manifest"), `${env.manifest_status || "-"} · ${env.manifest_hash || "-"}`, { mono: true })}
                ${kv(t("studio.env_config"), env.config_path || "-", { mono: true })}
              </div>
              <h4>${t("studio.env_containers")} <span class="muted small">${containers.length}</span></h4>
              <div class="table-wrap short"><table><tbody>
                ${containers.map(name => html`<tr><td class="mono small">${name}</td></tr>`)}
              </tbody></table></div>
            </div>
          </section>
          <section class="panel">
            <div class="panel-head">
              <h3>${t("studio.inventory")}</h3>
              <span class="muted small">${inventory ? inventory.count : "-"}</span>
            </div>
            <div class="panel-body">
              ${inventory && (inventory.avatars || []).length
                ? html`<div class="table-wrap short"><table>
                    <thead><tr><th>ID</th><th>${t("studio.name")}</th><th>zh</th><th>en</th><th>${t("studio.variant")}</th><th>${t("studio.skills")}</th></tr></thead>
                    <tbody>${inventory.avatars.map(avatar => html`<tr>
                      <td class="mono">${avatar.id}</td>
                      <td class="small">${avatar.label || "-"}</td>
                      <td>${avatar.zh || "-"}</td>
                      <td>${avatar.en || "-"}</td>
                      <td class="mono small">${avatar.variant || "-"}</td>
                      <td class="mono">${avatar.skill_count}</td>
                    </tr>`)}</tbody>
                  </table></div>`
                : emptyState(t("studio.inventory_empty"))}
            </div>
          </section>`);

        on(root, "#studio-env-refresh", "click", async event => {
          const button = event.currentTarget;
          await run(button, async () => {
            studioState.env = await api("/admin/api/studio/env");
            studioState.inventory = await api("/admin/api/studio/inventory").catch(() => null);
            renderStudioEnv(root);
          });
        });
        on(root, "#studio-env-pick", "click", async event => {
          const button = event.currentTarget;
          const dir = await confirmDialog({
            title: t("studio.env_pick"),
            message: t("studio.env_pick_hint"),
            input: true,
            inputLabel: t("studio.env_dir"),
            placeholder: env.game_dir || "",
            value: env.game_dir || "",
            confirmLabel: t("common.confirm")
          });
          if (!dir) return;
          await run(button, async () => {
            const result = await api("/admin/api/studio/env/dir", { method: "POST", body: { dir } });
            toast(result.message || result.game_dir, result.valid ? "good" : "warn");
            studioState.env = await api("/admin/api/studio/env");
            renderStudioEnv(root);
          });
        });
      }

      // ---------------------------------------------------------- studio scripts
      registerModule({
        id: "studio-scripts",
        icon: ICONS["studio-scripts"],
        async load({ force } = {}) {
          if (!studioState.scripts || force) studioState.scripts = await api("/admin/api/studio/scripts").catch(() => null);
        },
        render(root) { renderStudioScripts(root); }
      });

      async function studioOpenScript(name) {
        try {
          const data = await api("/admin/api/studio/script", { query: { name } });
          studioState.scriptName = data.name;
          studioState.scriptContent = data.content || "";
          studioState.scriptDirty = false;
        } catch (error) {
          toast(errorMessage(error), "bad");
        }
      }

      function renderStudioScripts(root) {
        const data = studioState.scripts;
        if (!data) { root.innerHTML = String(loadingState()); return; }
        const scripts = data.scripts || [];
        root.innerHTML = String(html`
          <div class="split">
            <section class="panel">
              <div class="panel-head">
                <h3>${t("studio.scripts_title")}</h3>
                <span class="muted small mono">${data.lua_dir || "-"}</span>
              </div>
              <div class="toolbar">
                <button class="btn small" type="button" id="studio-script-new">${t("studio.script_new")}</button>
                <button class="btn ghost small" type="button" id="studio-script-refresh">${t("common.refresh")}</button>
                <span class="muted small">${data.count}</span>
              </div>
              <div class="table-wrap short">
                ${scripts.length
                  ? html`<table><tbody>${scripts.map(item => html`
                      <tr>
                        <td><button class="btn ghost small block ${item.name === studioState.scriptName ? "primary" : ""}" type="button" data-studio-script="${item.name}">${item.name}</button></td>
                        <td class="mono small muted">${item.size}</td>
                      </tr>`)}</tbody></table>`
                  : emptyState(t("studio.scripts_empty"))}
              </div>
            </section>
            <section class="panel">
              <div class="panel-head">
                <h3>${studioState.scriptName || t("studio.script_new")}</h3>
                <div class="row">
                  <button class="btn small" type="button" id="studio-script-save">${t("studio.script_save")}</button>
                  <button class="btn primary small" type="button" id="studio-script-run">${t("studio.script_run")}</button>
                  <button class="btn danger small" type="button" id="studio-script-delete" ${studioState.scriptName ? "" : "disabled"}>${t("studio.script_delete")}</button>
                </div>
              </div>
              <div class="panel-body">
                <label class="field">
                  <span>${t("studio.script_name")}</span>
                  <input id="studio-script-name" type="text" value="${studioState.scriptName}" placeholder="probe_xxx.lua" autocomplete="off">
                </label>
                <label class="field">
                  <span>${t("studio.script_content")}</span>
                  <textarea id="studio-script-content" class="mono" rows="16" spellcheck="false">${studioState.scriptContent}</textarea>
                </label>
              </div>
            </section>
          </div>
          ${studioState.lastRun ? studioRunHtml(studioState.lastRun) : ""}`);

        on(root, "#studio-script-content", "input", event => {
          studioState.scriptContent = event.target.value;
          studioState.scriptDirty = true;
        });
        on(root, "#studio-script-name", "input", event => {
          studioState.scriptName = event.target.value.trim();
        });
        on(root, "#studio-script-new", "click", () => {
          studioState.scriptName = "";
          studioState.scriptContent = "";
          studioState.scriptDirty = false;
          renderStudioScripts(root);
        });
        on(root, "#studio-script-refresh", "click", async event => {
          const button = event.currentTarget;
          await run(button, async () => {
            studioState.scripts = await api("/admin/api/studio/scripts");
            renderStudioScripts(root);
          });
        });
        for (const button of $$("[data-studio-script]", root)) {
          button.addEventListener("click", async () => {
            await studioOpenScript(button.dataset.studioScript);
            renderStudioScripts(root);
          });
        }
        on(root, "#studio-script-save", "click", async event => {
          const button = event.currentTarget;
          const name = studioState.scriptName.trim();
          if (!name) { toast(t("studio.script_name_required"), "warn"); return; }
          await run(button, async () => {
            const data = await api("/admin/api/studio/script", {
              method: "PUT",
              query: { name },
              body: { content: studioState.scriptContent }
            });
            studioState.scriptName = data.name;
            studioState.scriptDirty = false;
            studioState.scripts = await api("/admin/api/studio/scripts");
            toast(t("studio.script_saved", { name: data.name }), "good");
            renderStudioScripts(root);
          });
        });
        on(root, "#studio-script-run", "click", async event => {
          const button = event.currentTarget;
          const name = studioState.scriptName.trim();
          if (!name) { toast(t("studio.script_name_required"), "warn"); return; }
          await run(button, async () => {
            studioState.lastRun = await api("/admin/api/studio/script/run", {
              method: "POST",
              body: { name, timeout_ms: 15000 }
            });
            renderStudioScripts(root);
          });
        });
        on(root, "#studio-script-delete", "click", async event => {
          const button = event.currentTarget;
          const name = studioState.scriptName.trim();
          if (!name) return;
          const ok = await confirmDialog({
            title: t("studio.script_delete"),
            message: t("studio.script_delete_confirm", { name }),
            danger: true,
            confirmLabel: t("common.delete")
          });
          if (!ok) return;
          await run(button, async () => {
            await api("/admin/api/studio/script", { method: "DELETE", query: { name } });
            studioState.scriptName = "";
            studioState.scriptContent = "";
            studioState.scripts = await api("/admin/api/studio/scripts");
            toast(t("studio.script_deleted"), "good");
            renderStudioScripts(root);
          });
        });
      }

      // ---------------------------------------------------------- studio receipts
      registerModule({
        id: "studio-receipts",
        icon: ICONS["studio-receipts"],
        async load({ force } = {}) {
          if (!studioState.receipts || force) studioState.receipts = await api("/admin/api/studio/receipts").catch(() => null);
          if (!studioState.backups || force) studioState.backups = await api("/admin/api/studio/backups").catch(() => null);
        },
        render(root) { renderStudioReceipts(root); }
      });

      function renderStudioReceipts(root) {
        const data = studioState.receipts;
        if (!data) { root.innerHTML = String(loadingState()); return; }
        const receipts = data.receipts || [];
        const backups = studioState.backups?.backups || [];
        root.innerHTML = String(html`
          <div class="split">
            <section class="panel">
              <div class="panel-head">
                <h3>${t("studio.receipts_title")}</h3>
                <span class="muted small mono">${data.dir || "-"}</span>
              </div>
              <div class="toolbar">
                <button class="btn ghost small" type="button" id="studio-receipts-refresh">${t("common.refresh")}</button>
                <span class="muted small">${data.count}</span>
              </div>
              <div class="table-wrap short">
                ${receipts.length
                  ? html`<table><tbody>${receipts.map(item => html`
                      <tr>
                        <td><button class="btn ghost small block ${item.name === studioState.receiptName ? "primary" : ""}" type="button" data-studio-receipt="${item.name}">${item.name}</button></td>
                        <td class="mono small muted">${item.size}</td>
                        <td class="mono small muted">${fmt.relative(item.modified)}</td>
                      </tr>`)}</tbody></table>`
                  : emptyState(t("studio.receipts_empty"))}
              </div>
            </section>
            <section class="panel">
              <div class="panel-head">
                <h3>${studioState.receiptName || t("studio.receipt")}</h3>
                <div class="row">
                  <button class="btn danger small" type="button" id="studio-receipt-delete" ${studioState.receiptName ? "" : "disabled"}>${t("common.delete")}</button>
                </div>
              </div>
              <div class="panel-body">
                ${studioState.receiptContent !== null
                  ? html`<pre class="mono small pre-wrap">${studioState.receiptContent}</pre>`
                  : emptyState(t("studio.receipt_pick"))}
              </div>
            </section>
          </div>
          <section class="panel">
            <div class="panel-head">
              <h3>${t("studio.backups_title")}</h3>
              <span class="muted small">${backups.length}</span>
            </div>
            <div class="panel-body">
              ${backups.length
                ? html`<div class="table-wrap short"><table>
                    <thead><tr><th>${t("studio.backup")}</th><th>${t("studio.summary")}</th><th>${t("studio.time")}</th><th></th></tr></thead>
                    <tbody>${backups.map(item => html`<tr>
                      <td class="mono small">${item.name}</td>
                      <td class="small">${item.summary || "-"}</td>
                      <td class="mono small muted">${fmt.unix(item.time)}</td>
                      <td class="row-actions"><button class="btn ghost small" type="button" data-studio-backup="${item.name}">${t("studio.backups_restore")}</button></td>
                    </tr>`)}</tbody>
                  </table></div>`
                : emptyState(t("studio.backups_none"))}
            </div>
          </section>`);

        on(root, "#studio-receipts-refresh", "click", async event => {
          const button = event.currentTarget;
          await run(button, async () => {
            studioState.receipts = await api("/admin/api/studio/receipts");
            studioState.backups = await api("/admin/api/studio/backups").catch(() => null);
            renderStudioReceipts(root);
          });
        });
        for (const button of $$("[data-studio-receipt]", root)) {
          button.addEventListener("click", async () => {
            const name = button.dataset.studioReceipt;
            try {
              const data = await api("/admin/api/studio/receipt", { query: { name } });
              studioState.receiptName = data.name;
              studioState.receiptContent = data.content || "";
              renderStudioReceipts(root);
            } catch (error) {
              toast(errorMessage(error), "bad");
            }
          });
        }
        on(root, "#studio-receipt-delete", "click", async event => {
          const button = event.currentTarget;
          const name = studioState.receiptName;
          if (!name) return;
          const ok = await confirmDialog({
            title: t("common.delete"),
            message: t("studio.receipt_delete_confirm", { name }),
            danger: true,
            confirmLabel: t("common.delete")
          });
          if (!ok) return;
          await run(button, async () => {
            await api("/admin/api/studio/receipt", { method: "DELETE", query: { name } });
            studioState.receiptName = "";
            studioState.receiptContent = null;
            studioState.receipts = await api("/admin/api/studio/receipts");
            renderStudioReceipts(root);
          });
        });
        for (const button of $$("[data-studio-backup]", root)) {
          button.addEventListener("click", async () => {
            const name = button.dataset.studioBackup;
            const ok = await confirmDialog({
              title: t("studio.backups_restore"),
              message: t("studio.backups_confirm", { name }),
              requireText: "RESTORE",
              danger: true,
              confirmLabel: t("studio.backups_restore")
            });
            if (!ok) return;
            await run(button, async () => {
              const result = await api("/admin/api/studio/backups/restore", { method: "POST", body: { name } });
              toast(result.message || result.name, "good");
              studioState.backups = await api("/admin/api/studio/backups").catch(() => null);
              renderStudioReceipts(root);
            });
          });
        }
      }

      // ---------------------------------------------------------- studio ai
      registerModule({
        id: "studio-ai",
        icon: ICONS["studio-ai"],
        load() { },
        render(root) { renderStudioAi(root); }
      });

      function renderStudioAi(root) {
        const ai = studioState.ai;
        const reply = ai.reply;
        root.innerHTML = String(html`
          <section class="panel">
            <div class="panel-head">
              <h3>${t("studio.ai_title")}</h3>
              <button class="btn ghost small" type="button" id="studio-ai-clear">${t("studio.ai_clear")}</button>
            </div>
            <div class="panel-body">
              <div id="studio-ai-log">
                ${ai.messages.length
                  ? ai.messages.map(message => html`
                      <div class="panel">
                        <div class="panel-head"><h3>${message.role === "user" ? t("studio.ai_you") : t("studio.ai_assistant")}</h3></div>
                        <div class="panel-body"><pre class="mono small pre-wrap">${message.content}</pre></div>
                      </div>`)
                  : emptyState(t("studio.ai_empty"))}
              </div>
              <label class="field">
                <span>${t("studio.ai_prompt")}</span>
                <textarea id="studio-ai-input" rows="3" placeholder="${t("studio.ai_placeholder")}" ${ai.busy ? "disabled" : ""}></textarea>
              </label>
              <div class="row">
                <button class="btn primary" type="button" id="studio-ai-send" ${ai.busy ? "disabled" : ""}>${ai.busy ? t("studio.ai_thinking") : t("studio.ai_send")}</button>
              </div>
            </div>
          </section>
          ${reply
            ? html`
              <section class="panel">
                <div class="panel-head">
                  <h3>${t("studio.ai_result")}</h3>
                  <div class="row">
                    <button class="btn primary small" type="button" id="studio-ai-apply" ${(reply.ops || []).length ? "" : "disabled"}>${t("studio.ai_apply")}</button>
                  </div>
                </div>
                <div class="panel-body">
                  <pre class="mono small pre-wrap">${reply.reply || ""}</pre>
                  ${(reply.problems || []).length
                    ? html`<div class="field-error">${reply.problems.join(" · ")}</div>`
                    : ""}
                  ${(reply.ops || []).length
                    ? html`<div class="table-wrap short"><table>
                        <thead><tr><th>Table</th><th>ID</th><th>Level</th><th>Field</th><th>Index</th><th>Value</th></tr></thead>
                        <tbody>${reply.ops.map(op => html`<tr>
                          <td class="mono small">${op.table}</td>
                          <td class="mono">${op.id}</td>
                          <td class="mono">${op.level}</td>
                          <td class="mono">${op.field}</td>
                          <td class="mono">${op.index}</td>
                          <td class="mono small">${op.value}</td>
                        </tr>`)}</tbody>
                      </table></div>`
                    : ""}
                  ${reply.script ? html`<pre class="mono small pre-wrap">${reply.script}</pre>` : ""}
                </div>
              </section>`
            : ""}
          ${studioState.lastRun ? studioRunHtml(studioState.lastRun) : ""}`);

        on(root, "#studio-ai-send", "click", async () => {
          const input = $("#studio-ai-input", root);
          const text = input ? input.value.trim() : "";
          if (!text) return;
          const history = ai.messages.slice(-10).map(message => ({ role: message.role, content: message.content }));
          ai.messages.push({ role: "user", content: text });
          ai.busy = true;
          renderStudioAi(root);
          try {
            const data = await api("/admin/api/studio/ai/chat", { method: "POST", body: { message: text, history } });
            ai.reply = data;
            ai.messages.push({ role: "assistant", content: data.reply || "" });
          } catch (error) {
            toast(errorMessage(error), "bad");
          } finally {
            ai.busy = false;
            renderStudioAi(root);
          }
        });
        on(root, "#studio-ai-apply", "click", async event => {
          const button = event.currentTarget;
          if (!reply || !(reply.ops || []).length) return;
          await run(button, async () => {
            studioState.lastRun = await api("/admin/api/studio/ai/apply", {
              method: "POST",
              body: { ops: reply.ops }
            });
            toast(t("studio.ai_applied"), "good");
            renderStudioAi(root);
          });
        });
        on(root, "#studio-ai-clear", "click", () => {
          ai.messages = [];
          ai.reply = null;
          renderStudioAi(root);
        });
      }

""";
    }
}

