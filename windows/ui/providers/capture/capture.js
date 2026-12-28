import { on } from "../../js/bridge.js";

function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

function formatDuration(totalSeconds) {
  const safe = Math.max(0, Math.floor(Number.isFinite(totalSeconds) ? totalSeconds : 0));
  const hours = Math.floor(safe / 3600);
  const minutes = Math.floor((safe % 3600) / 60);
  const seconds = safe % 60;
  const pad = (value) => String(value).padStart(2, "0");
  return hours > 0 ? `${hours}:${pad(minutes)}:${pad(seconds)}` : `${minutes}:${pad(seconds)}`;
}

function shortenPath(fullPath, maxLength = 36) {
  const text = String(fullPath ?? "");
  if (text.length <= maxLength) return text;
  const keep = maxLength - 1;
  const head = Math.ceil(keep * 0.42);
  const tail = keep - head;
  return `${text.slice(0, head)}…${text.slice(-tail)}`;
}

const ACTION_ICONS = {
  screenshot: '<svg viewBox="0 0 24 24" fill="none" stroke-width="1.8"><path d="M4 7h4l2-3h4l2 3h4v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2z"/><circle cx="12" cy="13" r="3.5"/></svg>',
  regionRecording: '<svg viewBox="0 0 24 24" fill="none" stroke-width="1.8"><path d="M4 8V6a2 2 0 0 1 2-2h2M16 4h2a2 2 0 0 1 2 2v2M20 16v2a2 2 0 0 1-2 2h-2M8 20H6a2 2 0 0 1-2-2v-2"/><circle cx="12" cy="12" r="3.5"/></svg>',
  recording: '<svg viewBox="0 0 24 24" fill="none" stroke-width="1.8"><rect x="3" y="6" width="13" height="12" rx="2"/><path d="m16 10 5-3v10l-5-3z"/></svg>',
};

export function renderCaptureProvider({ container, state, request }) {
  const english = state?.settings?.language === "en";
  const tx = (ja, en) => (english ? en : ja);

  const root = el("div", "hp-capture");
  const body = el("div", "hp-capture-body");

  // Recording banner
  const recBar = el("div", "hp-capture-recording");
  recBar.hidden = true;
  const recInfo = el("div", "hp-capture-recording-info");
  const recDot = el("span", "hp-capture-rec-dot");
  recDot.setAttribute("aria-hidden", "true");
  const recLabel = el("span", "hp-capture-rec-label", tx("録画中", "Recording"));
  const recElapsed = el("span", "hp-capture-rec-elapsed", "0:00");
  recInfo.append(recDot, recLabel, recElapsed);
  const recStopBtn = el("button", "hp-capture-stop-btn", tx("停止して保存", "Stop and save"));
  recStopBtn.type = "button";
  recBar.append(recInfo, recStopBtn);

  // Three main capture buttons
  const actionsWrap = el("div", "hp-capture-actions");
  const actionDefs = [
    { kind: "screenshot", label: tx("スクリーンショット", "Screenshot") },
    { kind: "regionRecording", label: tx("範囲を録画", "Record region") },
    { kind: "recording", label: tx("画面・ウィンドウを録画", "Record screen or window") },
  ];
  const actionButtons = new Map();
  for (const def of actionDefs) {
    const btn = el("button", "hp-capture-action-btn");
    btn.type = "button";
    btn.dataset.captureAction = def.kind;
    const icon = el("span", "hp-capture-action-icon");
    icon.setAttribute("aria-hidden", "true");
    icon.innerHTML = ACTION_ICONS[def.kind];
    const label = el("span", "hp-capture-action-label", def.label);
    const shortcut = el("kbd", "hp-capture-kbd");
    shortcut.hidden = true;
    btn.append(icon, label, shortcut);
    btn.addEventListener("click", () => { void startCapture(def.kind); });
    actionsWrap.append(btn);
    actionButtons.set(def.kind, { btn, shortcut });
  }

  // Destination card
  const destCard = el("section", "hp-capture-card");
  destCard.hidden = true;
  const destHeader = el("div", "hp-capture-card-head");
  const destTitle = el("span", "hp-capture-dest-title");
  const destChangeBtn = el("button", "hp-capture-link-btn", tx("保存先を変更", "Change"));
  destChangeBtn.type = "button";
  destChangeBtn.addEventListener("click", () => { void runAction(() => request("capture.openSettings")); });
  destHeader.append(destTitle, destChangeBtn);

  const destFolders = el("div", "hp-capture-folder-list");
  destFolders.hidden = true;
  const screenshotFolderRow = createFolderRow(tx("スクリーンショット", "Screenshots"), () => {
    void runAction(() => request("capture.openFolder", { kind: "screenshot" }));
  });
  const recordingFolderRow = createFolderRow(tx("動画", "Recordings"), () => {
    void runAction(() => request("capture.openFolder", { kind: "recording" }));
  });
  destFolders.append(screenshotFolderRow.row, recordingFolderRow.row);
  destCard.append(destHeader, destFolders);

  // Last saved card
  const lastCard = el("section", "hp-capture-card");
  lastCard.hidden = true;
  const lastHead = el("div", "hp-capture-card-head");
  const lastKicker = el("span", "hp-capture-card-kicker", tx("最後に保存", "Last saved"));
  const lastActions = el("div", "hp-capture-inline-actions");
  const lastOpenBtn = el("button", "hp-capture-link-btn", tx("開く", "Open"));
  lastOpenBtn.type = "button";
  lastOpenBtn.addEventListener("click", () => { void runAction(() => request("capture.openLastSaved")); });
  const lastRevealBtn = el("button", "hp-capture-link-btn", tx("フォルダーで表示", "Show in folder"));
  lastRevealBtn.type = "button";
  lastRevealBtn.hidden = true;
  lastRevealBtn.addEventListener("click", () => { void runAction(() => request("capture.revealLastSaved")); });
  lastActions.append(lastOpenBtn, lastRevealBtn);

  const lastName = el("div", "hp-capture-last-name");
  lastHead.append(lastKicker, lastName, lastActions);
  lastCard.append(lastHead);

  // Pending banner
  const pendingBar = el("div", "hp-capture-pending");
  pendingBar.hidden = true;
  const pendingText = el("span", "hp-capture-pending-text");
  const pendingRetryBtn = el("button", "hp-capture-link-btn", tx("再試行", "Retry"));
  pendingRetryBtn.type = "button";
  pendingRetryBtn.addEventListener("click", () => {
    void runAction(async () => {
      const next = await request("capture.retryPending");
      if (!disposed && next) applyState(next);
    });
  });
  pendingBar.append(pendingText, pendingRetryBtn);

  const gallery = createGallery(request, tx, english);
  body.append(recBar, actionsWrap, pendingBar, lastCard, gallery.root, destCard);

  // Footer status
  const footer = el("footer", "hp-capture-footer");
  const statusEl = el("p", "hp-capture-status");
  statusEl.setAttribute("role", "status");
  footer.append(statusEl);

  root.append(body, footer);
  container.append(root);

  let captureState = null;
  let disposed = false;
  let panelOpen = true;
  let localError = "";
  let elapsedSeconds = 0;
  let tickTimer = 0;
  let stopPending = false;

  function createFolderRow(labelText, onOpen) {
    const row = el("div", "hp-capture-folder-row");
    const label = el("span", "hp-capture-folder-label", labelText);
    const pathEl = el("span", "hp-capture-folder-path");
    const openBtn = el("button", "hp-capture-mini-btn", tx("開く", "Open"));
    openBtn.type = "button";
    openBtn.addEventListener("click", onOpen);
    row.append(label, pathEl, openBtn);
    return { row, pathEl, openBtn };
  }

  function clearTick() {
    if (tickTimer) {
      window.clearInterval(tickTimer);
      tickTimer = 0;
    }
  }

  function syncTick() {
    clearTick();
    if (disposed || !panelOpen || document.hidden) return;
    if (!captureState?.recording || captureState?.stopping) return;
    tickTimer = window.setInterval(() => {
      if (disposed || !panelOpen || document.hidden || !captureState?.recording || captureState?.stopping) {
        clearTick();
        return;
      }
      elapsedSeconds += 1;
      recElapsed.textContent = formatDuration(elapsedSeconds);
    }, 1000);
  }

  function applyState(next) {
    captureState = next;
    localError = "";
    const available = Boolean(next?.available);
    const busy = Boolean(next?.busy);
    const recording = Boolean(next?.recording);
    const stopping = Boolean(next?.stopping);
    if (!recording && !stopping) {
      stopPending = false;
    }

    const disableActions = !available || busy || recording || stopping;
    for (const [kind, entry] of actionButtons.entries()) {
      entry.btn.disabled = disableActions;
      const shortcutText = available ? String(next?.shortcuts?.[kind] ?? "").trim() : "";
      entry.shortcut.hidden = !shortcutText;
      entry.shortcut.textContent = shortcutText;
    }

    // Recording banner
    const showRecording = available && (recording || stopping);
    recBar.hidden = !showRecording;
    if (showRecording) {
      elapsedSeconds = Number.isFinite(next?.recordingSeconds) ? next.recordingSeconds : 0;
      recElapsed.textContent = formatDuration(elapsedSeconds);
      recLabel.textContent = stopping ? tx("保存しています…", "Saving…") : tx("録画中", "Recording");
      recStopBtn.textContent = stopping ? tx("保存しています…", "Saving…") : tx("停止して保存", "Stop and save");
      recStopBtn.disabled = stopping || stopPending;
      recBar.classList.toggle("is-stopping", stopping);
    }
    syncTick();

    // Destination card
    destCard.hidden = !available;
    if (available) {
      const mode = next?.destination?.mode === "folder" ? "folder" : "library";
      destTitle.textContent = mode === "folder"
        ? tx("保存先: フォルダー", "Destination: Folder")
        : tx("保存先: 素材ライブラリ", "Destination: Asset Library");
      destFolders.hidden = mode !== "folder";
      if (mode === "folder") {
        const ssPath = String(next?.destination?.screenshotFolder ?? "");
        const recPath = String(next?.destination?.recordingFolder ?? "");
        screenshotFolderRow.pathEl.textContent = shortenPath(ssPath);
        screenshotFolderRow.pathEl.title = ssPath;
        recordingFolderRow.pathEl.textContent = shortenPath(recPath);
        recordingFolderRow.pathEl.title = recPath;
      }
    }

    // Last saved card
    const last = available ? next?.lastSaved : null;
    lastCard.hidden = !last;
    if (last) {
      lastName.textContent = String(last.name ?? "");
      lastName.title = String(last.path || last.name || "");
      const hasFolderPath = last.destination === "folder" && Boolean(last.path);
      lastRevealBtn.hidden = !hasFolderPath;
    }

    // Pending banner
    const pendingCount = available && Number.isFinite(next?.pendingCount) ? next.pendingCount : 0;
    pendingBar.hidden = pendingCount <= 0;
    if (pendingCount > 0) {
      pendingText.textContent = tx(`保存待ち ${pendingCount}件`, `${pendingCount} pending`);
      pendingRetryBtn.disabled = busy || recording || stopping;
    }

    if (panelOpen && !document.hidden && !disableActions) gallery.show(next);
    else gallery.hide();

    statusEl.textContent = available
      ? String(next?.status ?? "")
      : tx("撮影を利用できません。", "Capture is unavailable.");
    statusEl.classList.toggle("is-error", false);
  }

  async function startCapture(kind) {
    if (disposed || !captureState?.available || captureState.busy || captureState.recording) return;
    localError = "";
    try {
      await request("capture.start", { kind });
    } catch (error) {
      if (disposed) return;
      localError = String(error?.message ?? error);
      statusEl.textContent = localError;
      statusEl.classList.add("is-error");
    }
  }

  async function runAction(action) {
    if (disposed) return;
    localError = "";
    try {
      await action();
    } catch (error) {
      if (disposed) return;
      localError = String(error?.message ?? error);
      statusEl.textContent = localError;
      statusEl.classList.add("is-error");
    }
  }

  recStopBtn.addEventListener("click", () => {
    if (disposed || stopPending || captureState?.stopping) return;
    stopPending = true;
    recStopBtn.disabled = true;
    void request("capture.stopRecording")
      .then((result) => {
        if (disposed) return;
        if (!result?.accepted) {
          stopPending = false;
          recStopBtn.disabled = Boolean(captureState?.stopping);
        }
      })
      .catch((error) => {
        if (disposed) return;
        stopPending = false;
        recStopBtn.disabled = Boolean(captureState?.stopping);
        statusEl.textContent = String(error?.message ?? error);
        statusEl.classList.add("is-error");
      });
  });

  async function loadState() {
    const previous = captureState;
    try {
      const next = await request("capture.getState");
      if (!disposed && captureState === previous && next) applyState(next);
    } catch {
      if (disposed || captureState !== previous) return;
      applyState({ available: false });
    }
  }

  function onVisibilityChange() {
    if (disposed) return;
    if (document.hidden) {
      clearTick();
      gallery.hide();
    } else if (panelOpen) {
      void loadState();
      syncTick();
    }
  }

  const offChanged = on("capture.changed", (payload) => {
    if (!disposed && payload) applyState(payload);
  });

  const offPanelClosed = on("panel.closed", () => {
    panelOpen = false;
    gallery.hide();
    clearTick();
  });

  document.addEventListener("visibilitychange", onVisibilityChange);
  void loadState();

  return {
    refresh() {
      if (disposed) return;
      panelOpen = true;
      void loadState();
    },
    dispose() {
      disposed = true;
      panelOpen = false;
      gallery.hide();
      clearTick();
      offChanged();
      offPanelClosed();
      document.removeEventListener("visibilitychange", onVisibilityChange);
    },
  };
}

function createGallery(request, tx, english) {
  const root = el("section", "hp-capture-gallery");
  root.hidden = true;
  const head = el("div", "hp-capture-card-head");
  const title = el("strong", "", tx("最近の撮影", "Recent captures"));
  const filters = el("div", "hp-capture-filters");
  const grid = el("div", "hp-capture-grid");
  const preview = el("div", "hp-capture-preview");
  const message = el("span", "hp-capture-message");
  message.setAttribute("role", "status");
  const back = el("button", "hp-capture-link-btn", tx("一覧に戻る", "Back to list"));
  back.type = "button";
  head.append(title, filters, back);
  root.append(head, message, preview, grid);

  let kind = "recording";
  let source = "";
  let lastSavedAt = "";
  let revision = 0;
  let selected = null;
  const dateFormat = new Intl.DateTimeFormat(english ? "en-US" : "ja-JP", {
    month: "short", day: "numeric", hour: "2-digit", minute: "2-digit", second: "2-digit", hourCycle: "h23",
  });
  for (const [key, label] of [["recording", tx("動画", "Videos")], ["screenshot", tx("画像", "Images")]]) {
    const button = el("button", "", label);
    button.type = "button";
    button.dataset.kind = key;
    button.addEventListener("click", () => {
      if (kind === key) return;
      kind = key;
      void load();
    });
    filters.append(button);
  }

  function loadThumbnail(target) {
    void request("capture.thumbnail", { id: target.dataset.id }).then((url) => {
      if (!url || !grid.contains(target)) return;
      const image = el("img");
      image.alt = "";
      image.onerror = () => image.remove();
      image.src = url;
      target.prepend(image);
    }).catch(() => {}); // The play button still works if Windows cannot extract a poster.
  }

  // Load the first row immediately, then only the thumbnails near the viewport.
  const observer = new IntersectionObserver((entries) => {
    for (const { target, isIntersecting } of entries) {
      if (!isIntersecting || !grid.contains(target)) continue;
      observer.unobserve(target);
      loadThumbnail(target);
    }
  }, { rootMargin: "100px" });

  function resetPreview() {
    const video = preview.querySelector("video");
    if (video) {
      video.pause();
      video.removeAttribute("src");
      video.load();
    }
    preview.replaceChildren();
    selected = null;
    title.textContent = tx("最近の撮影", "Recent captures");
    message.textContent = "";
    back.hidden = true;
    filters.hidden = grid.hidden = false;
  }

  back.addEventListener("click", () => {
    const card = selected;
    resetPreview();
    void request("capture.endPreview").catch(() => {});
    card?.focus();
  });

  async function open(item, card) {
    selected = card;
    filters.hidden = grid.hidden = true;
    back.hidden = false;
    title.textContent = item.name;
    message.textContent = tx("読み込み中…", "Loading…");
    const failed = () => {
      if (selected === card) message.textContent = tx("ファイルを表示できません。保存先を確認してください。", "Cannot preview this file. Check the destination.");
    };
    try {
      const url = await request("capture.preview", { id: item.id });
      if (selected !== card) return;
      const isVideo = kind === "recording";
      const media = el(isVideo ? "video" : "img");
      media.setAttribute("aria-label", item.name);
      media.onerror = failed;
      if (isVideo) {
        media.controls = true;
        media.playsInline = true;
        media.disablePictureInPicture = true;
        media.setAttribute("controlslist", "nodownload nofullscreen noremoteplayback");
        media.poster = card.querySelector("img")?.src || "";
      } else {
        media.alt = item.name;
      }
      message.textContent = "";
      preview.append(media);
      media.src = url;
      root.scrollIntoView({ block: "start" });
      if (isVideo) await media.play().catch((error) => {
        if (error.name !== "NotAllowedError" && error.name !== "AbortError") failed();
      });
    } catch { failed(); }
  }

  async function load() {
    const current = ++revision;
    observer.disconnect();
    grid.replaceChildren();
    resetPreview();
    for (const button of filters.children) button.setAttribute("aria-pressed", String(button.dataset.kind === kind));
    message.textContent = tx("読み込み中…", "Loading…");
    try {
      const items = await request("capture.recent", { kind });
      if (current !== revision) return;
      if (!items) throw new Error("Capture list expired");
      message.textContent = items.length ? "" : kind === "recording"
        ? tx("録画を保存すると、ここで再生できます。", "Saved recordings will appear here.")
        : tx("スクリーンショットを保存すると、ここに表示されます。", "Saved screenshots will appear here.");
      for (const item of items) {
        const card = el("button", "hp-capture-tile");
        card.type = "button";
        card.title = item.name;
        card.setAttribute("aria-label", (kind === "recording" ? tx("再生 ", "Play ") : tx("拡大 ", "View ")) + item.name);
        const frame = el("span", "hp-capture-thumb");
        frame.dataset.id = item.id;
        if (kind === "recording") frame.append(el("span", "hp-capture-play", "▶"));
        else frame.innerHTML = ACTION_ICONS.screenshot;
        card.append(frame, el("span", "hp-capture-date", dateFormat.format(new Date(item.savedAt))));
        card.addEventListener("click", () => { void open(item, card); });
        grid.append(card);
        if (grid.childElementCount <= 3) loadThumbnail(frame);
        else observer.observe(frame);
      }
    } catch {
      if (current === revision) message.textContent = tx("保存先を読み込めません。", "Cannot read the destination.");
    }
  }

  return {
    root,
    show(state) {
      const key = JSON.stringify([state.destination, state.lastSaved?.savedAt, state.pendingCount]);
      if (source === key) return;
      source = key;
      if (state.lastSaved && state.lastSaved.savedAt !== lastSavedAt && state.lastSaved.destination === state.destination.mode) {
        kind = state.lastSaved.kind;
        lastSavedAt = state.lastSaved.savedAt;
      }
      root.hidden = false;
      void load();
    },
    hide() {
      if (root.hidden) return;
      root.hidden = true;
      ++revision;
      source = "";
      observer.disconnect();
      resetPreview();
      grid.replaceChildren();
      void request("capture.closeRecent").catch(() => {});
    },
  };
}
