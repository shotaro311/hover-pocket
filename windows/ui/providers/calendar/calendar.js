import { renderWeather } from "./weather.js";
const styleHref = "./providers/calendar/calendar.css";

const monthLifetimeMs = 60_000;

export function renderCalendarProvider(context) {
  ensureStyle(styleHref);
  let cachedState = null;
  let disposed = false;
  let detailMode = "browse";
  let revision = 0;
  let navigationTimer;
  let saving = false;
  let previewFrame;
  let previewDate;
  let selectedButton;
  const root = document.createElement("section");
  root.className = "hp-calendar";
  root.innerHTML = `
    <div class="hp-calendar-schedule" data-schedule>
      <section class="hp-calendar-month-pane" data-month-pane>
        <header class="hp-calendar-month-header">
          <button type="button" data-prev aria-label="${localize(context.state, "前の月", "Previous month")}">‹</button>
          <strong data-month></strong>
          <button type="button" data-today>${localize(context.state, "今日", "Today")}</button>
          <button type="button" data-next aria-label="${localize(context.state, "次の月", "Next month")}">›</button>
        </header>
        <div class="hp-calendar-grid" data-grid></div>
        <div class="hp-calendar-load-status" data-load-status></div>
      </section>
      <div class="hp-calendar-divider" aria-hidden="true"></div>
      <aside class="hp-calendar-detail" data-detail></aside>
    </div>
    <section class="hp-calendar-connection" data-connection hidden>
      <div class="hp-calendar-connection-icon" aria-hidden="true">▣</div>
      <strong data-connection-title></strong>
      <p data-connection-message></p>
      <button type="button" data-auth></button>
      <div data-setup></div>
    </section>
  `;
  context.container.append(root);
  const weatherElement = document.createElement("section");
  root.append(weatherElement);
  const weather = renderWeather(weatherElement, context);
  const resizeObserver = new ResizeObserver(([entry]) => {
    const { width, height } = entry.contentRect;
    if (!width || !height) return;
    const compact = width < 560 || height < 330;
    const gap = compact ? 3 : 4;
    const paneGap = compact ? 9 : 14;
    const weatherHeight = compact ? 92 : 108;
    const desiredWidth = Math.max(248, Math.min(392, (width - paneGap * 2 - 1) * .47));
    // Six gaps separate the weekday row and six date rows.
    const availableDayHeight = (height - weatherHeight - 8 - 30 - (compact ? 8 : 10) - 14 - gap * 6 - 2) / 6;
    const dayWidth = Math.max(24, (desiredWidth - 18 - gap * 6) / 7);
    const dayHeight = Math.max(19, Math.min(dayWidth * .875, availableDayHeight));
    root.dataset.compact = String(compact);
    for (const [name, value] of Object.entries({ width: desiredWidth, "grid-width": dayWidth * 7 + gap * 6, "day-width": dayWidth, "day-height": dayHeight, "grid-gap": gap, "pane-gap": paneGap, "weather-height": weatherHeight })) {
      root.style.setProperty(`--calendar-${name}`, `${value}px`);
    }
  });
  resizeObserver.observe(root);

  const scheduleEl = root.querySelector("[data-schedule]");
  const connectionEl = root.querySelector("[data-connection]");
  const monthEl = root.querySelector("[data-month]");
  const gridEl = root.querySelector("[data-grid]");
  const detailEl = root.querySelector("[data-detail]");
  const loadStatusEl = root.querySelector("[data-load-status]");
  const connectionTitleEl = root.querySelector("[data-connection-title]");
  const connectionMessageEl = root.querySelector("[data-connection-message]");
  const authButton = root.querySelector("[data-auth]");
  const setupEl = root.querySelector("[data-setup]");
  let initialLoadPromise = Promise.resolve();
  setDetailMode("browse");

  root.querySelector("[data-prev]").addEventListener("click", () => shiftMonth(-1));
  root.querySelector("[data-next]").addEventListener("click", () => shiftMonth(1));
  root.querySelector("[data-today]").addEventListener("click", () => {
    if (detailMode !== "browse" || !cachedState) return;
    const today = new Date();
    if (monthId(today) !== monthId(cachedState.monthAnchor)) {
      navigate(today);
      return;
    }
    const index = cachedState.dayCells.findIndex(cell => sameDay(cell.date, today));
    gridEl.querySelectorAll(".hp-calendar-day")[index]?.click();
  });
  authButton.addEventListener("click", () => {
    const method = cachedState?.connectionStatus === "signed_in" ? "calendar.signOut" : "calendar.signIn";
    authButton.disabled = true;
    window.clearTimeout(navigationTimer);
    const current = ++revision;
    context.request(method)
      .then((state) => {
        if (disposed || current !== revision) return;
        cachedState = state;
        draw(state);
      })
      .catch(() => {
        authButton.disabled = false;
      });
  });

  root.__verifyEditorStability = async () => {
    await initialLoadPromise;
    const base = cachedState ?? emptyState();
    const start = new Date(base.selectedDate ?? new Date());
    start.setHours(10, 0, 0, 0);
    const end = new Date(start.getTime() + 60 * 60 * 1000);
    setDetailMode("editor");
    detailEl.replaceChildren(editor({
      calendarId: base.sources?.find((source) => source.canWrite)?.id ?? "verify",
      eventId: null,
      title: "",
      location: "",
      notes: "",
      start: start.toISOString(),
      end: end.toISOString(),
      isAllDay: false,
    }, null));
    await new Promise((resolve) => window.setTimeout(resolve, 50));
    const form = detailEl.querySelector(".hp-calendar-editor");
    gridEl.querySelector(".hp-calendar-day")?.dispatchEvent(new MouseEvent("mouseleave"));
    const stable = Boolean(form && form === detailEl.querySelector(".hp-calendar-editor"));
    form?.querySelector("[data-cancel]")?.click();
    return stable;
  };

  draw(cachedState ?? emptyState());
  initialLoadPromise = readState();
  gridEl.addEventListener("mouseleave", () => {
    cancelAnimationFrame(previewFrame);
    if (previewDate && detailMode === "browse" && cachedState) drawDetail(cachedState);
    previewDate = null;
  });

  return {
    refresh(options) {
      void weather.refresh();
      if (saving || detailMode !== "browse") return;
      if (options?.panelOpened && isFresh(cachedState)) return;
      return !options?.panelOpened && cachedState?.connectionStatus === "signed_in"
        ? loadMonth(cachedState.monthAnchor, cachedState.selectedDate, false)
        : readState();
    },
    dispose() {
      if (saving) return false;
      disposed = true;
      window.clearTimeout(navigationTimer);
      cancelAnimationFrame(previewFrame);
      resizeObserver.disconnect();
      weather.dispose();
      void context.request("panel.endTextInput").catch(() => {});
    },
  };

  function isFresh(state) {
    return state?.connectionStatus === "signed_in" && state.loadStatus === "loaded" &&
      Date.now() - Date.parse(state.updatedAt) < monthLifetimeMs;
  }

  async function readState() {
    const current = ++revision;
    try {
      const state = await context.request("calendar.getState");
      if (disposed || current !== revision) return;
      cachedState = state;
      draw(state);
      if (state.connectionStatus === "signed_in" && !isFresh(state)) {
        await loadMonth(state.monthAnchor, state.selectedDate, true);
      }
    } catch {
      if (disposed || current !== revision) return;
      cachedState = emptyState(localize(context.state, "カレンダーを読み込めません。", "Calendar bridge unavailable"));
      draw(cachedState);
    }
  }

  async function loadMonth(month, selectedDate, allowCache) {
    window.clearTimeout(navigationTimer);
    const current = ++revision;
    if (cachedState.loadStatus !== "loading") {
      cachedState = { ...cachedState, loadStatus: "loading" };
      draw(cachedState);
    }
    try {
      const state = await context.request("calendar.loadMonth", { month, selectedDate, allowCache });
      if (disposed || current !== revision) return;
      if (state.connectionStatus === "signed_in" && monthId(state.monthAnchor) === monthId(month)) {
        // A click while loading takes precedence over the selection sent with the request.
        const picked = cachedState.selectedDate;
        const cell = state.dayCells.find(day => sameDay(day.date, picked));
        if (cell) {
          state.selectedDate = cell.date;
          state.selectedEvents = cell.events;
          state.dayCells.forEach(day => day.isSelected = day === cell);
        }
      }
      cachedState = state;
    } catch {
      if (disposed || current !== revision) return;
      cachedState = { ...cachedState, loadStatus: "failed",
        message: localize(context.state, "予定を取得できません。更新してください。", "Failed to load. Try refreshing.") };
    }
    draw(cachedState);
  }

  function shiftMonth(offset) {
    if (!cachedState) return;
    const target = new Date(cachedState.monthAnchor);
    target.setMonth(target.getMonth() + offset, 1);
    navigate(target);
  }

  function navigate(target) {
    if (detailMode !== "browse" || cachedState?.connectionStatus !== "signed_in") return;
    ++revision;
    window.clearTimeout(navigationTimer);
    const firstDay = new Date(cachedState.dayCells[0]?.date).getDay() || 0;
    cachedState = { ...emptyState("", target, firstDay), loadStatus: "loading", connectionStatus: "signed_in" };
    draw(cachedState);
    navigationTimer = window.setTimeout(() => {
      void loadMonth(cachedState.monthAnchor, cachedState.selectedDate, true);
    }, 60);
  }

  function draw(state) {
    const showsSchedule = ["signed_in", "needs_reconnect", "restoring"].includes(state.connectionStatus);
    if (!showsSchedule) {
      setDetailMode("browse");
    }
    root.dataset.status = state.connectionStatus;
    scheduleEl.hidden = !showsSchedule;
    connectionEl.hidden = showsSchedule;
    monthEl.textContent = monthLabel(state.monthAnchor);
    loadStatusEl.textContent = "";
    gridEl.setAttribute("aria-busy", String(state.loadStatus === "loading"));
    drawGrid(state);
    if (detailMode === "browse") {
      drawDetail(state);
    }
    drawConnection(state);
  }

  function drawConnection(state) {
    const language = document.documentElement.lang === "en" ? "en" : "ja";
    const missing = state.connectionStatus === "missing_configuration";
    connectionTitleEl.textContent = missing
      ? (language === "en" ? "OAuth setup required" : "OAuth 設定が必要です")
      : "Google Calendar";
    connectionMessageEl.textContent = state.message ?? "";
    authButton.disabled = state.connectionStatus === "signing_in" || state.loadStatus === "loading" || missing;
    authButton.textContent = state.connectionStatus === "signing_in"
      ? (language === "en" ? "Connecting…" : "接続中…")
      : (language === "en" ? "Connect" : "接続");
    setupEl.replaceChildren();
    if (missing) {
      setupEl.append(setupCard(state));
    }
  }

  function drawGrid(state) {
    cancelAnimationFrame(previewFrame);
    previewDate = null;
    selectedButton = null;
    gridEl.replaceChildren();
    const firstDay = new Date(state.dayCells?.[0]?.date).getDay() || 0;
    const labels = weekdayLabels();
    for (const weekday of labels.slice(firstDay).concat(labels.slice(0, firstDay))) {
      const label = document.createElement("div");
      label.className = "hp-calendar-weekday";
      label.textContent = weekday;
      gridEl.append(label);
    }

    for (const cell of state.dayCells ?? []) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "hp-calendar-day";
      button.classList.toggle("is-outside", !cell.isInDisplayedMonth);
      button.classList.toggle("is-today", Boolean(cell.isToday));
      button.classList.toggle("is-selected", Boolean(cell.isSelected));
      button.title = dayLabel(cell.date);
      button.setAttribute("aria-label", cell.events?.length
        ? `${button.title} · ${cell.events.length}${localize(context.state, "件", " events")}` : button.title);
      if (cell.isToday) button.setAttribute("aria-current", "date");

      const dayNumber = document.createElement("span");
      dayNumber.className = "hp-calendar-day-number";
      dayNumber.textContent = String(cell.dayNumber);
      const dots = document.createElement("span");
      dots.className = "hp-calendar-event-dots";
      for (const event of (cell.events ?? []).slice(0, 3)) {
        const dot = document.createElement("i");
        dot.style.setProperty("--calendar-color", normalizeColor(event.calendarColorHex));
        dots.append(dot);
      }
      button.append(dayNumber, dots);
      if (cell.isSelected) selectedButton = button;
      button.setAttribute("aria-pressed", String(Boolean(cell.isSelected)));
      button.addEventListener("mouseenter", () => {
        if (detailMode !== "browse") return;
        cancelAnimationFrame(previewFrame);
        previewDate = cell.date;
        previewFrame = requestAnimationFrame(() => {
          if (detailMode === "browse") drawDayDetail(cell.date, cell.events ?? [], cachedState);
        });
      });
      button.addEventListener("click", () => {
        if (detailMode !== "browse" || !cachedState) return;
        if (!cell.isInDisplayedMonth) {
          navigate(new Date(cell.date));
          return;
        }
        cancelAnimationFrame(previewFrame);
        previewDate = null;
        if (button === selectedButton) {
          drawDetail(cachedState);
          return;
        }
        selectedButton?.classList.remove("is-selected");
        selectedButton?.setAttribute("aria-pressed", "false");
        selectedButton = button;
        button.classList.add("is-selected");
        button.setAttribute("aria-pressed", "true");
        cachedState.selectedDate = cell.date;
        cachedState.selectedEvents = cell.events ?? [];
        cachedState.dayCells.forEach(day => day.isSelected = day === cell);
        drawDetail(cachedState);
        void context.request("calendar.selectDate", { date: cell.date, selectionOnly: true })
          .catch(() => { if (!disposed) loadStatusEl.textContent = localize(context.state, "日付を保存できません。", "Selection not saved."); });
      });
      button.addEventListener("dblclick", () => openNewEditor(cell.date));
      gridEl.append(button);
    }
  }

  function drawDetail(state) {
    drawDayDetail(
      state.selectedDate ?? new Date().toISOString(),
      state.selectedEvents ?? [],
      state,
    );
  }

  function drawDayDetail(date, events, state) {
    if (detailMode !== "browse") {
      return;
    }
    detailEl.replaceChildren();
    const header = document.createElement("header");
    header.className = "hp-calendar-detail-header";
    const heading = document.createElement("div");
    heading.innerHTML = `
      <strong>${escapeHtml(dayLabel(date))}</strong>
      <span>${escapeHtml(state.loadStatus === "loading" ? localize(context.state, "読み込み中…", "Loading…") : updatedLabel(state.updatedAt))}</span>
    `;
    const add = iconButton("+", localize(context.state, "予定を追加", "New event"));
    add.disabled = state.connectionStatus !== "signed_in" || !(state.sources ?? []).some((source) => source.canWrite);
    add.addEventListener("click", () => openNewEditor(date));
    header.append(heading, add);
    detailEl.append(header);

    if (state.message && (state.connectionStatus === "needs_reconnect" || state.loadStatus === "failed")) {
      const notice = document.createElement("div");
      notice.className = "hp-calendar-notice";
      notice.setAttribute("role", "alert");
      notice.textContent = state.message;
      detailEl.append(notice);
    }

    const eventList = document.createElement("div");
    eventList.className = "hp-calendar-events";
    if (!events.length) {
      const empty = document.createElement("div");
      empty.className = "hp-calendar-empty";

      const label = state.loadStatus === "failed" || state.connectionStatus === "needs_reconnect"
        ? localize(context.state, "予定を確認できません", "Events unavailable")
        : state.loadStatus !== "loaded"
          ? localize(context.state, "予定を読み込み中…", "Loading events…")
          : localize(context.state, "予定なし", "No events");
      empty.innerHTML = `<span aria-hidden="true">▧</span><strong>${label}</strong>`;
      eventList.append(empty);
    } else {
      for (const event of events) {
        eventList.append(eventRow(event));
      }
    }
    detailEl.append(eventList);

    const footer = document.createElement("footer");
    footer.className = "hp-calendar-detail-footer";
    const disconnect = document.createElement("button");
    disconnect.type = "button";
    disconnect.textContent = state.connectionStatus === "needs_reconnect"
      ? localize(context.state, "再接続", "Reconnect") : localize(context.state, "接続解除", "Disconnect");
    disconnect.addEventListener("click", () => authButton.click());
    footer.append(disconnect);
    detailEl.append(footer);
  }

  function eventRow(event) {
    const row = document.createElement("button");
    row.type = "button";
    row.className = `hp-calendar-event${event.calendarCanWrite ? "" : " is-readonly"}`;
    row.style.setProperty("--calendar-color", normalizeColor(event.calendarColorHex));
    row.innerHTML = `
      <i aria-hidden="true"></i>
      <span>
        <b>${escapeHtml(event.title ?? localize(context.state, "予定あり", "Busy"))}</b>
        <small>${event.isAllDay ? localize(context.state, "終日", "All-day") : `${timeLabel(event.start)}–${timeLabel(event.end)}`}</small>
      </span>
    `;
    row.disabled = !event.calendarCanWrite;
    row.addEventListener("click", () => openEditor(event));
    if (context.state.settings?.aiNativeEnabled !== true) {
      return row;
    }

    const wrapper = document.createElement("div");
    wrapper.className = "hp-calendar-event-row";
    const focus = iconButton("◎", localize(context.state, "この予定で25分集中", "Focus on this event for 25 minutes"));
    focus.classList.add("hp-calendar-focus-action");
    focus.disabled = !event.id;
    focus.addEventListener("click", () => {
      focus.disabled = true;
      context.request("todayFocus.startFromCalendar", { eventRef: event.id })
        .then((result) => {
          focus.textContent = result?.status === "succeeded" ? "✓" : "◎";
        })
        .finally(() => {
          focus.disabled = !event.id;
        });
    });
    wrapper.append(row, focus);
    return wrapper;
  }

  function openNewEditor(date) {
    if (detailMode !== "browse" || cachedState?.connectionStatus !== "signed_in" || !cachedState.sources.some(s => s.canWrite)) return;
    setDetailMode("editor");
    detailEl.textContent = localize(context.state, "予定を準備中…", "Preparing event…");
    context.request("calendar.createDefaultDraft", { date }).then((result) => {
      if (disposed) return;
      if (!result?.draft) throw new Error("Draft unavailable");
      detailEl.replaceChildren(editor(result.draft, null));
    }).catch(() => {
      setDetailMode("browse");
      drawDetail(cachedState ?? emptyState());
    });
  }

  function openEditor(event) {
    if (!event.calendarCanWrite || detailMode !== "browse") {
      return;
    }
    setDetailMode("editor");
    const draft = {
      calendarId: event.calendarId,
      eventId: event.googleEventId,
      title: event.title,
      location: event.location ?? "",
      notes: event.notes ?? "",
      start: event.start,
      end: event.end,
      isAllDay: event.isAllDay,
    };
    detailEl.replaceChildren(editor(draft, event));
  }

  function editor(draft, event) {
    const form = document.createElement("form");
    form.className = "hp-calendar-editor";
    const canWrite = event?.calendarCanWrite !== false;
    form.innerHTML = `
      <header><strong>${event ? localize(context.state, "予定を編集", "Edit event") : localize(context.state, "予定を追加", "New event")}</strong></header>
      <input data-title aria-label="${localize(context.state, "タイトル", "Title")}" value="${escapeAttribute(draft.title ?? "")}" placeholder="${localize(context.state, "タイトル", "Title")}" ${canWrite ? "" : "disabled"}>
      <select data-calendar aria-label="${localize(context.state, "カレンダー", "Calendar")}" ${canWrite && !event ? "" : "disabled"}></select>
      <label><input data-allday type="checkbox" ${draft.isAllDay ? "checked" : ""} ${canWrite ? "" : "disabled"}> ${localize(context.state, "終日", "All-day")}</label>
      <label class="hp-calendar-time">${localize(context.state, "開始", "Start")}
        <input data-start required type="datetime-local" value="${toLocalInput(draft.start)}" ${canWrite ? "" : "disabled"}>
      </label>
      <label class="hp-calendar-time">${localize(context.state, "終了", "End")}
        <input data-end required type="datetime-local" value="${toLocalInput(draft.end)}" ${canWrite ? "" : "disabled"}>
      </label>
      <input data-location value="${escapeAttribute(draft.location ?? "")}" placeholder="${localize(context.state, "場所", "Location")}" ${canWrite ? "" : "disabled"}>
      <textarea data-notes placeholder="${localize(context.state, "メモ", "Notes")}" ${canWrite ? "" : "disabled"}>${escapeHtml(draft.notes ?? "")}</textarea>
      <div class="hp-calendar-editor-actions">
        <button type="submit" ${canWrite ? "" : "disabled"}>${localize(context.state, "保存", "Save")}</button>
        ${event ? `<button type="button" data-delete ${canWrite ? "" : "disabled"}>${localize(context.state, "削除", "Delete")}</button>` : ""}
        <button type="button" data-cancel>${localize(context.state, "キャンセル", "Cancel")}</button>
      </div>
    `;
    const allDay = form.querySelector("[data-allday]");
    const startField = form.querySelector("[data-start]");
    const endField = form.querySelector("[data-end]");
    let startTime = "09:00", endTime = "10:00";
    function syncAllDay(initial = false) {
      const first = startField.value.slice(0, 10);
      let last = endField.value.slice(0, 10);
      if (allDay.checked) {
        if (!initial) {
          startTime = startField.value.slice(11) || startTime;
          endTime = endField.value.slice(11) || endTime;
        }
        // The Google end date is exclusive. In the editor the last day is included.
        if (initial && last > first) last = shiftLocalDay(last, -1);
        startField.type = endField.type = "date";
        startField.value = first;
        endField.value = last;
      } else {
        startField.type = endField.type = "datetime-local";
        startField.value = first ? `${first}T${startTime}` : "";
        endField.value = last ? `${last}T${endTime}` : "";
      }
    }
    if (allDay.checked) syncAllDay(true);
    allDay.addEventListener("change", () => syncAllDay());
    const calendarSelect = form.querySelector("[data-calendar]");
    for (const source of cachedState?.sources ?? []) {
      if (!source.canWrite && !event) {
        continue;
      }
      const option = document.createElement("option");
      option.value = source.id;
      option.textContent = source.title;
      option.disabled = !source.canWrite;
      option.selected = source.id === draft.calendarId;
      calendarSelect.append(option);
    }
    queueMicrotask(() => {
      const titleInput = form.querySelector("[data-title]");
      void context.request("panel.beginTextInput")
        .catch(() => null)
        .then(() => titleInput?.focus({ preventScroll: true }));
    });
    const requestId = crypto.randomUUID();
    const notice = document.createElement("div");
    notice.className = "hp-calendar-notice";
    notice.setAttribute("role", "alert");
    notice.hidden = true;
    form.querySelector(".hp-calendar-editor-actions").before(notice);
    function showError(message) {
      notice.textContent = message;
      notice.hidden = false;
      form.scrollTop = form.scrollHeight;
    }
    async function save(method, params) {
      if (saving) return;
      saving = true;
      const enabled = [...form.elements].filter(control => !control.disabled);
      enabled.forEach(control => control.disabled = true);
      notice.hidden = true;
      form.setAttribute("aria-busy", "true");
      const failure = localize(context.state, "変更を確認できません。入力内容は残っています。", "Could not confirm changes. Your draft is still here.");
      try {
        const state = await context.request(method, params);
        if (disposed) return;
        if (!state?.mutationSucceeded && state?.loadStatus !== "loaded") {
          showError(state?.message || failure);
          return;
        }
        if (state.loadStatus === "failed") {
          state.message = localize(context.state, "変更は完了しました。予定を再取得してください。", "Change saved. Refresh to reload events.");
        }
        cachedState = state;
        setDetailMode("browse");
        void context.request("panel.endTextInput").catch(() => {});
        draw(state);
      } catch {
        showError(failure);
      } finally {
        saving = false;
        form.removeAttribute("aria-busy");
        enabled.forEach(control => control.disabled = false);
      }
    }
    form.addEventListener("submit", (submitEvent) => {
      submitEvent.preventDefault();
      if (saving || !canWrite) return;
      if (!form.querySelector("[data-title]").value.trim()) {
        showError(localize(context.state, "タイトルを入力してください。", "Enter a title."));
        return;
      }
      const start = form.querySelector("[data-start]").valueAsNumber;
      const end = form.querySelector("[data-end]").valueAsNumber;
      if (!(start < end || (allDay.checked && start === end))) {
        showError(localize(context.state, "終了を開始より後にしてください。", "End must be after start."));
        return;
      }
      const nextDraft = readDraft(form, draft);
      const method = nextDraft.eventId ? "calendar.updateEvent" : "calendar.createEvent";
      void save(method, { draft: nextDraft, requestId });
    });
    form.querySelector("[data-cancel]").addEventListener("click", () => {
      if (saving) return;
      void context.request("panel.endTextInput").catch(() => {});
      setDetailMode("browse");
      drawDetail(cachedState ?? emptyState());
    });
    form.querySelector("[data-delete]")?.addEventListener("click", () => {
      if (saving || !confirm(localize(context.state, "この予定を削除しますか？", "Delete this event?"))) return;
      void save("calendar.deleteEvent", { calendarId: draft.calendarId, eventId: draft.eventId });
    });
    return form;
  }

  function setDetailMode(mode) {
    detailMode = mode;
    root.dataset.detailMode = mode;
    for (const button of root.querySelectorAll("[data-prev], [data-next], [data-today]")) button.disabled = mode !== "browse";
  }

  function readDraft(form, previous) {
    const allDay = form.querySelector("[data-allday]").checked;
    const start = form.querySelector("[data-start]").value;
    const end = form.querySelector("[data-end]").value;
    return {
      calendarId: form.querySelector("[data-calendar]").value || previous.calendarId,
      eventId: previous.eventId ?? null,
      title: form.querySelector("[data-title]").value,
      location: form.querySelector("[data-location]").value,
      notes: form.querySelector("[data-notes]").value,
      start: allDay ? localMidnight(start) : fromLocalInput(start),
      end: allDay ? localMidnight(shiftLocalDay(end, 1)) : fromLocalInput(end),
      isAllDay: allDay,
    };
  }

  function setupCard(state) {
    const card = document.createElement("div");
    card.className = "hp-calendar-setup";
    const language = document.documentElement.lang === "en" ? "en" : "ja";
    const steps = language === "en" ? state.setup?.en : state.setup?.ja;
    card.innerHTML = `
      <code>${escapeHtml(state.setup?.path ?? "")}</code>
      <ol>${(steps ?? []).map((step) => `<li>${escapeHtml(step)}</li>`).join("")}</ol>
    `;
    return card;
  }
}

function emptyState(message = "", selected = new Date(), firstDay = 0) {
  const today = new Date();
  const start = new Date(selected.getFullYear(), selected.getMonth(), 1);
  const first = new Date(start);
  first.setDate(start.getDate() - ((start.getDay() - firstDay + 7) % 7));
  return {
    connectionStatus: "signed_out",
    loadStatus: "idle",
    message,
    monthAnchor: start.toISOString(),
    selectedDate: selected.toISOString(),
    updatedAt: null,
    dayCells: Array.from({ length: 42 }, (_, index) => {
      const date = new Date(first);
      date.setDate(first.getDate() + index);
      return {
        id: date.toISOString().slice(0, 10),
        date: date.toISOString(),
        dayNumber: date.getDate(),
        isInDisplayedMonth: date.getMonth() === start.getMonth(),
        isToday: date.toDateString() === today.toDateString(),
        isSelected: sameDay(date, selected),
        events: [],
      };
    }),
    selectedEvents: [],
    sources: [],
  };
}

function iconButton(text, label) {
  const button = document.createElement("button");
  button.type = "button";
  button.className = "hp-calendar-icon-button";
  button.textContent = text;
  button.title = label;
  button.setAttribute("aria-label", label);
  return button;
}

function weekdayLabels() {
  return document.documentElement.lang === "en"
    ? ["S", "M", "T", "W", "T", "F", "S"]
    : ["日", "月", "火", "水", "木", "金", "土"];
}

function monthLabel(value) {
  return new Date(value).toLocaleDateString(locale(), { year: "numeric", month: "long" });
}

const dayFormats = new Map();
function dayLabel(value) {
  const language = locale();
  if (!dayFormats.has(language)) {
    dayFormats.set(language, new Intl.DateTimeFormat(language, { month: "short", day: "numeric", weekday: "long" }));
  }
  return dayFormats.get(language).format(new Date(value));
}

function updatedLabel(value) {
  if (!value) {
    return document.documentElement.lang === "en" ? "Not loaded" : "未読み込み";
  }
  const prefix = document.documentElement.lang === "en" ? "Updated" : "更新";
  return `${prefix} ${timeLabel(value)}`;
}

function timeLabel(value) {
  return new Date(value).toLocaleTimeString(locale(), { hour: "2-digit", minute: "2-digit" });
}

function locale() {
  return document.documentElement.lang === "en" ? "en-US" : "ja-JP";
}

function localize(state, ja, en) {
  return state?.settings?.language === "en" || document.documentElement.lang === "en" ? en : ja;
}

function toLocalInput(value) {
  const date = new Date(value);
  date.setMinutes(date.getMinutes() - date.getTimezoneOffset());
  return date.toISOString().slice(0, 16);
}

function shiftLocalDay(day, by) {
  const date = new Date(`${day}T12:00`);
  date.setDate(date.getDate() + by);
  return toLocalInput(date).slice(0, 10);
}

function localMidnight(day) {
  const offset = -new Date(`${day}T00:00`).getTimezoneOffset();
  const pad = value => String(value).padStart(2, "0");
  return `${day}T00:00:00${offset < 0 ? "-" : "+"}${pad(Math.floor(Math.abs(offset) / 60))}:${pad(Math.abs(offset) % 60)}`;
}

function fromLocalInput(value) {
  return new Date(value).toISOString();
}

function sameDay(a, b) {
  return new Date(a).toDateString() === new Date(b).toDateString();
}

function monthId(value) {
  const date = new Date(value);
  return date.getFullYear() * 12 + date.getMonth();
}

function normalizeColor(value) {
  const color = String(value ?? "").trim();
  const normalized = color.startsWith("#") ? color : `#${color}`;
  return /^#[0-9a-f]{6}$/i.test(normalized) ? normalized : "#63d6b5";
}

function escapeHtml(value) {
  return String(value)
    .replaceAll("&", "&amp;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;")
    .replaceAll('"', "&quot;");
}

function escapeAttribute(value) {
  return escapeHtml(value).replaceAll("'", "&#39;");
}

function ensureStyle(href) {
  if (document.querySelector(`link[href="${href}"]`)) {
    return;
  }
  const link = document.createElement("link");
  link.rel = "stylesheet";
  link.href = href;
  document.head.append(link);
}
