namespace March7thHoney.WebServer.Pages;

public static partial class AdminPageScripts
{
    private static string WorkbenchModule()
    {
        return """
      // ============================================================ workbench
      // 战斗工作台：实时读取当前战斗中每个角色的 SkillDataList，按条目动态渲染编辑项。
      // 状态来自 GET /admin/api/workbench/state（客户端 Lua 探测），写回/互换走 POST /admin/api/workbench/apply。
      // 轮询只刷新状态条与角色列表；选中角色的技能签名变化时才重画详情，避免打断输入。
      ICONS["workbench"] = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="16" rx="2"/><path d="M3 9h18"/><path d="M9 9v11"/><path d="M12.5 12.5h5"/><path d="M12.5 15.5h5"/></svg>';

      const workbenchState = {
        data: null,
        selected: null,
        enums: {},
        busy: false,
        sig: "",
        snapshot: {},
        error: null
      };

      function wbText(key, fallback) {
        const value = t(key);
        return value === key ? fallback : value;
      }

      registerModule({
        id: "workbench",
        icon: ICONS.workbench,
        poll: 5000,
        async load({ force }) {
          await wbRefresh({ silent: false, resetSnapshot: true });
        },
        async tick() {
          if (workbenchState.busy) return;
          await wbRefresh({ silent: true });
        },
        render(root) {
          wbRender(root);
        }
      });

      async function wbRefresh({ silent = false, resetSnapshot = false } = {}) {
        if (workbenchState.busy) return;
        workbenchState.busy = true;
        try {
          const data = await api("/admin/api/workbench/state");
          workbenchState.data = data;
          workbenchState.enums = data?.enums || {};
          workbenchState.error = null;
          wbCaptureSnapshot(data, resetSnapshot);
          const chars = data?.characters || [];
          if (!workbenchState.selected || !chars.some(item => item.entity === workbenchState.selected)) {
            workbenchState.selected = chars[0]?.entity || null;
          }
          const nextSig = wbSkillSig();
          if (silent) {
            wbRenderStatus();
            wbRenderList();
            if (nextSig !== workbenchState.sig) {
              workbenchState.sig = nextSig;
              wbRenderDetail();
            }
          } else {
            workbenchState.sig = nextSig;
          }
        } catch (error) {
          workbenchState.error = errorMessage(error);
        } finally {
          workbenchState.busy = false;
        }
      }

      function wbCaptureSnapshot(data, reset) {
        const snap = reset ? {} : { ...workbenchState.snapshot };
        for (const character of (data?.characters || [])) {
          if (!reset && snap[character.entity]) continue;
          const per = {};
          for (const skill of (character.skills || [])) {
            per[skill.index] = {
              SkillTriggerKey: skill.triggerKey || "",
              SkillType: skill.skillType || "",
              UseType: skill.useType || ""
            };
          }
          snap[character.entity] = per;
        }
        workbenchState.snapshot = snap;
      }

      function wbSelected() {
        const chars = workbenchState.data?.characters || [];
        return chars.find(item => item.entity === workbenchState.selected) || null;
      }

      function wbSkillSig() {
        const character = wbSelected();
        if (!character) return "";
        return (character.skills || [])
          .map(skill => [skill.index, skill.configId, skill.triggerKey, skill.configName, skill.skillType, skill.useType, skill.uiSkillIndex, skill.ctrlType, skill.usable, skill.visible].join(":"))
          .join("|");
      }

      function wbRender(root) {
        setModuleActions(html`<button class="btn ghost small" type="button" id="wb-refresh">${t("shell.refresh")}</button>`);
        root.innerHTML = String(html`
          <div id="wb-status" class="stack"></div>
          <div id="wb-empty"></div>
          <div id="wb-main" class="split studio-split" style="display:none">
            <section class="panel studio-list-panel">
              <div class="panel-head"><h3>${wbText("workbench.characters", "战斗角色")}</h3><span class="muted small" id="wb-char-count"></span></div>
              <div class="panel-body">
                <div class="studio-avatar-list" id="wb-char-list"></div>
              </div>
            </section>
            <section class="panel studio-detail-panel" id="wb-detail"></section>
          </div>`);
        wbRenderStatus();
        wbRenderList();
        wbRenderDetail();
        $("#wb-refresh")?.addEventListener("click", () => activateModule("workbench", state.moduleParams, { force: true }));
        wbBindEvents(root);
      }

      // 事件委托绑定在模块根节点上，只绑一次：列表与技能卡每次 tick 都会重绘，直接绑在子元素上会丢。
      function wbBindEvents(root) {
        if (!root || root.__wbBound) return;
        root.__wbBound = true;
        root.addEventListener("click", event => {
          const target = event.target instanceof Element ? event.target : null;
          if (!target) return;
          const charButton = target.closest("[data-wb-char]");
          if (charButton) {
            const entity = charButton.getAttribute("data-wb-char");
            if (!entity) return;
            workbenchState.selected = entity;
            workbenchState.sig = wbSkillSig();
            wbRenderList();
            wbRenderDetail();
            return;
          }
          const applyButton = target.closest("[data-wb-apply]");
          if (applyButton) {
            const index = Number(applyButton.getAttribute("data-wb-index"));
            const field = applyButton.getAttribute("data-wb-apply");
            const card = applyButton.closest("[data-wb-skill]");
            const input = card ? $(`[data-wb-input="${field}"]`, card) : null;
            const value = input ? String(input.value || "").trim() : "";
            if (!value) { toast(wbText("workbench.value_required", "值不能为空"), "warn"); return; }
            wbApply(applyButton, {
              entity: workbenchState.selected,
              ops: [{
                index, field, value,
                expect_trigger: applyButton.getAttribute("data-expect-trig") || "",
                expect_cfg: applyButton.getAttribute("data-expect-cfg") || ""
              }],
              swaps: []
            });
            return;
          }
          const restoreButton = target.closest("[data-wb-restore]");
          if (restoreButton) {
            const index = Number(restoreButton.getAttribute("data-wb-index"));
            const field = restoreButton.getAttribute("data-wb-restore");
            const value = restoreButton.getAttribute("data-wb-value") || "";
            if (!value) { toast(wbText("workbench.no_baseline", "没有可还原的基准值"), "warn"); return; }
            wbApply(restoreButton, {
              entity: workbenchState.selected,
              ops: [{
                index, field, value,
                expect_trigger: restoreButton.getAttribute("data-expect-trig") || "",
                expect_cfg: restoreButton.getAttribute("data-expect-cfg") || ""
              }],
              swaps: []
            });
            return;
          }
          const swapButton = target.closest("[data-wb-swap]");
          if (swapButton) {
            const index = Number(swapButton.getAttribute("data-wb-index"));
            const card = swapButton.closest("[data-wb-skill]");
            const select = card ? $('[data-wb-input="swap"]', card) : null;
            const swapTarget = Number(select?.value ?? -1);
            if (!Number.isInteger(swapTarget) || swapTarget < 0 || swapTarget === index) {
              toast(wbText("workbench.pick_swap_target", "请选择要互换的技能"), "warn");
              return;
            }
            const character = wbSelected();
            const a = character?.skills?.find(item => item.index === index);
            const b = character?.skills?.find(item => item.index === swapTarget);
            if (!a || !b) { toast(wbText("workbench.stale", "技能数据已变化，请刷新"), "bad"); return; }
            wbApply(swapButton, {
              entity: workbenchState.selected,
              ops: [],
              swaps: [{
                a: index, b: swapTarget,
                expect_a_trigger: a.triggerKey || "", expect_a_cfg: a.configName || "",
                expect_b_trigger: b.triggerKey || "", expect_b_cfg: b.configName || ""
              }]
            });
          }
        });
      }

      function wbRenderStatus() {
        const host = $("#wb-status");
        if (!host) return;
        const data = workbenchState.data;
        if (!data) {
          host.innerHTML = String(html`<section class="panel">${emptyState(workbenchState.error || wbText("workbench.loading", "正在读取战斗状态…"))}</section>`);
          return;
        }
        const chars = data.characters || [];
        const stateLabel = data.ok
          ? (data.inBattle ? wbText("workbench.in_battle", "战斗中") : wbText("workbench.out_battle", "未在战斗"))
          : wbText("workbench.unavailable_short", "不可用");
        const stateKind = data.ok ? (data.inBattle ? "good" : "warn") : "bad";
        host.innerHTML = String(html`
          <section class="panel">
            <div class="panel-body">
              <div class="metric-grid compact">
                ${metric(wbText("workbench.metric_state", "状态"), stateLabel, { kind: stateKind })}
                ${metric(wbText("workbench.metric_turn", "回合状态"), data.turnState || "—")}
                ${metric(wbText("workbench.metric_caster", "行动者"), data.caster || "—")}
                ${metric(wbText("workbench.metric_chars", "识别角色"), String(chars.length))}
              </div>
              ${data.message ? html`<p class="muted small">${data.message}</p>` : ""}
              ${workbenchState.error ? html`<p class="muted small">${workbenchState.error}</p>` : ""}
            </div>
          </section>`);
      }

      function wbRenderList() {
        const data = workbenchState.data;
        const main = $("#wb-main");
        const empty = $("#wb-empty");
        const list = $("#wb-char-list");
        if (!main || !empty || !list) return;
        const ready = !!data && data.ok && data.inBattle;
        main.style.display = ready ? "" : "none";
        empty.innerHTML = "";
        if (!ready) {
          if (!data) {
            empty.innerHTML = String(html`<section class="panel">${emptyState(workbenchState.error || wbText("workbench.loading", "正在读取战斗状态…"))}</section>`);
          } else if (!data.ok) {
            empty.innerHTML = String(html`<section class="panel">${emptyState(data.message || wbText("workbench.unavailable", "无法读取战斗状态（客户端离线或未在战斗）"))}</section>`);
          } else {
            empty.innerHTML = String(html`<section class="panel">${emptyState(wbText("workbench.not_in_battle", "当前不在战斗中。进入战斗后点击刷新。"))}</section>`);
          }
          return;
        }
        const chars = data.characters || [];
        const count = $("#wb-char-count");
        if (count) count.textContent = chars.length ? String(chars.length) : "";
        if (!chars.length) {
          list.innerHTML = String(emptyState(wbText("workbench.no_characters", "当前战斗中没有可识别的角色")));
          return;
        }
        list.innerHTML = chars.map(character => {
          const active = character.entity === workbenchState.selected;
          const icon = character.avatarId > 0
            ? html`<img class="studio-icon studio-avatar-icon" src="/admin/api/studio/icon?kind=avatar&id=${character.avatarId}&token=${encodeURIComponent(state.token || "")}" alt="" onerror="this.style.display='none'">`
            : "";
          const sub = [character.nameEn || "", character.entity, `${character.skillCount || 0} 技能`].filter(Boolean).join(" · ");
          return html`<button type="button" class="studio-avatar-item ${active ? "active" : ""}" data-wb-char="${character.entity}">
            ${icon}
            <span class="studio-avatar-text">
              <span class="studio-avatar-name">${character.displayName || character.nameEn || character.entity}</span>
              <span class="studio-avatar-sub">${sub}</span>
            </span>
          </button>`;
        }).join("");
      }

      function wbRenderDetail() {
        const host = $("#wb-detail");
        if (!host) return;
        const data = workbenchState.data;
        const character = wbSelected();
        if (!data || !data.ok || !data.inBattle || !character) {
          host.innerHTML = String(emptyState(wbText("workbench.pick_character", "选择左侧角色查看技能")));
          return;
        }
        const skills = character.skills || [];
        const header = html`
          <div class="panel-head">
            <div>
              <h3>${character.displayName || character.nameEn || character.entity}</h3>
              <p class="muted small">${character.entity} · ${character.nameEn || ""} · ${skills.length} 条技能</p>
            </div>
            <span class="chip-list">
              ${chip(wbText("workbench.live", "实时"), "accent")}
              ${character.avatarId > 0 ? chip(`Avatar ${character.avatarId}`, "subtle") : ""}
            </span>
          </div>`;
        const cards = skills.length
          ? skills.map(skill => wbSkillCard(character, skill, skills))
          : [emptyState(wbText("workbench.no_skills", "该角色没有技能条目"))];
        host.innerHTML = String(html`${header}<div class="panel-body stack">${cards}</div>`);
      }

      function wbSkillCard(character, skill, all) {
        const category = wbCategory(skill);
        const baseline = workbenchState.snapshot?.[character.entity]?.[skill.index] || {};
        const otherSkills = all.filter(item => item.index !== skill.index);
        const swapOptions = otherSkills.length
          ? raw(otherSkills.map(item => String(option(item.index, `#${item.index} ${item.triggerKey || "—"} · ${item.configName || "—"}`, ""))).join(""))
          : raw(String(option("", "—", "")));
        const triggerInput = html`<input type="text" class="mono" data-wb-input="SkillTriggerKey" data-wb-index="${skill.index}" value="${skill.triggerKey || ""}" placeholder="${baseline.SkillTriggerKey || ""}">`;
        const typeInput = skill.skillType
          ? html`<select data-wb-input="SkillType" data-wb-index="${skill.index}">${wbEnumOptions("skilltype", skill.skillType)}</select>`
          : html`<input type="text" class="mono" data-wb-input="SkillType" data-wb-index="${skill.index}" value="">`;
        const useInput = skill.useType
          ? html`<select data-wb-input="UseType" data-wb-index="${skill.index}">${wbEnumOptions("usetype", skill.useType)}</select>`
          : html`<input type="text" class="mono" data-wb-input="UseType" data-wb-index="${skill.index}" value="">`;
        return html`
          <div class="studio-card wb-skill-card" data-wb-skill="${skill.index}">
            <div class="studio-card-head">
              <div class="studio-card-title">#${skill.index} · ${skill.triggerKey || "—"} · ${skill.configName || "—"}</div>
              <div class="row wb-badge-row">
                ${chip(category, "accent")}
                ${skill.skillType ? chip(skill.skillType, "subtle") : ""}
                ${skill.uiSkillIndex ? chip(`UI ${skill.uiSkillIndex}`, "subtle") : ""}
                ${skill.ctrlType ? chip(skill.ctrlType, "subtle") : ""}
                ${skill.attackType ? chip(skill.attackType, "subtle") : ""}
                ${skill.skillEffect ? chip(skill.skillEffect, "subtle") : ""}
                ${skill.usable === false ? chip(wbText("workbench.unusable", "不可用"), "warn") : ""}
                ${skill.visible === false ? chip(wbText("workbench.hidden", "不可见"), "warn") : ""}
              </div>
            </div>
            <div class="studio-skill-fields">
              <div class="studio-skill-field">
                <span class="studio-field-label">${wbText("workbench.trigger_key", "触发键")}</span>
                <div class="studio-field-row">
                  ${triggerInput}
                  <button type="button" class="btn small primary" data-wb-apply="SkillTriggerKey" data-wb-index="${skill.index}" data-expect-trig="${skill.triggerKey || ""}" data-expect-cfg="${skill.configName || ""}">${wbText("workbench.write_back", "写回")}</button>
                  <button type="button" class="btn ghost small" data-wb-restore="SkillTriggerKey" data-wb-index="${skill.index}" data-wb-value="${baseline.SkillTriggerKey || ""}" data-expect-trig="${skill.triggerKey || ""}" data-expect-cfg="${skill.configName || ""}" ${baseline.SkillTriggerKey ? "" : "disabled"}>${wbText("workbench.restore", "还原")}</button>
                </div>
              </div>
              <div class="studio-skill-field">
                <span class="studio-field-label">${wbText("workbench.skill_type", "技能类型")}</span>
                <div class="studio-field-row">
                  ${typeInput}
                  <button type="button" class="btn small primary" data-wb-apply="SkillType" data-wb-index="${skill.index}" data-expect-trig="${skill.triggerKey || ""}" data-expect-cfg="${skill.configName || ""}" ${skill.configName ? "" : "disabled"}>${wbText("workbench.write_back", "写回")}</button>
                  <button type="button" class="btn ghost small" data-wb-restore="SkillType" data-wb-index="${skill.index}" data-wb-value="${baseline.SkillType || ""}" data-expect-trig="${skill.triggerKey || ""}" data-expect-cfg="${skill.configName || ""}" ${baseline.SkillType && skill.configName ? "" : "disabled"}>${wbText("workbench.restore", "还原")}</button>
                </div>
              </div>
              <div class="studio-skill-field">
                <span class="studio-field-label">${wbText("workbench.use_type", "使用类型")}</span>
                <div class="studio-field-row">
                  ${useInput}
                  <button type="button" class="btn small primary" data-wb-apply="UseType" data-wb-index="${skill.index}" data-expect-trig="${skill.triggerKey || ""}" data-expect-cfg="${skill.configName || ""}" ${skill.configName ? "" : "disabled"}>${wbText("workbench.write_back", "写回")}</button>
                  <button type="button" class="btn ghost small" data-wb-restore="UseType" data-wb-index="${skill.index}" data-wb-value="${baseline.UseType || ""}" data-expect-trig="${skill.triggerKey || ""}" data-expect-cfg="${skill.configName || ""}" ${baseline.UseType && skill.configName ? "" : "disabled"}>${wbText("workbench.restore", "还原")}</button>
                </div>
              </div>
              <div class="studio-skill-field">
                <span class="studio-field-label">${wbText("workbench.swap", "与另一条互换")}</span>
                <div class="studio-field-row">
                  <select data-wb-input="swap" data-wb-index="${skill.index}">${swapOptions}</select>
                  <button type="button" class="btn small" data-wb-swap="1" data-wb-index="${skill.index}" ${otherSkills.length ? "" : "disabled"}>${wbText("workbench.swap_action", "互换")}</button>
                </div>
              </div>
            </div>
            <div class="muted small wb-muted">${skill.configName ? `配置 ${skill.configName}${skill.entryAbility ? ` · 技能 ${skill.entryAbility}` : ""}` : wbText("workbench.no_config", "该条目没有技能配置（Config 为空）")}</div>
          </div>`;
      }

      function wbEnumOptions(kind, current) {
        const names = workbenchState.enums?.[kind] || [];
        if (!names.length) {
          return raw(String(option(current || "", current || "—", current || "")));
        }
        const all = names.includes(current) || !current ? names : [current, ...names];
        return raw(all.map(name => String(option(name, name, current))).join(""));
      }

      function wbCategory(skill) {
        const ui = skill.uiSkillIndex || "";
        const ctrl = skill.ctrlType || "";
        if (ui === "Attack" || ctrl === "ControlSkill01") return wbText("workbench.cat_attack", "普攻");
        if (ui === "Skill" || ctrl === "ControlSkill02") return wbText("workbench.cat_skill", "战技");
        if (ui === "Ultra" || ctrl === "ControlSkill03") return wbText("workbench.cat_ultra", "终结技");
        const type = skill.skillType || "";
        if (type === "Normal") return wbText("workbench.cat_attack", "普攻");
        if (type === "Skill") return wbText("workbench.cat_skill", "战技");
        if (type === "Ultra") return wbText("workbench.cat_ultra", "终结技");
        if (type === "Passive") return wbText("workbench.cat_passive", "被动");
        if (type === "Maze") return wbText("workbench.cat_maze", "迷宫");
        return wbText("workbench.cat_other", "其他");
      }

      async function wbApply(button, payload) {
        return run(button, async () => {
          const data = await api("/admin/api/workbench/apply", { method: "POST", body: payload });
          if (data?.ok) {
            toast(wbText("workbench.applied", "已写回"), "good");
          } else {
            toast(data?.error || wbText("workbench.apply_failed", "写回失败"), "bad");
          }
          await wbRefresh({ silent: true });
          workbenchState.sig = wbSkillSig();
          wbRenderStatus();
          wbRenderList();
          wbRenderDetail();
          return data;
        });
      }
      """;
    }
}
