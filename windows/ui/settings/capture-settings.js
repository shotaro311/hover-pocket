export function createCaptureSettings(root, statusEl, request, on) {
  let capture = null;
  let english = false;
  let busy = false;
  const tx = (ja, en) => (english ? en : ja);

  root.innerHTML = `
    <div class="capture-settings-group">
      <div class="capture-settings-label" data-dest-label></div>
      <div class="segmented" data-dest-mode></div>
    </div>
    <div class="capture-settings-folders" data-dest-folders hidden>
      <div class="capture-settings-folder-row" data-folder-row="screenshot">
        <div class="capture-settings-folder-meta">
          <strong data-folder-title="screenshot"></strong>
          <span class="capture-settings-path" data-folder-path="screenshot"></span>
        </div>
        <div class="settings-button-row">
          <button type="button" data-choose="screenshot"></button>
          <button type="button" data-open="screenshot"></button>
          <button type="button" data-reset="screenshot"></button>
        </div>
      </div>
      <div class="capture-settings-folder-row" data-folder-row="recording">
        <div class="capture-settings-folder-meta">
          <strong data-folder-title="recording"></strong>
          <span class="capture-settings-path" data-folder-path="recording"></span>
        </div>
        <div class="settings-button-row">
          <button type="button" data-choose="recording"></button>
          <button type="button" data-open="recording"></button>
          <button type="button" data-reset="recording"></button>
        </div>
      </div>
    </div>
    <p class="settings-note" data-dest-note></p>
  `;

  const find = (selector) => root.querySelector(selector);
  const modeEl = find("[data-dest-mode]");
  const foldersEl = find("[data-dest-folders]");

  for (const kind of ["screenshot", "recording"]) {
    find(`[data-choose="${kind}"]`).addEventListener("click", () => {
      void run(async () => {
        const result = await request("capture.chooseFolder", { kind });
        if (result?.state) capture = result.state;
        if (!result?.cancelled) statusEl.textContent = tx("保存先を変更しました。", "Destination updated.");
      });
    });
    find(`[data-open="${kind}"]`).addEventListener("click", () => {
      void run(async () => {
        await request("capture.openFolder", { kind });
      });
    });
    find(`[data-reset="${kind}"]`).addEventListener("click", () => {
      void run(async () => {
        capture = await request("capture.resetFolder", { kind });
        statusEl.textContent = tx("既定のフォルダーに戻しました。", "Reset to default folder.");
      });
    });
  }

  on("capture.changed", (payload) => {
    if (payload) {
      capture = payload;
      paint();
    }
  });

  const section = root.closest("[data-settings-category]");
  if (section) {
    new MutationObserver(() => {
      if (!section.hidden) void load();
    }).observe(section, { attributes: true, attributeFilter: ["hidden"] });
  }
  void load();

  async function load() {
    try {
      capture = await request("capture.getSettings");
      paint();
    } catch {
      capture = { available: false };
      paint();
    }
  }

  async function run(action) {
    if (busy) return;
    busy = true;
    statusEl.textContent = "";
    paint();
    try {
      await action();
    } catch (error) {
      statusEl.textContent = String(error?.message ?? error);
    } finally {
      busy = false;
      paint();
    }
  }

  function paint() {
    const available = Boolean(capture?.available);
    const destination = capture?.destination ?? {
      mode: "library",
      screenshotFolder: "",
      recordingFolder: "",
      screenshotIsDefault: true,
      recordingIsDefault: true,
    };
    const mode = destination.mode === "folder" ? "folder" : "library";

    find("[data-dest-label]").textContent = tx("保存先", "Destination");
    modeEl.replaceChildren();
    for (const option of [
      { id: "library", label: tx("素材ライブラリ", "Asset Library") },
      { id: "folder", label: tx("フォルダー", "Folder") },
    ]) {
      const button = document.createElement("button");
      button.type = "button";
      button.textContent = option.label;
      button.disabled = busy || !available;
      button.setAttribute("aria-pressed", String(option.id === mode));
      button.addEventListener("click", () => {
        if (option.id === mode) return;
        void run(async () => {
          capture = await request("capture.setDestination", { mode: option.id });
          statusEl.textContent = tx("保存先を変更しました。", "Destination updated.");
        });
      });
      modeEl.append(button);
    }

    foldersEl.hidden = mode !== "folder";
    const rows = [
      {
        kind: "screenshot",
        title: tx("スクリーンショット", "Screenshots"),
        path: destination.screenshotFolder ?? "",
        isDefault: Boolean(destination.screenshotIsDefault),
      },
      {
        kind: "recording",
        title: tx("動画", "Recordings"),
        path: destination.recordingFolder ?? "",
        isDefault: Boolean(destination.recordingIsDefault),
      },
    ];
    for (const entry of rows) {
      find(`[data-folder-title="${entry.kind}"]`).textContent = entry.title;
      const pathEl = find(`[data-folder-path="${entry.kind}"]`);
      pathEl.textContent = entry.path;
      pathEl.title = entry.path;

      const chooseBtn = find(`[data-choose="${entry.kind}"]`);
      chooseBtn.textContent = tx("変更…", "Change…");
      chooseBtn.disabled = busy || !available;

      const openBtn = find(`[data-open="${entry.kind}"]`);
      openBtn.textContent = tx("開く", "Open");
      openBtn.disabled = busy || !available;

      const resetBtn = find(`[data-reset="${entry.kind}"]`);
      resetBtn.textContent = tx("既定に戻す", "Reset to default");
      resetBtn.disabled = busy || !available || entry.isDefault;
    }

    find("[data-dest-note]").textContent = tx(
      "ショートカット、トレイ、Captureツールからの撮影に使います。素材ライブラリの画面からの撮影は、表示中のライブラリのフォルダーへ保存します。カメラの写真・動画・録音と、AIによる撮影・録画は素材ライブラリへ保存します。",
      "Used for captures from shortcuts, the tray menu, and the Capture tool. Captures from the Assets screen save to the open library folder. Camera photos, videos, audio recordings, and AI captures save to the Asset Library.",
    );
  }

  return {
    render(state) {
      english = state?.settings?.language === "en";
      paint();
    },
  };
}
