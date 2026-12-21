import { createShortcutSettings } from "./shortcuts.js";
import { createSettingsNavigation } from "./settings-navigation.js";
import { createAssetSyncSettings } from "./asset-sync-settings.js";
import { on, request } from "../js/bridge.js";
import { labelForSize, setLanguage, t } from "../js/i18n.js";
import { createGenerationTargetState } from "./generation-target-state.mjs";
import { createWeatherSettings } from "./weather-settings.js";
import { createAiUsageSettings } from "./ai-usage-settings.js";
import { createCaptureSettings } from "./capture-settings.js";

const languageEl = document.querySelector("[data-language]");
const displayPlacementEl = document.querySelector("[data-display-placement]");
const attachmentEl = document.querySelector("[data-panel-attachment]");
const autoHideHandleEl = document.querySelector("[data-auto-hide-handle]");
const automaticAttachmentEl = document.querySelector("[data-automatic-attachment]");
const reduceMotionEl = document.querySelector("[data-reduce-motion]");
const panelSizeEl = document.querySelector("[data-panel-size]");
const textSizeEl = document.querySelector("[data-text-size]");
const switchingEl = document.querySelector("[data-switching]");
const providerListEl = document.querySelector("[data-provider-list]");
const providerSelectionEl = document.querySelector("[data-provider-selection]");
const preferredProviderEl = document.querySelector("[data-preferred-provider]");
const pocketAppListEl = document.querySelector("[data-pocket-app-list]");
const codexSandboxHeadingEl = document.querySelector("[data-codex-sandbox-heading]");
const codexSandboxBadgeEl = document.querySelector("[data-codex-sandbox-badge]");
const codexSandboxNoteEl = document.querySelector("[data-codex-sandbox-note]");
const codexSandboxCheckEl = document.querySelector("[data-codex-sandbox-check]");
const codexSandboxSetupEl = document.querySelector("[data-codex-sandbox-setup]");
const codexSandboxStatusEl = document.querySelector("[data-codex-sandbox-status]");
const codexActionsEl = document.querySelector("[data-codex-actions]");
const aiNativeEl = document.querySelector("[data-ai-native]");
const aiNativeLabelEl = document.querySelector("[data-ai-native-label]");
const aiNativeNoteEl = document.querySelector("[data-ai-native-note]");
const voiceHeadingEl = document.querySelector("[data-voice-heading]");
const voiceProviderEl = document.querySelector("[data-voice-provider]");
const voiceEnabledEl = document.querySelector("[data-voice-enabled]");
const voiceOpenAIKeyRowEl = document.querySelector("[data-voice-openai-key-row]");
const voiceOpenAIKeyStatusEl = document.querySelector("[data-voice-openai-key-status]");
const voiceOpenAIKeyConfigureEl = document.querySelector("[data-voice-openai-key-configure]");
const voiceOpenAIKeyDeleteEl = document.querySelector("[data-voice-openai-key-delete]");
const voiceEnabledLabelEl = document.querySelector("[data-voice-enabled-label]");
const voiceLayoutEl = document.querySelector("[data-voice-layout]");
const voiceNoteEl = document.querySelector("[data-voice-note]");
const voiceCalendarAccessEl = document.querySelector("[data-voice-calendar-access]");
const voiceCalendarLabelEl = document.querySelector("[data-voice-calendar-label]");
const voiceCalendarNoteEl = document.querySelector("[data-voice-calendar-note]");
const pocketGenerationEl = document.querySelector("[data-pocket-generation]");
const generationModelEl = document.querySelector("[data-generation-model]");
const generationEffortEl = document.querySelector("[data-generation-effort]");
const generationModelRefreshEl = document.querySelector("[data-generation-model-refresh]");
const pocketGenerationNoteEl = document.querySelector("[data-pocket-generation-note]");
const pocketGenerationRequestEl = document.querySelector("[data-pocket-generation-request]");
const pocketGenerationUpdateSelectionEl = document.querySelector("[data-pocket-generation-update-selection]");
const pocketGenerationUpdateTargetEl = document.querySelector("[data-pocket-generation-update-target]");
const pocketGenerationClearTargetEl = document.querySelector("[data-pocket-generation-clear-target]");
const pocketGenerateEl = document.querySelector("[data-pocket-generate]");
const pocketCancelEl = document.querySelector("[data-pocket-cancel]");
const pocketGenerationStatusEl = document.querySelector("[data-pocket-generation-status]");
const pocketGenerationProposalEl = document.querySelector("[data-pocket-generation-proposal]");
const pocketGenerationManagedEl = document.querySelector("[data-pocket-generation-managed]");
const pocketWorkspaceExportEl = document.querySelector("[data-pocket-workspace-export]");
const pocketWorkspaceRestoreEl = document.querySelector("[data-pocket-workspace-restore]");
const pocketWorkspaceStatusEl = document.querySelector("[data-pocket-workspace-status]");
const pocketWorkspacePreviewEl = document.querySelector("[data-pocket-workspace-preview]");
const pocketWorkspaceNoteEl = document.querySelector("[data-pocket-workspace-note]");
const capabilityHistoryHeadingEl = document.querySelector("[data-capability-history-heading]");
const capabilityRetentionEl = document.querySelector("[data-capability-retention]");
const capabilityHistorySummaryEl = document.querySelector("[data-capability-history-summary]");
const capabilityHistoryClearEl = document.querySelector("[data-capability-history-clear]");
const capabilityHistoryNoteEl = document.querySelector("[data-capability-history-note]");
const disableFullscreenEl = document.querySelector("[data-disable-fullscreen]");
const libraryAutoClipboardEl = document.querySelector("[data-library-auto-clipboard]");
const clipboardPrivateEl = document.querySelector("[data-clipboard-private]");
const stickyUndoToastEl = document.querySelector("[data-sticky-undo-toast]");
const stickyGridSizeEl = document.querySelector("[data-sticky-grid-size]");
const startupEl = document.querySelector("[data-startup]");
const startupStatusEl = document.querySelector("[data-startup-status]");
const autoUpdatesEl = document.querySelector("[data-auto-updates]");
const checkUpdatesEl = document.querySelector("[data-check-updates]");
const updateStatusEl = document.querySelector("[data-update-status]");
const statusEl = document.querySelector("[data-status]");
const resetEl = document.querySelector("[data-reset]");
const resetBindingEl = document.querySelector("[data-reset-binding]");
const openDataFolderEl = document.querySelector("[data-open-data-folder]");

const shortcutSettings = createShortcutSettings(request);
const navigation = createSettingsNavigation(request);
const assetSyncSettings = createAssetSyncSettings(document.querySelector("[data-asset-sync-settings]"), request);
let currentState = null;
let stickyState = null;
let generationState = null;
const generationTarget = createGenerationTargetState();
const weatherSettings = createWeatherSettings(document.querySelector("[data-weather-settings]"), request, render);
const aiUsageSettings = createAiUsageSettings(document.querySelector("[data-ai-usage-settings]"), request, on);
const captureSettings = createCaptureSettings(
  document.querySelector("[data-capture-destination-settings]"),
  document.querySelector("[data-capture-status]"),
  request,
  on,
);

on("state.changed", (state) => render(state));
on("voice.stateChanged", (state) => render(state));
on("settings.focusCategory", (payload) => navigation.select(payload?.category));

bootstrap();

async function bootstrap() {
  currentState = await request("app.getState");
  stickyState = await request("sticky.getState");
  render(currentState);
  await request("app.ready");
}

function render(state) {
  void shortcutSettings.render(state.settings.language);
  currentState = state;
  setLanguage(state.settings.language);
  weatherSettings.render(state);
  assetSyncSettings.render(state);
  aiUsageSettings.render(state);
  captureSettings.render(state);
  document.querySelectorAll("[data-i18n]").forEach((node) => {
    node.textContent = t(node.getAttribute("data-i18n"));
  });
  resetEl.textContent = t("resetDefaults");
  checkUpdatesEl.textContent = t("checkForUpdates");

  renderSegment(languageEl, [
    { id: "ja", label: "JA" },
    { id: "en", label: "EN" },
  ], state.settings.language, (language) => update("settings.setLanguage", { language }));

  renderSegment(displayPlacementEl, [
    { id: "main", label: t("mainDisplay") },
    { id: "sub", label: t("subDisplay") },
    { id: "all", label: t("allDisplays") },
  ], state.settings.displayPlacement, (displayPlacement) => update("settings.setDisplayPlacement", { displayPlacement }));

  renderSegment(panelSizeEl, state.panel.sizes.map((size) => ({
    id: size.id,
    label: labelForSize(size.id),
  })), state.settings.panelSize, (panelSize) => update("settings.setPanelSize", { panelSize }));

  renderSegment(textSizeEl, ["small", "medium", "large", "extraLarge"].map((size) => ({
    id: size,
    label: labelForSize(size),
  })), state.settings.textSize, (textSize) => update("settings.setTextSize", { textSize }));

  renderSegment(switchingEl, [
    { id: "click", label: t("click") },
    { id: "hover", label: t("hover") },
  ], state.settings.switchingMode, (switchingMode) => update("settings.setSwitchingMode", { switchingMode }));

  renderProviders(state);
  renderProviderSelection(state);
  codexActionsEl.checked = Boolean(state.settings.codexAllowAllAppActions);
  document.querySelector("[data-codex-actions-label]").textContent = state.settings.language === "en" ? "Allow Codex all app actions" : "Codexにアプリ内の操作をすべて許可";
  document.querySelector("[data-codex-actions-note]").textContent = state.settings.language === "en" ? "Run supported edits, deletions and captures without additional confirmation. Library deletions move assets to Trash. OS permissions still apply." : "追加・編集・削除・撮影など、対応する操作を追加確認なしで実行します。素材の削除はゴミ箱へ移動します。OSの権限許可は別途必要です。";
  aiNativeEl.checked = Boolean(state.settings.aiNativeEnabled);
  aiNativeLabelEl.textContent = state.settings.language === "en" ? "Enable personal tools" : "自作ツールを使う";
  aiNativeNoteEl.textContent = state.settings.language === "en"
    ? "Off by default. Disabling cancels generation immediately; enabling after an OFF startup requires a HoverPocket restart and never hot-starts Codex."
    : "オフにすると生成を停止します。有効にした後はHoverPocketを再起動してください。";
  const voiceProviderId = state.settings.voiceProviderId ?? "off";
  const voiceEnabled = Boolean(state.settings.voiceEnabled);
  const englishVoice = state.settings.language === "en";
  voiceHeadingEl.textContent = englishVoice ? "Chat & voice" : "チャットと音声";
  renderSegment(voiceProviderEl, [
    { id: "off", label: englishVoice ? "Off" : "オフ" },
    { id: "codex_app_server", label: englishVoice ? "Codex (ChatGPT account)" : "Codex（ChatGPTアカウント）" },
    { id: "openai_realtime_byok", label: englishVoice ? "OpenAI API (usage billed)" : "OpenAI API（従量課金）" },
  ], voiceProviderId, (providerId) => update("settings.setVoiceProvider", { providerId }));
  voiceEnabledEl.checked = voiceEnabled;
  voiceEnabledEl.disabled = voiceProviderId === "off";
  voiceEnabledLabelEl.textContent = englishVoice ? "Enable voice conversation" : "音声対話を使う";
  voiceOpenAIKeyRowEl.hidden = voiceProviderId !== "openai_realtime_byok";
  voiceOpenAIKeyStatusEl.textContent = state.settings.voiceOpenAIKeyConfigured
    ? (englishVoice ? "API key saved securely" : "APIキーは安全に保存済み")
    : (englishVoice ? "API key not configured" : "APIキー未設定");
  voiceOpenAIKeyConfigureEl.textContent = englishVoice ? "Configure API key" : "APIキーを設定";
  voiceOpenAIKeyDeleteEl.textContent = englishVoice ? "Delete API key" : "APIキーを削除";
  voiceOpenAIKeyDeleteEl.disabled = !state.settings.voiceOpenAIKeyConfigured;
  voiceNoteEl.textContent = voiceProviderId === "codex_app_server"
    ? (englishVoice
      ? "Use your existing Codex login, or sign in with ChatGPT. Start with the conversation button at the bottom of the panel. Microphone access begins only when you press it."
      : "既存のCodexログインを利用できます。未ログインなら「ChatGPTにログイン」を押してください。パネル下部の会話ボタンを押すと、マイクを使った会話が始まります。")
    : voiceProviderId === "openai_realtime_byok"
      ? (englishVoice
        ? "Uses your own OpenAI API key and incurs API usage charges. Keys are stored securely on this PC."
        : "自分のOpenAI APIキーを使用する方式です。APIの利用料金が発生します。キーはこのPCに安全に保存します。")
      : (englishVoice ? "Choose Codex to use realtime conversation with your ChatGPT account." : "ChatGPTアカウントで会話するには「Codex」を選んでください。");
  renderVoiceConnection(state.settings, englishVoice);
  voiceCalendarAccessEl.checked = Boolean(state.settings.voiceCalendarAccessGranted);
  voiceCalendarLabelEl.textContent = englishVoice
    ? "Allow today's calendar and event creation during conversation"
    : "会話中に予定を読み取り・追加する";
  voiceCalendarNoteEl.textContent = englishVoice
    ? "Connect Google Calendar separately. You confirm event details before each new event is created."
    : "Google Calendarへの接続も必要です。予定を追加するときは、日時と内容を確認してから作成します。";
  renderSegment(voiceLayoutEl, [
    { id: "compact", label: state.settings.language === "en" ? "Compact" : "コンパクト" },
    { id: "expanded", label: state.settings.language === "en" ? "Expanded" : "展開" },
  ], state.settings.voiceLaneLayout ?? "compact", (layout) => update("settings.setVoiceLayout", { layout }), !voiceEnabled);
  renderPocketApps(state);
  renderCodexSandbox(state.codexGenerationSandbox, state.settings.language);
  generationState = state.pocketAppGeneration ?? generationState;
  renderPocketGeneration(generationState, state.settings.language);
  renderCapabilityHistory(state);
  const attachmentEnglish = state.settings.language === "en";
  document.querySelector("[data-auto-hide-handle-label]").textContent = attachmentEnglish ? "Automatically hide the top entry" : "上部の入口を自動で隠す";
  document.querySelector("[data-auto-hide-handle-note]").textContent = attachmentEnglish ? "Move near the top to reveal the entry, then hover over it to open the panel." : "上部にマウスを近づけると入口が現れ、入口にホバーするとパネルが開きます。";
  autoHideHandleEl.checked = Boolean(state.settings.autoHideTopHandle);
  document.querySelector("[data-attachment-heading]").textContent = attachmentEnglish ? "Screen edge attachment" : "上端とのつながり";
  document.querySelector("[data-automatic-attachment-label]").textContent = attachmentEnglish ? "Automatically cover the top on screens without a notch" : "ノッチがない画面では自動で上端まで覆う";
  document.querySelector("[data-reduce-motion-label]").textContent = attachmentEnglish ? "Reduce motion" : "動きを減らす";
  renderSegment(attachmentEl, [
    { id: "preserveMenu", label: attachmentEnglish ? "Keep narrow entry" : "細い入口を残す" },
    { id: "coverMenu", label: attachmentEnglish ? "Cover screen edge" : "上端まで覆う" },
  ], state.settings.panelAttachmentStyle, (style) => update("settings.setPanelAttachment", { style }));
  automaticAttachmentEl.checked = Boolean(state.settings.automaticScreenEdgeAttachment);
  reduceMotionEl.checked = Boolean(state.settings.reduceMotion);
  disableFullscreenEl.checked = state.settings.disableTopEdgeInFullscreen !== false;
  clipboardPrivateEl.checked = Boolean(state.settings.clipboardPrivateMode);
  libraryAutoClipboardEl.checked = Boolean(state.settings.libraryAutoImportClipboardImages);
  renderStickySettings();
  startupEl.checked = Boolean(state.settings.startWithWindows);
  startupStatusEl.textContent = state.settings.startWithWindowsRegistered ? t("registered") : t("off");
  autoUpdatesEl.checked = state.settings.autoCheckForUpdates !== false;
  updateStatusEl.textContent = state.updater?.message ?? "";
  navigation.render(state.settings.language);
  if (state.openSettingsCategory) navigation.select(state.openSettingsCategory);
}

function renderVoiceConnection(settings, english) {
  const row = document.querySelector("[data-voice-codex-row]");
  row.hidden = settings.voiceProviderId !== "codex_app_server";
  const status = document.querySelector("[data-voice-codex-status]");
  const login = document.querySelector("[data-voice-codex-login]");
  const retry = document.querySelector("[data-voice-codex-retry]");
  const cancel = document.querySelector("[data-voice-codex-cancel]");
  const waiting = settings.voiceLoginStatus === "waiting";
  const messages = english ? {
    ready: "Ready — start a conversation from the panel", signedOut: "Sign in with ChatGPT to continue",
    schemaMismatch: "Codex could not be verified. Update Codex, then reconnect.",
    capabilityBlocked: "Realtime conversation is unavailable for this account", unavailable: "Connecting, or waiting to reconnect…",
    disabled: "Enable realtime conversation first",
  } : {
    ready: "利用可能です。パネルから会話を開始できます。", signedOut: "ChatGPTへのログインが必要です。",
    schemaMismatch: "Codexの動作を確認できませんでした。Codexを更新して再接続してください。",
    capabilityBlocked: "このアカウントでリアルタイム会話を利用できません。", unavailable: "接続を確認しています。失敗した場合は再接続してください。",
    disabled: "先にリアルタイム会話を有効にしてください。",
  };
  status.textContent = waiting ? (english ? "Complete sign-in in your browser" : "ブラウザでログインを完了してください。")
    : settings.voiceErrorCode === "codex_executable_missing" ? (english ? "Install Codex, then reconnect" : "Codexをインストールして再接続してください。")
    : messages[settings.voiceAvailability] ?? messages.unavailable;
  login.textContent = english ? "Sign in with ChatGPT" : "ChatGPTにログイン";
  retry.textContent = english ? "Reconnect" : "再接続";
  cancel.textContent = english ? "Cancel sign-in" : "ログインをキャンセル";
  login.disabled = retry.disabled = !settings.voiceEnabled || waiting;
  cancel.hidden = !waiting;
}

document.querySelector("[data-voice-codex-login]").addEventListener("click", () => update("settings.loginVoice"));
document.querySelector("[data-voice-codex-retry]").addEventListener("click", () => update("settings.retryVoice"));
document.querySelector("[data-voice-codex-cancel]").addEventListener("click", () => update("settings.cancelVoiceLogin"));

function renderCodexSandbox(sandbox, language) {
  const english = language === "en";
  const ready = sandbox?.ready === true;
  codexSandboxHeadingEl.textContent = english ? "Codex generation sandbox" : "Codex生成sandbox";
  codexSandboxBadgeEl.textContent = ready
    ? (english ? "Ready" : "準備済み")
    : (english ? "Not ready" : "未準備");
  codexSandboxCheckEl.textContent = english ? "Check again" : "状態を再確認";
  codexSandboxSetupEl.textContent = ready
    ? (english ? "Repair" : "修復")
    : (english ? "Set up / Repair" : "セットアップ／修復");
  codexSandboxSetupEl.disabled = sandbox?.setupAvailable !== true;
  codexSandboxCheckEl.disabled = !sandbox;
  if (!sandbox) {
    codexSandboxNoteEl.textContent = english
      ? "Sandbox readiness is unavailable."
      : "sandboxの準備状態を確認できません。";
    codexSandboxStatusEl.textContent = "";
    return;
  }
  codexSandboxNoteEl.textContent = sandbox.setupAvailable !== true
    ? (english
      ? "Setup and repair are disabled until HoverPocket ships a signed, reparse-safe native helper and verifies the complete Codex resource set."
      : "署名済みでreparse-safeなnative helperとCodexの必要ファイル一式を検証できるまで、セットアップと修復は無効です。")
    : ready
    ? sandbox.restartRequired
      ? (english
        ? "Readback passed. Restart HoverPocket before enabling generation. Runtime generation never requests UAC."
        : "readbackに合格しました。生成を有効にする前にHoverPocketを再起動してください。通常の生成時にUACは表示しません。")
      : (english
        ? "The fixed Codex binary and dedicated control-plane passed readback. Runtime generation never requests UAC."
        : "固定Codexと専用control-planeのreadbackに合格しています。通常の生成時にUACは表示しません。")
    : (english
      ? "Select the official Codex 0.145.0 executable. After native confirmation, Windows shows one UAC prompt only for setup or repair."
      : "公式Codex 0.145.0の実行ファイルを選択します。ネイティブ確認後、セットアップまたは修復時だけWindowsのUACが1回表示されます。");
  codexSandboxStatusEl.textContent = [
    `setup v${sandbox.setupVersion}`,
    sandbox.errorCode,
  ].filter(Boolean).join(" · ");
}

function renderCapabilityHistory(state) {
  const english = state.settings.language === "en";
  const governance = state.capabilityDataGovernance;
  capabilityHistoryHeadingEl.textContent = english ? "Audit logs and execution history" : "監査ログと実行履歴";
  capabilityHistoryClearEl.textContent = english ? "Delete history" : "履歴を削除";
  capabilityHistoryClearEl.disabled = governance?.available !== true;
  capabilityHistoryNoteEl.textContent = english
    ? "Deleting removes receipt content and audit logs. Minimal completion tombstones remain to prevent duplicate execution."
    : "削除後も重複実行を防ぐ最小限の実行済み情報は残ります。";
  renderSegment(capabilityRetentionEl, [
    { id: "sevenDays", label: english ? "7 days" : "7日" },
    { id: "thirtyDays", label: english ? "30 days" : "30日" },
    { id: "ninetyDays", label: english ? "90 days" : "90日" },
    { id: "forever", label: english ? "Forever" : "無期限" },
  ], state.settings.capabilityDataRetentionPeriod ?? "ninetyDays", (period) => {
    update("settings.setCapabilityRetention", { period });
  }, governance?.available !== true);
  capabilityHistorySummaryEl.textContent = governance?.available === true
    ? english
      ? `${governance.auditFileCount} audit files · ${governance.storedReceiptCount} stored receipts · ${governance.redactedTombstoneCount} redacted tombstones`
      : `監査ファイル ${governance.auditFileCount}件・保存済み履歴 ${governance.storedReceiptCount}件・削除済み墓標 ${governance.redactedTombstoneCount}件`
    : english
      ? "History storage is unavailable."
      : "履歴ストレージを利用できません。";
}

function renderPocketApps(state) {
  pocketAppListEl.replaceChildren();
  if (state.settings.todayFocusRemoved) {
    const restore = document.createElement("button");
    restore.type = "button";
    restore.textContent = state.settings.language === "en" ? "Restore Focus tool" : "Focusツールを復元";
    restore.addEventListener("click", () => update("settings.restoreTodayFocus"));
    pocketAppListEl.append(restore);
  }
  const apps = state.pocketApps ?? [];
  if (!apps.length) {
    const empty = document.createElement("p");
    empty.className = "settings-note";
    empty.textContent = state.settings.language === "en"
      ? "No personal tools yet."
      : "自作ツールはまだありません。";
    pocketAppListEl.append(empty);
    return;
  }

  for (const app of apps) {
    const card = document.createElement("article");
    card.className = "pocket-app-card";
    const heading = document.createElement("div");
    heading.className = "pocket-app-heading";
    const name = document.createElement("strong");
    name.textContent = app.name;
    const version = document.createElement("span");
    version.textContent = `v${app.version}`;
    heading.append(name, version);

    const intent = document.createElement("p");
    intent.textContent = app.intent;
    const capabilities = document.createElement("code");
    capabilities.textContent = (app.capabilities ?? []).join(" · ");
    const boundary = document.createElement("p");
    boundary.className = "settings-note";
    boundary.textContent = state.settings.language === "en"
      ? "Definition, user data, and receipts are stored separately."
      : "定義、ユーザーデータ、実行履歴は分離して保持します。";
    card.append(heading, intent, capabilities, boundary);
    if (app.appId === "local.example.today-focus") {
      const remove = document.createElement("button");
      remove.type = "button";
      remove.textContent = state.settings.language === "en" ? "Remove, preserve data" : "削除（データ保持）";
      remove.addEventListener("click", () => update("settings.removeTodayFocus"));
      card.append(remove);
    }
    pocketAppListEl.append(card);
  }
}

let generationModelsRequested = false;
function renderGenerationModels(settings, generation, language) {
  const models = settings.pocketToolModels ?? [];
  const model = settings.pocketToolModel;
  const effort = settings.pocketToolReasoningEffort ?? "medium";
  generationModelEl.replaceChildren(...models.map(choice => new Option(choice.displayName, choice.model)));
  if (!models.some(choice => choice.model === model)) {
    generationModelEl.add(new Option(model + (language === "en" ? " (check availability)" : "（利用状況を確認中）"), model));
  }
  generationModelEl.value = model;
  const choice = models.find(choice => choice.model === model);
  generationEffortEl.replaceChildren(...(choice?.efforts ?? [effort]).map(value => new Option(value, value)));
  if (choice && !choice.efforts.includes(effort)) generationEffortEl.add(new Option(effort + "（利用不可）", effort));
  generationEffortEl.value = effort;
  const busy = generation.phase === "generating" || generation.phase === "installing";
  generationModelEl.disabled = busy || models.length === 0;
  generationEffortEl.disabled = busy || !choice;
  generationModelRefreshEl.disabled = busy;
  generationModelRefreshEl.textContent = language === "en" ? "Refresh models" : "モデル一覧を更新";
  document.querySelector("[data-generation-model-note]").textContent = language === "en" ? "Changes apply to the next generation." : "モデルと推論の変更は次の生成から反映します。";
  if (!generationModelsRequested && models.length === 0) {
    generationModelsRequested = true;
    queueMicrotask(() => update("settings.loadGenerationModels"));
  }
}

generationModelRefreshEl.addEventListener("click", () => update("settings.loadGenerationModels"));
generationModelEl.addEventListener("change", () => {
  const choice = currentState.settings.pocketToolModels.find(item => item.model === generationModelEl.value);
  if (!choice) return;
  const effort = choice.efforts.includes(generationEffortEl.value) ? generationEffortEl.value : choice.defaultReasoningEffort;
  update("settings.setGenerationOptions", { model: choice.model, effort });
});
generationEffortEl.addEventListener("change", () => update("settings.setGenerationOptions", { model: generationModelEl.value, effort: generationEffortEl.value }));

function renderPocketGeneration(generation, language) {
  const enabled = Boolean(currentState?.settings?.aiNativeEnabled && generation);
  pocketGenerationEl.hidden = !enabled;
  if (!enabled) {
    generationState = null;
    generationTarget.clear();
    return;
  }

  generationState = generation;
  renderGenerationModels(currentState.settings, generation, language);
  pocketGenerationNoteEl.textContent = language === "en"
    ? "Codex returns definition files only. HoverPocket revalidates exact bytes, previews, permissions, grants, and tests before explicit approval."
    : "Codexは定義ファイルだけを返します。HoverPocketがbytes・preview・権限・grant・testsを再検証し、明示承認後にだけ導入します。";
  pocketGenerateEl.textContent = language === "en" ? "Generate & Validate" : "生成して検証";
  pocketCancelEl.textContent = language === "en" ? "Cancel" : "キャンセル";
  pocketCancelEl.hidden = generation.phase !== "generating";
  pocketGenerateEl.disabled = generation.phase === "generating"
    || generation.phase === "installing"
    || Boolean(generation.proposal)
    || Boolean(generation.workspaceBackup?.pending)
    || generation.generatorAvailable === false;

  const updateTarget = generationTarget.value;
  pocketGenerationUpdateSelectionEl.hidden = updateTarget === null;
  pocketGenerationUpdateTargetEl.textContent = updateTarget === null
    ? ""
    : (language === "en" ? `Update target: ${updateTarget}` : `更新対象: ${updateTarget}`);
  pocketGenerationClearTargetEl.textContent = language === "en" ? "Create new app instead" : "新規Appとして作成";
  renderWorkspaceBackup(generation.workspaceBackup, generation, language);

  const statusParts = [generation.phase, generation.errorCode].filter(Boolean);
  if (generation.receipt?.readbackVerified) {
    statusParts.push(language === "en"
      ? `readback verified: ${generation.receipt.action} ${generation.receipt.appId} ${generation.receipt.version ?? "-"}`
      : `readback確認済み: ${generation.receipt.action} ${generation.receipt.appId} ${generation.receipt.version ?? "-"}`);
  }
  pocketGenerationStatusEl.textContent = statusParts.join(" · ");

  pocketGenerationProposalEl.replaceChildren();
  if (generation.proposal) {
    const proposal = generation.proposal;
    const card = document.createElement("article");
    card.className = "pocket-app-card";
    const heading = document.createElement("div");
    heading.className = "pocket-app-heading";
    const title = document.createElement("strong");
    title.textContent = `${proposal.action} · ${proposal.appId} · v${proposal.version}`;
    const digest = document.createElement("span");
    digest.textContent = shortDigest(proposal.packageDigest);
    heading.append(title, digest);

    const binding = document.createElement("code");
    binding.textContent = `request=${proposal.requestId}\nbinding=${proposal.bindingDigest}\npreview=${proposal.previewDigest}`;
    const diff = document.createElement("code");
    diff.textContent = `permissions +[${proposal.permissionDiff.added.join(", ")}] -[${proposal.permissionDiff.removed.join(", ")}]\ngrants +${proposal.capabilityGrantDiff.added.length} / -${proposal.capabilityGrantDiff.removed.length}\ntests ${proposal.tests.filter((item) => item.status === item.expected).length}/${proposal.tests.length}`;
    card.append(heading, binding, diff);

    for (const preview of proposal.previews ?? []) {
      const previewTitle = document.createElement("code");
      previewTitle.textContent = `${preview.id} · ${shortDigest(preview.renderDigest)}`;
      const pre = document.createElement("pre");
      pre.textContent = JSON.stringify(preview.renderModel, null, 2).slice(0, 3000);
      card.append(previewTitle, pre);
    }

    const actions = document.createElement("div");
    actions.className = "settings-button-row";
    const reject = document.createElement("button");
    reject.type = "button";
    reject.textContent = language === "en" ? "Reject" : "拒否";
    reject.addEventListener("click", () => runGenerationAction("pocketApps.reject", {
      requestId: proposal.requestId,
      bindingDigest: proposal.bindingDigest,
    }));
    const approve = document.createElement("button");
    approve.type = "button";
    approve.textContent = language === "en" ? "Approve exact bytes & install" : "このbytesを承認して導入";
    approve.addEventListener("click", () => runGenerationAction("pocketApps.presentApproval", {}));
    approve.disabled = proposal.activationAllowed !== true;
    actions.append(reject, approve);
    card.append(actions);
    if (proposal.activationAllowed !== true) {
      const previewOnly = document.createElement("p");
      previewOnly.className = "settings-note";
      previewOnly.textContent = language === "en"
        ? "Real Codex output is preview-only until the storage and process isolation gates are complete."
        : "実Codexの生成物は保存先・process隔離の追加検証が完了するまでpreviewのみです。";
      card.append(previewOnly);
    }
    pocketGenerationProposalEl.append(card);
  }

  pocketGenerationManagedEl.replaceChildren();
  const healthByApp = new Map((generation.appHealth ?? []).map((item) => [item.appId, item]));
  for (const app of generation.managedApps ?? []) {
    const card = document.createElement("article");
    card.className = "pocket-app-card";
    const heading = document.createElement("div");
    heading.className = "pocket-app-heading";
    const name = document.createElement("strong");
    name.textContent = app.appId;
    const version = document.createElement("span");
    version.textContent = `${app.state} · v${app.version ?? "-"}`;
    heading.append(name, version);
    const digest = document.createElement("code");
    digest.textContent = shortDigest(app.packageDigest);
    const health = healthByApp.get(app.appId);
    const healthLine = document.createElement("p");
    healthLine.className = "settings-note";
    if (health?.status === "unused") {
      healthLine.textContent = language === "en"
        ? "Unused for 30+ days. You can disable it if no longer needed."
        : "30日以上未使用です。必要なければ無効化できます。";
    } else if (health?.status === "attention") {
      healthLine.textContent = language === "en"
        ? `Needs attention: ${health.reasonCode}`
        : `要確認: ${health.reasonCode}`;
    } else if (health?.status === "disabled") {
      healthLine.textContent = language === "en" ? "Disabled" : "無効化済み";
    } else {
      healthLine.textContent = language === "en" ? "Healthy" : "正常";
    }
    const actions = document.createElement("div");
    actions.className = "settings-button-row";

    const updateButton = document.createElement("button");
    updateButton.type = "button";
    updateButton.textContent = language === "en" ? "Update" : "更新";
    updateButton.addEventListener("click", () => {
      generationTarget.select(app.appId);
      renderPocketGeneration(generationState, language);
      pocketGenerationRequestEl.focus();
    });
    actions.append(updateButton);

    if (app.state === "enabled") {
      const disableButton = document.createElement("button");
      disableButton.type = "button";
      disableButton.textContent = language === "en" ? "Disable" : "無効化";
      disableButton.addEventListener("click", () => runGenerationAction("pocketApps.disable", { appId: app.appId }));
      actions.append(disableButton);
    } else if (app.state === "disabled") {
      const enableButton = document.createElement("button");
      enableButton.type = "button";
      enableButton.textContent = language === "en" ? "Enable" : "有効化";
      enableButton.addEventListener("click", () => runGenerationAction("pocketApps.enable", { appId: app.appId }));
      actions.append(enableButton);
    }

    for (const rollbackVersion of app.rollbackVersions ?? []) {
      const rollbackButton = document.createElement("button");
      rollbackButton.type = "button";
      rollbackButton.textContent = language === "en" ? `Rollback ${rollbackVersion}` : `${rollbackVersion}へ戻す`;
      rollbackButton.addEventListener("click", () => runGenerationAction("pocketApps.prepareRollback", {
        appId: app.appId,
        version: rollbackVersion,
      }));
      actions.append(rollbackButton);
    }

    const removeButton = document.createElement("button");
    removeButton.type = "button";
    removeButton.className = "danger";
    removeButton.textContent = language === "en" ? "Remove, preserve data" : "削除（データ保持）";
    removeButton.addEventListener("click", () => runGenerationAction("pocketApps.removePreservingData", { appId: app.appId }));
    actions.append(removeButton);

    card.append(heading, digest, healthLine, actions);
    if (generation.workspaceBackup?.pending) {
      actions.querySelectorAll("button").forEach((button) => { button.disabled = true; });
    }
    pocketGenerationManagedEl.append(card);
  }

  for (const issue of generation.managementIssues ?? []) {
    const card = document.createElement("article");
    card.className = "pocket-app-card";
    const heading = document.createElement("div");
    heading.className = "pocket-app-heading";
    const name = document.createElement("strong");
    name.textContent = issue.appId;
    const status = document.createElement("span");
    status.textContent = language === "en" ? "Needs repair" : "要修復";
    heading.append(name, status);
    const error = document.createElement("code");
    error.textContent = issue.errorCode;
    const actions = document.createElement("div");
    actions.className = "settings-button-row";
    if (issue.migrationAvailable === true && typeof issue.suggestedVersion === "string") {
      const migrationButton = document.createElement("button");
      migrationButton.type = "button";
      migrationButton.textContent = language === "en" ? "Prepare compatibility update" : "互換更新を準備";
      migrationButton.addEventListener("click", () => runGenerationAction(
        "pocketApps.prepareCapabilityMigration",
        { appId: issue.appId, targetVersion: issue.suggestedVersion },
      ));
      actions.append(migrationButton);
    }
    const removeButton = document.createElement("button");
    removeButton.type = "button";
    removeButton.className = "danger";
    removeButton.textContent = language === "en" ? "Remove, preserve data" : "削除（データ保持）";
    removeButton.disabled = issue.removalAllowed !== true;
    removeButton.addEventListener("click", () => runGenerationAction(
      "pocketApps.removePreservingData",
      { appId: issue.appId },
    ));
    actions.append(removeButton);
    if (generation.workspaceBackup?.pending) {
      actions.querySelectorAll("button").forEach((button) => { button.disabled = true; });
    }
    card.append(heading, error, actions);
    pocketGenerationManagedEl.append(card);
  }
}

function renderWorkspaceBackup(workspace, generation, language) {
  const busy = generation.phase === "generating"
    || generation.phase === "installing"
    || Boolean(generation.proposal)
    || Boolean(workspace?.pending);
  pocketWorkspaceExportEl.textContent = language === "en" ? "Export workspace" : "workspaceを書き出す";
  pocketWorkspaceRestoreEl.textContent = language === "en" ? "Restore from backup" : "backupから復元";
  pocketWorkspaceExportEl.disabled = busy;
  pocketWorkspaceRestoreEl.disabled = busy;
  pocketWorkspaceNoteEl.textContent = language === "en"
    ? "OAuth, credentials, audit logs, and Codex workspaces are excluded. Restore revalidates every hash, schema, permission, and data entry."
    : "OAuth、credential、監査ログ、Codex workspaceは含みません。復元は全hash・schema・権限・dataを再検証します。";

  const status = [];
  if (workspace?.errorCode) status.push(workspace.errorCode);
  if (workspace?.receipt?.readbackVerified) {
    status.push(language === "en"
      ? `Post-restore readback verified: ${workspace.receipt.restoredApps.length} app(s)`
      : `復元後readback確認済み: ${workspace.receipt.restoredApps.length}件`);
  } else if (workspace?.lastBackupDigest) {
    status.push(language === "en"
      ? `Backup readback verified: ${shortDigest(workspace.lastBackupDigest)}`
      : `backup readback確認済み: ${shortDigest(workspace.lastBackupDigest)}`);
  }
  pocketWorkspaceStatusEl.textContent = status.join(" · ");

  pocketWorkspacePreviewEl.replaceChildren();
  if (!workspace?.pending) return;
  const proposal = workspace.pending;
  const card = document.createElement("article");
  card.className = "pocket-app-card";
  const heading = document.createElement("div");
  heading.className = "pocket-app-heading";
  const title = document.createElement("strong");
  title.textContent = language === "en" ? "Restore preview" : "復元preview";
  const digest = document.createElement("span");
  digest.textContent = shortDigest(proposal.backupDigest);
  heading.append(title, digest);
  card.append(heading);
  for (const change of proposal.changes ?? []) {
    const line = document.createElement("code");
    line.textContent = `${change.action} · ${change.appId} · ${change.fromVersion ?? "-"} → ${change.toVersion} · state ${change.fromLifecycleState ?? "-"} → ${change.toLifecycleState} · permissions +${change.addedPermissions.length}/-${change.removedPermissions.length} · data ${change.dataChanged ? "changed" : "same"}`;
    card.append(line);
  }
  const actions = document.createElement("div");
  actions.className = "settings-button-row";
  const cancel = document.createElement("button");
  cancel.type = "button";
  cancel.textContent = language === "en" ? "Cancel" : "取消";
  cancel.addEventListener("click", () => runGenerationAction("pocketApps.cancelRestore"));
  const approve = document.createElement("button");
  approve.type = "button";
  approve.textContent = language === "en" ? "Review restore" : "復元内容を確認";
  approve.addEventListener("click", () => runGenerationAction("pocketApps.presentRestoreApproval"));
  actions.append(cancel, approve);
  card.append(actions);
  pocketWorkspacePreviewEl.append(card);
}

async function runGenerationAction(method, params = undefined) {
  try {
    pocketGenerationStatusEl.textContent = "";
    generationState = await request(method, params);
    if (generationState.receipt?.readbackVerified) {
      generationTarget.clear();
    }
    renderPocketGeneration(generationState, currentState.settings.language);
  } catch (error) {
    pocketGenerationStatusEl.textContent = String(error?.message ?? error);
  }
}

function shortDigest(value) {
  if (!value) return "-";
  return value.length > 22 ? `${value.slice(0, 22)}…` : value;
}

function renderStickySettings() {
  stickyUndoToastEl.checked = stickyState?.preferences?.showUndoToast !== false;
  renderSegment(stickyGridSizeEl, ["small", "medium", "large"].map((size) => ({
    id: size,
    label: labelForSize(size),
  })), stickyState?.preferences?.gridSize ?? "medium", async (gridSize) => {
    stickyState = await request("sticky.setGridSize", { gridSize });
    renderStickySettings();
    statusEl.textContent = t("saved");
  });
}

function renderProviderSelection(state) {
  renderSegment(providerSelectionEl, [
    { id: "last", label: t("rememberLastProvider") },
    { id: "fixed", label: t("fixedProvider") },
  ], state.settings.rememberLastSelectedProvider === false ? "fixed" : "last", (mode) => {
    update("settings.setProviderSelection", { rememberLast: mode === "last" });
  });

  preferredProviderEl.replaceChildren();
  for (const provider of state.providers) {
    const option = document.createElement("option");
    option.value = provider.id;
    option.textContent = provider.title;
    option.selected = provider.id === state.settings.preferredProviderId;
    preferredProviderEl.append(option);
  }
  preferredProviderEl.disabled = state.settings.rememberLastSelectedProvider !== false;
}

function renderSegment(root, options, selectedId, onSelect, disabled = false) {
  root.replaceChildren();
  for (const option of options) {
    const button = document.createElement("button");
    button.type = "button";
    button.textContent = option.label;
    button.disabled = disabled;
    button.setAttribute("aria-pressed", String(option.id === selectedId));
    button.addEventListener("click", () => onSelect(option.id));
    root.append(button);
  }
}

function renderProviders(state) {
  providerListEl.replaceChildren();
  for (const providerId of state.settings.providerOrder) {
    const provider = (state.allProviders ?? state.providers).find((candidate) => candidate.id === providerId)
      ?? { id: providerId, title: providerId };
    const row = document.createElement("div");
    row.className = "provider-row";

    const visible = document.createElement("label");
    visible.className = "provider-visible";
    const checkbox = document.createElement("input");
    checkbox.type = "checkbox";
    checkbox.checked = state.settings.providerVisibility[provider.id] !== false;
    checkbox.addEventListener("change", () => {
      update("settings.setProviderVisibility", { id: provider.id, visible: checkbox.checked });
    });
    const title = document.createElement("span");
    title.className = "provider-title";
    title.textContent = provider.title;
    visible.append(checkbox, title);

    const actions = document.createElement("div");
    actions.className = "provider-actions";
    const up = moveButton(t("up"), provider.id, "up");
    const down = moveButton(t("down"), provider.id, "down");
    actions.append(up, down);

    row.append(visible, actions);
    providerListEl.append(row);
  }
}

function moveButton(label, id, direction) {
  const button = document.createElement("button");
  button.type = "button";
  button.textContent = label;
  button.addEventListener("click", () => {
    update("settings.moveProvider", { id, direction });
  });
  return button;
}

startupEl.addEventListener("change", () => {
  update("settings.setStartWithWindows", { enabled: startupEl.checked });
});

autoUpdatesEl.addEventListener("change", () => {
  update("settings.setAutoCheckForUpdates", { enabled: autoUpdatesEl.checked });
});

libraryAutoClipboardEl.addEventListener("change", () => { update("settings.setLibraryAutoImportClipboardImages", { enabled: libraryAutoClipboardEl.checked }); });
clipboardPrivateEl.addEventListener("change", () => {
  update("settings.setClipboardPrivateMode", { enabled: clipboardPrivateEl.checked });
});

preferredProviderEl.addEventListener("change", () => {
  update("settings.setPreferredProvider", { id: preferredProviderEl.value });
});

codexActionsEl.addEventListener("change", () => update("settings.setCodexAllowAllAppActions", {enabled:codexActionsEl.checked}));
aiNativeEl.addEventListener("change", () => {
  update("settings.setAiNativeEnabled", { enabled: aiNativeEl.checked });
});

voiceEnabledEl.addEventListener("change", () => {
  update("settings.setVoiceEnabled", { enabled: voiceEnabledEl.checked });
});

voiceOpenAIKeyConfigureEl.addEventListener("click", () => {
  update("settings.configureVoiceOpenAIKey");
});

voiceOpenAIKeyDeleteEl.addEventListener("click", () => {
  update("settings.deleteVoiceOpenAIKey");
});

voiceCalendarAccessEl.addEventListener("change", () => {
  update("settings.setVoiceCalendarAccess", { enabled: voiceCalendarAccessEl.checked });
});

capabilityHistoryClearEl.addEventListener("click", () => {
  update("settings.clearCapabilityHistory");
});

codexSandboxCheckEl.addEventListener("click", () => {
  update("settings.checkCodexGenerationSandbox");
});

codexSandboxSetupEl.addEventListener("click", () => {
  update("settings.setupCodexGenerationSandbox");
});


disableFullscreenEl.addEventListener("change", () => {
  update("settings.setDisableTopEdgeInFullscreen", { disabled: disableFullscreenEl.checked });
});

checkUpdatesEl.addEventListener("click", async () => {
  checkUpdatesEl.disabled = true;
  try {
    statusEl.textContent = "";
    updateStatusEl.textContent = t("checkingForUpdates");
    const result = await request("updates.check");
    updateStatusEl.textContent = result?.message ?? t("saved");
  } catch (error) {
    updateStatusEl.textContent = String(error?.message ?? error);
  } finally {
    checkUpdatesEl.disabled = false;
  }
});

stickyUndoToastEl.addEventListener("change", async () => {
  try {
    statusEl.textContent = "";
    stickyState = await request("sticky.setUndoToastVisible", { visible: stickyUndoToastEl.checked });
    renderStickySettings();
    statusEl.textContent = t("saved");
  } catch (error) {
    statusEl.textContent = String(error?.message ?? error);
    renderStickySettings();
  }
});

pocketGenerateEl.addEventListener("click", async () => {
  const text = pocketGenerationRequestEl.value.trim();
  if (!text) return;
  await runGenerationAction("pocketApps.generate", {
    request: text,
    updatingAppId: generationTarget.value,
  });
  if (generationState?.phase === "awaiting_approval") {
    generationTarget.clear();
    renderPocketGeneration(generationState, currentState.settings.language);
  }
});

pocketGenerationClearTargetEl.addEventListener("click", () => {
  generationTarget.clear();
  renderPocketGeneration(generationState, currentState.settings.language);
  pocketGenerationRequestEl.focus();
});

pocketCancelEl.addEventListener("click", () => {
  runGenerationAction("pocketApps.cancelGeneration");
});

pocketWorkspaceExportEl.addEventListener("click", () => {
  runGenerationAction("pocketApps.exportBackup");
});

pocketWorkspaceRestoreEl.addEventListener("click", () => {
  runGenerationAction("pocketApps.prepareRestore");
});

resetEl.addEventListener("click", () => {
  update("settings.resetDefaults");
});

resetBindingEl.addEventListener("click", () => {
  update("settings.resetPanelBinding");
});

openDataFolderEl.addEventListener("click", async () => {
  try {
    await request("settings.openDataFolder");
    statusEl.textContent = t("opened");
  } catch (error) {
    statusEl.textContent = String(error?.message ?? error);
  }
});

async function update(method, params = undefined) {
  try {
    statusEl.textContent = "";
    const state = await request(method, params);
    render(state);
    statusEl.textContent = t("saved");
  } catch (error) {
    statusEl.textContent = String(error?.message ?? error);
    render(currentState);
  }
}

automaticAttachmentEl.addEventListener("change", () => update("settings.setPanelAttachment", { automatic: automaticAttachmentEl.checked }));
autoHideHandleEl.addEventListener("change", () => update("settings.setAutoHideTopHandle", { enabled: autoHideHandleEl.checked }));
reduceMotionEl.addEventListener("change", () => update("settings.setPanelAttachment", { reduceMotion: reduceMotionEl.checked }));
