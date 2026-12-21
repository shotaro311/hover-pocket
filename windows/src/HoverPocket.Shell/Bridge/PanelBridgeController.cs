using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using HoverPocket.Shell.Capabilities;
using HoverPocket.Shell.Configuration;
using HoverPocket.Shell.Providers;
using HoverPocket.Shell.Providers.Calculator;
using HoverPocket.Shell.Providers.Calendar;
using HoverPocket.Shell.Providers.Clipboard;
using HoverPocket.Shell.Providers.Controls;
using HoverPocket.Shell.Providers.Sticky;
using HoverPocket.Shell.Providers.Timer;
using HoverPocket.Shell.Providers.Weather;
using HoverPocket.Shell.PocketApps;
using HoverPocket.Shell.Services;
using HoverPocket.Shell.Settings;
using HoverPocket.Shell.Voice;

namespace HoverPocket.Shell.Bridge;

internal enum BridgeSurface
{
    Panel,
    Settings
}

internal sealed partial class PanelBridgeController : IDisposable
{
    public HoverPocket.Assets.AssetStore AssetLibrary { get; }
    internal ClipboardHistoryStore ClipboardHistoryForVerify => _clipboardBridgeController.StoreForVerify;
    internal int SettingsSurfacesForVerify => _dispatchers.Count(item => item.Value == BridgeSurface.Settings);
    public Func<string, string?, Task>? AssetCaptureRequested { get; set; }
    private HoverPocket.Shell.Capture.CaptureController? _capture;
    private (bool Recording, bool Stopping) _publishedCapture;
    internal HoverPocket.Shell.Capture.CaptureController? VoiceCapture
    {
        get => _capture;
        set
        {
            if (_capture is not null) _capture.StateChanged -= OnCaptureStateChanged;
            _capture = value;
            if (value is not null) value.StateChanged += OnCaptureStateChanged;
        }
    }

    private long _captureRevision;
    private (bool Recording, bool Stopping) CaptureState() =>
        _capture is { } capture && (capture.Recording || capture.StoppingRecording) ? (true, capture.StoppingRecording) : (false, false);

    /// <summary>The panel header shows a stop button while a recording runs, so publish only when that changes.</summary>
    private void OnCaptureStateChanged()
    {
        if (System.Windows.Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(OnCaptureStateChanged);
            return;
        }
        if (_disposed) return;
        _ = PostEventAsync("capture.changed", BuildCaptureToolState());
        if (CaptureState() == _publishedCapture) return;
        _publishedCapture = CaptureState();
        _captureRevision++;
        _ = PostStateEventAsync("state.changed");
    }

    /// <summary>Only acknowledges the request: the button follows <c>state.changed</c>, so a late reply cannot redraw it.</summary>
    private Task<object?> StopRecordingFromPanelAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        var accepted = _capture is { Recording: true, StoppingRecording: false };
        if (accepted) _ = _capture!.StopRecordingAsync();
        return Task.FromResult<object?>(new { accepted });
    }
    internal Func<string?, CancellationToken, Task<bool>>? VoiceLibraryRequested { get; set; }
    internal Func<Task>? ChatRequested { get; set; }
    internal Func<System.Windows.Window?>? ChatApprovalOwner { get; set; }
    private readonly ICodexVoiceDynamicToolRuntime _chatTools;
    internal CodexChatCoordinator CreateChatCoordinator() => CodexChatRuntime.Create(
        Path.Combine(_settingsStore.RootDirectory, "CodexVoice"), _chatTools);
    internal async Task LoginChatAsync(CancellationToken token)
    {
        using var login = new CodexVoiceAccountLogin();
        using var cancellation = token.Register(login.Cancel);
        await login.StartAsync(Path.Combine(_settingsStore.RootDirectory, "CodexVoice"), token);
        while (login.Status == "waiting") await Task.Delay(150, token);
        if (login.Status != "succeeded") throw new CodexAppServerProtocolException("chat_login_failed");
        OnChatGptSignedIn();
    }
    public HoverPocket.Shell.Providers.Assets.AssetPlaybackOwner AssetPlayback { get; } = new();
    private readonly ProviderRegistry _providerRegistry;
    private readonly UserSettingsStore _settingsStore;
    private readonly IStartupRegistrationService _startupRegistration;
    private readonly UpdaterService _updaterService;
    private readonly CalculatorBridgeHandlers _calculatorBridgeHandlers = new();
    private readonly CalendarBridgeController _calendarBridgeController;
    private readonly WeatherStore _weatherStore;
    private readonly WeatherService _weatherService;
    private WeatherForecast? _lastWeatherForecast;
    private readonly ClipboardBridgeController _clipboardBridgeController;
    private readonly ControlsBridgeController _controlsBridgeController = new();
    private readonly StickyBridgeController _stickyBridgeController;
    private readonly TimerBridgeHandlers _timerBridgeHandlers;
    private readonly PocketCapabilityHandlerSet _capabilityHandlers;
    private readonly CapabilityBroker? _capabilityBroker;
    private readonly CapabilityDataGovernanceController? _capabilityDataGovernance;
    private readonly TodayFocusTextAdapter? _todayFocusTextAdapter;
    private readonly PocketAppHostController? _pocketAppHostController;
    private readonly PocketAppActivationLease? _aiNativeExecutionLease;
    private readonly PocketAppGenerationController? _pocketAppGenerationController;
    private readonly PocketAppRuntimeActivationRegistry? _generatedPocketApps;
    private readonly ICodexGenerationSandboxProvisioner _codexGenerationSandboxProvisioner;
    private readonly VoiceProviderCoordinator _voiceCoordinator;
    private readonly CodexVoiceAccountLogin _voiceLogin = new();
    private readonly IOpenAIRealtimeCredentialStore _openAIRealtimeCredentialStore;
    private readonly bool _externalIntegrationsEnabled;
    private readonly VoiceE2EReceiptStore? _voiceE2EReceiptStore;
    private readonly UserSettings? _isolatedVoiceE2EDefaults;
    private readonly VoiceTimerApprovalCoordinator _voiceTimerApprovalCoordinator = new();
    private readonly VoiceCalendarCreateApprovalCoordinator _voiceCalendarCreateApprovalCoordinator = new();
    private readonly SemaphoreSlim _voiceSettingsTransitionGate = new(1, 1);
    private readonly Dictionary<BridgeDispatcher, BridgeSurface> _dispatchers = [];
    private readonly AsyncLocal<BridgeSurface?> _requestSurface = new();
    private readonly object _previewFrameSync = new();
    private Func<string, CancellationToken, Task<PocketAppStateTransitionLease>>? _pocketAppStateTransitionBegin;
    private Func<PocketAppStateTransitionLease, Task>? _pocketAppStateTransitionComplete;
    private Func<System.Windows.Window?>? _voiceApprovalOwner;
    private string _selectedProviderId;
    private MediaPreviewFrame? _pendingPreviewFrame;
    private bool _previewPostScheduled;
    private bool _panelOpen;
    private VoiceLaneMode _resolvedVoiceLaneMode;
    private volatile bool _voiceRuntimeActive;
    private bool _disposed;
    private string? _assetDropPreviousProvider;
    private bool _assetDropCompleted;
    public bool AssetsVisible => IsVisible("assets");
    public async Task BeginAssetDropAsync()
    {
        if (!AssetsVisible || _assetDropPreviousProvider is not null) return;
        _assetDropPreviousProvider = _selectedProviderId; _assetDropCompleted = false; _selectedProviderId = "assets";
        await PublishStateAsync(CancellationToken.None);
    }
    public async Task CancelAssetDropAsync() { if (!_assetDropCompleted) await FinishAssetDropAsync(false); }
    public async Task FinishAssetDropAsync(bool completed)
    {
        if (_assetDropPreviousProvider is null) return;
        if (completed) { _assetDropCompleted = true; return; }
        _selectedProviderId = IsVisible(_assetDropPreviousProvider) ? _assetDropPreviousProvider : ResolvePreferredProviderId();
        _assetDropPreviousProvider = null; _assetDropCompleted = false; await PublishStateAsync(CancellationToken.None);
    }

    public PanelBridgeController(
        ProviderRegistry providerRegistry,
        UserSettingsStore settingsStore,
        UserSettings settings,
        IStartupRegistrationService? startupRegistration = null,
        UpdaterService? updaterService = null,
        CodexVoiceCoordinator? voiceCoordinator = null,
        IOpenAIRealtimeCredentialStore? openAIRealtimeCredentialStore = null,
        CalendarStore? calendarStore = null,
        bool externalIntegrationsEnabled = true,
        VoiceE2EReceiptStore? voiceE2EReceiptStore = null,
        UserSettings? isolatedVoiceE2EDefaults = null,
        ICodexGenerationSandboxProvisioner? codexGenerationSandboxProvisioner = null,
        Func<string, CancellationToken, Task<HoverPocket.Shell.Providers.AiUsage.AiUsageResult>>? aiUsageReader = null)
    {
        _providerRegistry = providerRegistry;
        _settingsStore = settingsStore;
        var productionSettingsRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HoverPocket");
        AssetLibrary = new HoverPocket.Assets.AssetStore(string.Equals(Path.GetFullPath(settingsStore.RootDirectory), Path.GetFullPath(productionSettingsRoot), StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoverPocket", "AssetLibrary")
            : Path.Combine(settingsStore.RootDirectory, "AssetLibrary"), HoverPocket.Shell.Providers.Assets.AssetRecycle.MoveAsync);
        if (externalIntegrationsEnabled)
        {
            _assetSync = new HoverPocket.Assets.AssetSyncRunner(AssetLibrary);
            if (string.Equals(Path.GetFullPath(settingsStore.RootDirectory), Path.GetFullPath(productionSettingsRoot), StringComparison.OrdinalIgnoreCase))
                _pairing = new Sync.DevicePairingService(AssetLibrary);
        }
        var weatherRoot = Path.Combine(settingsStore.RootDirectory, "weather");
        _weatherService = new WeatherService(jmaConstsDirectory: Path.Combine(weatherRoot, "jma"));
        _weatherStore = new WeatherStore(weatherRoot, _weatherService);
        _startupRegistration = startupRegistration ?? new RunKeyStartupRegistrationService();
        _updaterService = updaterService ?? new UpdaterService();
        _openAIRealtimeCredentialStore = openAIRealtimeCredentialStore
            ?? new OpenAIRealtimeCredentialStore();
        _externalIntegrationsEnabled = externalIntegrationsEnabled;
        _codexGenerationSandboxProvisioner = codexGenerationSandboxProvisioner
            ?? new CodexGenerationSandboxProvisioner(externalIntegrationsEnabled);
        _voiceE2EReceiptStore = voiceE2EReceiptStore;
        _isolatedVoiceE2EDefaults = isolatedVoiceE2EDefaults?.Clone();
        _calendarBridgeController = new CalendarBridgeController(
            calendarStore,
            externalIntegrationsEnabled);
        var stickyStore = new StickyNotesStore(Path.Combine(settingsStore.RootDirectory, "sticky"));
        var timerStore = new TimerStore(Path.Combine(settingsStore.RootDirectory, "timer"));
        _stickyBridgeController = new StickyBridgeController(stickyStore);
        _timerBridgeHandlers = new TimerBridgeHandlers(timerStore);
        _capabilityHandlers = ProviderCapabilityCompositionRoot.Create(
            new GoogleCalendarCapabilityDataSource(_calendarBridgeController.Store),
            timerStore,
            stickyStore,
            new LiveControlsCapabilityDataSource(_controlsBridgeController));
        _timerBridgeHandlers.AlertFired += OnTimerAlertFired;
        var voiceLibrary = new VoiceLibraryCapabilities(AssetLibrary, () => VoiceCapture, System.Windows.Application.Current.Dispatcher,
            (id, token) => VoiceLibraryRequested?.Invoke(id, token) ?? Task.FromResult(false));
        voiceLibrary.Register(_capabilityHandlers);
        _timerBridgeHandlers.AlertChanged += OnTimerAlertChanged;
        CurrentSettings = UserSettingsStore.NormalizeForBootstrap(settings, providerRegistry.ProviderIds);
        CapabilityDataGovernanceController? capabilityDataGovernance = null;
        CapabilityRegistry? capabilityRegistry = null;
        try
        {
            var brokerRoot = Path.Combine(settingsStore.RootDirectory, "CapabilityBroker");
            var ledger = new CapabilityBrokerLedger(brokerRoot);
            var auditLog = new CapabilityBrokerAuditLog(brokerRoot);
            capabilityDataGovernance = new CapabilityDataGovernanceController(ledger, auditLog);
            _ = capabilityDataGovernance.ApplyRetention(CurrentSettings.CapabilityDataRetentionPeriod);
            capabilityRegistry = new CapabilityRegistry(_capabilityHandlers, PocketCapabilityDescriptors.BuiltIn.Concat(VoiceLibraryCapabilities.Descriptors));
            _capabilityBroker = new CapabilityBroker(
                capabilityRegistry,
                ledger,
                auditLog,
                approvalPresentationResolver: new HostCapabilityApprovalPresentationResolver(stickyStore));
            _todayFocusTextAdapter = new TodayFocusTextAdapter(_capabilityBroker);
        }
        catch (Exception ex) when (ex is CapabilityBrokerException
            or IOException
            or UnauthorizedAccessException)
        {
            capabilityDataGovernance = null;
            _capabilityBroker = null;
            _todayFocusTextAdapter = null;
        }
        _capabilityDataGovernance = capabilityDataGovernance;
        IOpenAIRealtimeCapabilityRuntime openAIRealtimeTools = capabilityRegistry is null || _capabilityBroker is null
            ? new UnavailableOpenAIRealtimeCapabilityRuntime()
            : new OpenAIRealtimeCapabilityRuntime(
                new BrokerOpenAIRealtimeCapabilityAuthority(capabilityRegistry, _capabilityBroker),
                RequestVoiceTimerApprovalAsync,
                RequestVoiceCalendarCreateApprovalAsync,
                () => CurrentSettings.VoiceCalendarAccessGranted,
                CapabilityTimeZoneId);
        ICodexVoiceDynamicToolRuntime codexTools = new CodexRealtimeCapabilityAdapter(openAIRealtimeTools);
        if (capabilityRegistry is not null && _capabilityBroker is not null)
            codexTools = new CodexNativeCapabilityRuntime(codexTools, capabilityRegistry, _capabilityBroker, RequestVoiceNativeApprovalAsync, voiceLibrary);
        _chatTools = capabilityRegistry is null || _capabilityBroker is null ? codexTools
            : new CodexNativeCapabilityRuntime(new CodexRealtimeCapabilityAdapter(new OpenAIRealtimeCapabilityRuntime(
                new BrokerOpenAIRealtimeCapabilityAuthority(capabilityRegistry, _capabilityBroker),
                RequestVoiceTimerApprovalAsync, RequestVoiceCalendarCreateApprovalAsync,
                () => CurrentSettings.VoiceCalendarAccessGranted, CapabilityTimeZoneId, origin: CapabilityOrigin.Text)),
                capabilityRegistry, _capabilityBroker, RequestVoiceNativeApprovalAsync, voiceLibrary, CapabilityOrigin.Text);
        _voiceCoordinator = new VoiceProviderCoordinator(
            CurrentSettings.VoiceEnabled,
            CurrentSettings.VoiceProviderId,
            () => voiceCoordinator ?? CodexVoiceRuntimeComposition.Create(false, codexTools,
                Path.Combine(settingsStore.RootDirectory, "CodexVoice"), reuseExistingLogin: false, () => CurrentSettings.Language == AppLanguage.English),
            () => new OpenAIRealtimeVoiceCoordinator(
                false,
                _openAIRealtimeCredentialStore,
                new OpenAIRealtimeCallsClient(),
                openAIRealtimeTools));
        _voiceRuntimeActive = _voiceCoordinator.Snapshot.Availability != CodexVoiceAvailability.Disabled;
        _resolvedVoiceLaneMode = VoicePanelGeometry.PreferredMode(CurrentSettings);
        _voiceCoordinator.SnapshotChanged += OnVoiceSnapshotChanged;
        _voiceCoordinator.TransportSignal += OnVoiceTransportSignal;
        _voiceLogin.Changed += OnVoiceLoginChanged;
        RecordVoiceE2EReceipt(_voiceCoordinator.Snapshot);
        _aiNativeExecutionLease = CurrentSettings.AiNativeEnabled
            ? new PocketAppActivationLease()
            : null;
        if (CurrentSettings.AiNativeEnabled)
        {
            try
            {
                if (_capabilityBroker is null)
                {
                    throw new CapabilityBrokerException("CAPABILITY_UNAVAILABLE", "broker");
                }
                var packageRoot = Path.Combine(
                    AppContext.BaseDirectory,
                    "PocketApps",
                    "local.example.today-focus");
                var package = new PocketAppPackageRuntime().Load(packageRoot);
                var userStateStore = new PocketAppUserStateStore(
                    package.Manifest.Id,
                    package.StateProperties,
                    Path.Combine(settingsStore.RootDirectory, "PocketApps", "UserData"));
                _pocketAppHostController = new PocketAppHostController(
                    new PocketAppExecutionRuntime(
                        package,
                        _capabilityBroker,
                        "local-user",
                        new HashSet<string>(
                            ["calendar.events.read", "sticky.read", "sticky.write", "timer.read", "timer.write"],
                            StringComparer.Ordinal),
                        userStateStore: userStateStore,
                        activationLease: _aiNativeExecutionLease),
                    () => CurrentSettings);
            }
            catch (Exception ex) when (ex is CapabilityBrokerException
                or PocketAppPackageRuntimeException
                or PocketAppUserStateStoreException
                or IOException
                or UnauthorizedAccessException)
            {
                _pocketAppHostController = null;
            }
        }
        if (CurrentSettings.AiNativeEnabled)
        {
            PocketAppRuntimeActivationRegistry? activationRegistry = null;
            try
            {
                var pocketAppsRoot = Path.Combine(settingsStore.RootDirectory, "PocketApps");
                var generatedHostRoot = Path.Combine(pocketAppsRoot, "GeneratedHost");
                var generationRoot = Path.Combine(pocketAppsRoot, "Generation");
                if (_capabilityBroker is not null)
                {
                    activationRegistry = new PocketAppRuntimeActivationRegistry(
                        generatedHostRoot,
                        Path.Combine(pocketAppsRoot, "UserData"),
                        _capabilityBroker,
                        "local-user",
                        () => CurrentSettings);
                    _ = activationRegistry.RestoreEnabledApps();
                }
                IPocketAppGenerationAdapter? generator = null;
                if (CodexPocketAppGenerationAdapter.ResolveExecutable() is { } executable)
                {
                    generator = new CodexPocketAppGenerationAdapter(
                        executable,
                        Path.Combine(generationRoot, "CodexWorkspaces"),
                        CodexGenerationSandboxLease.DefaultHomePath(),
                        credentialProvider: () =>
                        {
                            using var apiKey = _openAIRealtimeCredentialStore.Load()
                                ?? throw new PocketAppGenerationException("GENERATOR_UNAVAILABLE");
                            return apiKey.Reveal();
                        });
                }
                try
                {
                    _pocketAppGenerationController = new PocketAppGenerationController(
                        generatedHostRoot,
                        Path.Combine(pocketAppsRoot, "UserData"),
                        Path.Combine(generationRoot, "Drafts"),
                        generator,
                        runtimeActivationReadback: receipt => activationRegistry?.Synchronize(receipt)
                            ?? throw new PocketAppRuntimeActivationException("RUNTIME_ACTIVATION_UNAVAILABLE"),
                        postRefreshHook: OnGeneratedPocketAppsRefreshed,
                        generationOptions: () => (CurrentSettings.PocketToolModel, CurrentSettings.PocketToolReasoningEffort));
                    _generatedPocketApps = activationRegistry;
                }
                catch
                {
                    if (generator is IDisposable disposable) { disposable.Dispose(); }
                    activationRegistry?.Dispose();
                    throw;
                }
            }
            catch (Exception ex) when (ex is PocketAppGenerationException
                or PocketAppLifecycleException
                or PocketAppRuntimeActivationException
                or IOException
                or UnauthorizedAccessException)
            {
                _pocketAppGenerationController = null;
                _generatedPocketApps = null;
            }
        }
        CurrentSettings = NormalizeSettings(CurrentSettings);
        _clipboardBridgeController = new ClipboardBridgeController(
            new ClipboardHistoryStore(Path.Combine(settingsStore.RootDirectory, "clipboard")),
            new ClipboardNativeListener(System.Windows.Application.Current?.Dispatcher ?? System.Windows.Threading.Dispatcher.CurrentDispatcher),
            () => CurrentSettings,
            SetClipboardPrivateModeAsync,
            () => IsVisible("clipboard"), AssetLibrary);
        _clipboardBridgeController.ExternalDragStarted += OnClipboardExternalDragStarted;
        _clipboardBridgeController.ApplySettings(CurrentSettings, IsVisible("clipboard"));
        _selectedProviderId = ResolveInitialProviderId();
        _controlsBridgeController.SnapshotChanged += OnControlsSnapshotChanged;
        _controlsBridgeController.PreviewStateChanged += OnControlsPreviewStateChanged;
        _controlsBridgeController.PreviewFrameArrived += OnControlsPreviewFrameArrived;
        _controlsBridgeController.MediaSourceOpened += OnControlsMediaSourceOpened;
        if (CurrentSettings.VoiceEnabled)
        {
            _ = _voiceCoordinator.InitializeAsync();
        }
        InitializeAiUsage(aiUsageReader);
    }

    public event EventHandler<UserSettings>? SettingsChanged;

    public event EventHandler? SettingsOpenRequested;

    public event EventHandler<TimerAlert>? TimerAlertFired;

    public event EventHandler<TimerAlert?>? TimerAlertChanged;

    public event EventHandler? ExternalDragStarted;

    public event EventHandler? PanelCloseRequested;

    public UserSettings CurrentSettings { get; private set; }

    public string SelectedProviderId => _selectedProviderId;

    public PocketCapabilityHandlerSet CapabilityHandlers => _capabilityHandlers;

    public CapabilityBroker? CapabilityBroker => _capabilityBroker;

    public TodayFocusTextAdapter? TodayFocusTextAdapter => _todayFocusTextAdapter;

    public VoiceLaneMode ResolvedVoiceLaneMode => _resolvedVoiceLaneMode;

    public VoiceLaneMode PreferredRuntimeVoiceLaneMode => !_voiceRuntimeActive
        ? VoiceLaneMode.Disabled
        : CurrentSettings.VoiceLaneLayout == VoiceLaneLayoutPreference.Expanded
            ? VoiceLaneMode.Expanded
            : VoiceLaneMode.Compact;

    public CodexVoiceSnapshot VoiceSnapshot => _voiceCoordinator.Snapshot;

    public IDisposable Attach(
        BridgeDispatcher dispatcher,
        BridgeSurface surface = BridgeSurface.Panel,
        Func<System.Windows.Window?>? approvalOwner = null,
        Func<bool>? aiNativeEnableDecision = null,
        Func<bool>? voiceCalendarAccessDecision = null,
        Func<bool>? voiceMicrophoneGesture = null,
        Func<bool>? capabilityHistoryDeleteDecision = null,
        Func<OpenAIRealtimeApiKey?>? voiceOpenAIKeyPrompt = null,
        Func<bool>? voiceOpenAIKeyDeleteDecision = null,
        Func<string?>? codexSandboxExecutablePicker = null,
        Func<bool>? codexSandboxProvisionDecision = null)
    {
        _dispatchers[dispatcher] = surface;
        if (surface == BridgeSurface.Panel && approvalOwner is not null)
        {
            _voiceApprovalOwner = approvalOwner;
        }
        void Register(
            string method,
            Func<JsonElement?, CancellationToken, Task<object?>> handler)
        {
            dispatcher.Register(method, async (parameters, cancellationToken) =>
            {
                var previous = _requestSurface.Value;
                _requestSurface.Value = surface;
                try
                {
                    return await handler(parameters, cancellationToken);
                }
                finally
                {
                    _requestSurface.Value = previous;
                }
            });
        }

        Register(
            "app.getState",
            (_, _) => Task.FromResult<object?>(BuildState(surface, includeOpenCategory: surface == BridgeSurface.Settings)));
        RegisterUx(Register, surface);
        RegisterAiUsage(Register, surface, approvalOwner);
        RegisterPcMonitor(Register, surface);
        RegisterCaptureTool(Register, surface, approvalOwner);
        Register("app.ready", (_, _) => Task.FromResult<object?>(MarkSurfaceReady(dispatcher, surface)));
        Register("diagnostics.echo", (parameters, _) => Task.FromResult<object?>(DeserializeObject(parameters)));
        Register("settings.setPanelSize", SetPanelSizeAsync);
        Register("settings.setDisplayPlacement", SetDisplayPlacementAsync);
        Register("settings.setTextSize", SetTextSizeAsync);
        Register("settings.setSwitchingMode", SetSwitchingModeAsync);
        Register("settings.setLanguage", SetLanguageAsync);
        Register("settings.setProviderVisibility", SetProviderVisibilityAsync);
        Register("settings.moveProvider", MoveProviderAsync);
        Register("settings.setProviderOrder", SetProviderOrderAsync);
        Register("settings.setProviderSelection", SetProviderSelectionAsync);
        Register("settings.setPreferredProvider", SetPreferredProviderAsync);
        Register("settings.setAutoHideTopHandle", SetAutoHideTopHandleAsync);
        Register("settings.setPanelAttachment", SetPanelAttachmentAsync);
        Register("settings.setDisableTopEdgeInFullscreen", SetDisableTopEdgeInFullscreenAsync);
        Register("settings.setStartWithWindows", SetStartWithWindowsAsync);
        Register("settings.setAutoCheckForUpdates", SetAutoCheckForUpdatesAsync);
        Register("settings.setClipboardPrivateMode", SetClipboardPrivateModeAsync);
        Register("settings.resetDefaults", ResetDefaultsAsync);
        Register("settings.resetPanelBinding", ResetPanelBindingAsync);
        Register("settings.openDataFolder", OpenDataFolderAsync);
        Register("settings.open", OpenSettingsAsync);
        Register("settings.openPlaceholder", OpenSettingsAsync);
        Register("updates.check", CheckForUpdatesAsync);
        if (surface == BridgeSurface.Panel)
        {
            RegisterChat(Register);
            Register("provider.select", SelectProviderAsync);
            Register("capture.stopRecording", StopRecordingFromPanelAsync);
            Register(
                "voice.requestMicrophone",
                (parameters, cancellationToken) => RequestVoiceMicrophoneAsync(
                    parameters,
                    voiceMicrophoneGesture,
                    cancellationToken));
            Register("voice.startRealtime", StartVoiceRealtimeAsync);
            Register("voice.confirmRealtime", ConfirmVoiceRealtimeAsync);
            Register("voice.abortRealtime", AbortVoiceRealtimeAsync);
            Register("voice.handleRealtimeEvent", HandleVoiceRealtimeEventAsync);
            if (_voiceE2EReceiptStore is not null)
            {
                Register("voice.mediaEvent", RecordVoiceMediaEventAsync);
                Register("voice.confirmPhysicalMedia", ConfirmVoicePhysicalMediaAsync);
            }
            Register("voice.setMuted", SetVoiceMutedAsync);
            Register("voice.setLayout", SetVoiceLayoutAsync);
            Register("voice.endSession", EndVoiceSessionAsync);
            Register("provider.refreshPlaceholder", RefreshPlaceholderAsync);
            Register("todayFocus.startFromCalendar", StartTodayFocusFromCalendarAsync);
            if (_pocketAppHostController is not null || _generatedPocketApps is not null)
            {
                Register("pocketApp.load", RoutePocketAppLoadAsync);
                Register("pocketApp.invokeWorkflow", RoutePocketAppInvokeWorkflowAsync);
                Register("pocketApp.updateState", RoutePocketAppUpdateStateAsync);
            }
        }
        if (surface == BridgeSurface.Settings)
        {
            Register("settings.setCodexAllowAllAppActions", async (p, token) =>
            {
                var updated = CurrentSettings.Clone(); updated.CodexAllowAllAppActions = ReadRequiredBool(p, "enabled");
                SaveSettings(updated); return await PublishStateAsync(token);
            });
            Register("settings.setLibraryAutoImportClipboardImages", async (p, token) =>
            {
                var updated = CurrentSettings.Clone();
                updated.LibraryAutoImportClipboardImages = ReadRequiredBool(p, "enabled");
                SaveSettings(updated);
                return await PublishStateAsync(token);
            });
            RegisterToolSettings(Register);
            foreach (var method in new[] { "status", "invite", "join", "approve", "cancel", "remove" })
                Register("pairing." + method, (p, token) => PairingRequest(method, p, token));
            Register("settings.openCapture", async (_, _) => { if (AssetCaptureRequested is not { } capture) throw new InvalidOperationException("撮影を利用できません。"); await capture("settings", null); return new { opened = true }; });
            Register("assetSync.status", async (_, token) => await AssetLibrary.GetSyncStatusAsync(token));
            Register("assetSync.configure", ConfigureAssetSyncAsync);
            Register("assetSync.enable", EnableAssetSyncAsync);
            Register("assetSync.resolve", ResolveAssetSyncAsync);
            Register("assetSync.disconnect", async (_, token) =>
                _pairing is not null ? await _pairing.Disconnect(token) : await AssetLibrary.DisconnectSyncAsync(token));
            Register("settings.setVoiceEnabled", SetVoiceEnabledAsync);
            Register("settings.setVoiceProvider", SetVoiceProviderAsync);
            Register(
                "settings.configureVoiceOpenAIKey",
                (parameters, cancellationToken) => ConfigureVoiceOpenAIKeyAsync(
                    parameters,
                    voiceOpenAIKeyPrompt,
                    cancellationToken));
            Register(
                "settings.deleteVoiceOpenAIKey",
                (parameters, cancellationToken) => DeleteVoiceOpenAIKeyAsync(
                    parameters,
                    approvalOwner,
                    voiceOpenAIKeyDeleteDecision,
                    cancellationToken));
            Register("settings.setVoiceLayout", SetVoiceLayoutAsync);
            Register("settings.retryVoice", RetryVoiceAsync);
            Register("settings.loginVoice", LoginVoiceAsync);
            Register("settings.cancelVoiceLogin", (_, _) => { _voiceLogin.Cancel(); return Task.FromResult<object?>(BuildState(BridgeSurface.Settings)); });
            Register(
                "settings.setVoiceCalendarAccess",
                (parameters, cancellationToken) => SetVoiceCalendarAccessAsync(
                    parameters,
                    approvalOwner,
                    voiceCalendarAccessDecision,
                    cancellationToken));
            Register(
                "settings.setAiNativeEnabled",
                (parameters, cancellationToken) => SetAiNativeEnabledAsync(
                    parameters,
                    approvalOwner,
                    aiNativeEnableDecision,
                    cancellationToken));
            Register("settings.setCapabilityRetention", SetCapabilityRetentionAsync);
            Register(
                "settings.checkCodexGenerationSandbox",
                CheckCodexGenerationSandboxAsync);
            Register(
                "settings.setupCodexGenerationSandbox",
                (parameters, cancellationToken) => SetupCodexGenerationSandboxAsync(
                    parameters,
                    codexSandboxExecutablePicker,
                    codexSandboxProvisionDecision,
                    cancellationToken));
            Register(
                "settings.clearCapabilityHistory",
                (parameters, cancellationToken) => ClearCapabilityHistoryAsync(
                    parameters,
                    approvalOwner,
                    capabilityHistoryDeleteDecision,
                    cancellationToken));
            _pocketAppGenerationController?.AttachSettings(dispatcher, approvalOwner);
        }
        dispatcher.Register("weather.getForecast", async (parameters, token) =>
        {
            var state = await _weatherStore.LoadAsync(CurrentSettings.WeatherLocation, CurrentSettings.WeatherTemperatureUnit,
                parameters is { } value && value.TryGetProperty("force", out var force) && force.ValueKind == JsonValueKind.True, token);
            _lastWeatherForecast = state.Forecast;
            return state;
        });
        dispatcher.Register("weather.openAttribution", (parameters, token) =>
        {
            token.ThrowIfCancellationRequested();
            var target = parameters is { } value && value.TryGetProperty("target", out var item) && item.ValueKind == JsonValueKind.String
                ? item.GetString()
                : "forecast";
            var url = WeatherService.ResolveAttributionUrl(_lastWeatherForecast, target);
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return Task.FromResult<object?>(new { opened = true });
        });
        if (surface == BridgeSurface.Settings)
        {
            dispatcher.Register("weather.search", async (parameters, token) =>
                await _weatherService.SearchAsync(ReadRequiredString(parameters, "query"), ToWireValue(CurrentSettings.Language), token));
            dispatcher.Register("weather.setLocation", SetWeatherLocationAsync);
            dispatcher.Register("weather.setUnit", SetWeatherUnitAsync);
            dispatcher.Register("weather.useCurrentLocation", UseCurrentWeatherLocationAsync);
        }
        _calculatorBridgeHandlers.Register(dispatcher);
        if (_externalIntegrationsEnabled)
        {
            _controlsBridgeController.Attach(dispatcher);
            _calendarBridgeController.Attach(dispatcher);
            _clipboardBridgeController.Attach(dispatcher);
            if (surface == BridgeSurface.Panel) Register("assets.importClipboardHistory", (p, token) => _clipboardBridgeController.SaveImageToLibraryAsync(AssetLibrary, ReadRequiredString(p, "id"), token));
        }
        _stickyBridgeController.Attach(dispatcher);
        _timerBridgeHandlers.Register(dispatcher);
        return new BridgeAttachment(() =>
        {
            _dispatchers.Remove(dispatcher);
            _readySettingsDispatchers.Remove(dispatcher);
            if (surface == BridgeSurface.Panel
                && approvalOwner is not null
                && ReferenceEquals(_voiceApprovalOwner, approvalOwner))
            {
                _voiceApprovalOwner = null;
            }
        });
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        VoiceCapture = null;
        if (_assetSync is not null) _ = _assetSync.DisposeAsync();
        _pairing?.Dispose();
        if (_inlineChat is not null) _ = _inlineChat.DisposeAsync();
        _timerBridgeHandlers.AlertFired -= OnTimerAlertFired;
        _timerBridgeHandlers.AlertChanged -= OnTimerAlertChanged;
        _timerBridgeHandlers.Dispose();
        _clipboardBridgeController.ExternalDragStarted -= OnClipboardExternalDragStarted;
        _clipboardBridgeController.Dispose();
        _controlsBridgeController.SnapshotChanged -= OnControlsSnapshotChanged;
        _controlsBridgeController.PreviewStateChanged -= OnControlsPreviewStateChanged;
        _controlsBridgeController.PreviewFrameArrived -= OnControlsPreviewFrameArrived;
        _controlsBridgeController.MediaSourceOpened -= OnControlsMediaSourceOpened;
        _controlsBridgeController.Dispose();
        _voiceCoordinator.SnapshotChanged -= OnVoiceSnapshotChanged;
        _voiceCoordinator.TransportSignal -= OnVoiceTransportSignal;
        _voiceE2EReceiptStore?.RecordMediaEvent(VoiceE2EMediaEventKind.SafeClose);
        _voiceCoordinator.Dispose();
        _voiceLogin.Dispose();
        _aiUsage?.Dispose();
        _pcMonitorSampler.Dispose();
        _aiNativeExecutionLease?.Invalidate();
        _pocketAppHostController?.Dispose();
        _pocketAppGenerationController?.Dispose();
        _generatedPocketApps?.Dispose();
    }

    public object BuildState(BridgeSurface surface = BridgeSurface.Panel, bool includeOpenCategory = false)
    {
        var includeGeneration = surface == BridgeSurface.Settings;
        var includePocketSurface = surface == BridgeSurface.Panel;
        var orderedProviders = OrderedProviders().ToArray();
        var selected = orderedProviders.FirstOrDefault(provider => string.Equals(provider.Id, _selectedProviderId, StringComparison.OrdinalIgnoreCase))
            ?? orderedProviders.FirstOrDefault();

        if (selected is not null)
        {
            _selectedProviderId = selected.Id;
        }

        var metrics = PanelSizeCatalog.Get(CurrentSettings.PanelSize);
        var voiceSnapshot = _voiceCoordinator.Snapshot;
        var voiceLaneHeight = VoicePanelGeometry.Height(CurrentSettings.PanelSize, _resolvedVoiceLaneMode);
        var builtInPocketAppAvailable = CurrentSettings.AiNativeEnabled && !CurrentSettings.TodayFocusRemoved
            && _pocketAppHostController?.IsActivationActive == true;
        var generatedRoute = SelectedGeneratedRoute();
        if (includePocketSurface && generatedRoute is not null)
        {
            _generatedPocketApps?.RecordUse(generatedRoute.AppId);
            _pocketAppGenerationController?.RefreshHealth();
        }
        var selectedPocketSurface = includePocketSurface
            ? selected?.Id == "today-focus" && builtInPocketAppAvailable
                ? _pocketAppHostController?.BuildSurfaceState()
                : generatedRoute is null
                    ? null
                    : _generatedPocketApps?.SurfaceRegistry
                        .HostController(generatedRoute.AppId, generatedRoute.SurfaceId)?
                        .BuildSurfaceState(generatedRoute.SurfaceId)
            : null;
        var allProviders = AvailableProviders().ToArray();
        return new
        {
            settings = new
            {
                displayPlacement = ToWireValue(CurrentSettings.DisplayPlacement),
                panelSize = ToWireValue(CurrentSettings.PanelSize),
                textSize = ToWireValue(CurrentSettings.TextSize),
                weatherLocation = CurrentSettings.WeatherLocation,
                weatherTemperatureUnit = CurrentSettings.WeatherTemperatureUnit,
                switchingMode = ToWireValue(CurrentSettings.SwitchingMode),
                language = ToWireValue(CurrentSettings.Language),
                startWithWindows = CurrentSettings.StartWithWindows,
                startWithWindowsRegistered = IsStartupRegistered(),
                autoCheckForUpdates = CurrentSettings.AutoCheckForUpdates,
                aiNativeEnabled = CurrentSettings.AiNativeEnabled,
                todayFocusRemoved = CurrentSettings.TodayFocusRemoved,
                pocketToolModel = CurrentSettings.PocketToolModel, pocketToolReasoningEffort = CurrentSettings.PocketToolReasoningEffort,
                pocketToolModels = _inlineChat?.Models ?? [],
                capabilityDataRetentionPeriod = ToWireValue(CurrentSettings.CapabilityDataRetentionPeriod),
                voiceEnabled = CurrentSettings.VoiceEnabled,
                voiceProviderId = CurrentSettings.VoiceProviderId,
                voiceOpenAIKeyConfigured = VoiceOpenAIKeyConfiguredForPublicState(),
                voiceAvailability = ToVoiceAvailabilityWireValue(_voiceCoordinator.Snapshot.Availability),
                voiceErrorCode = _voiceCoordinator.Snapshot.LastErrorCode,
                voiceLoginStatus = _voiceLogin.Status,
                voiceCalendarAccessGranted = CurrentSettings.VoiceCalendarAccessGranted,
                voiceLaneLayout = ToWireValue(CurrentSettings.VoiceLaneLayout),
                clipboardPrivateMode = CurrentSettings.ClipboardPrivateMode,
                codexAllowAllAppActions = CurrentSettings.CodexAllowAllAppActions,
                chatSplitRatio = CurrentSettings.ChatSplitRatio,
                libraryAutoImportClipboardImages = CurrentSettings.LibraryAutoImportClipboardImages,
                rememberLastSelectedProvider = CurrentSettings.RememberLastSelectedProvider,
                preferredProviderId = CurrentSettings.PreferredProviderId,
                lastSelectedProviderId = CurrentSettings.LastSelectedProviderId,
                autoHideTopHandle = CurrentSettings.AutoHideTopHandle,
                panelAttachmentStyle = PanelAttachment.WireValue(CurrentSettings.PanelAttachmentStyle),
                effectivePanelAttachmentStyle = PanelAttachment.WireValue(PanelAttachment.Resolve(CurrentSettings)),
                automaticScreenEdgeAttachment = CurrentSettings.AutomaticScreenEdgeAttachment,
                reduceMotion = CurrentSettings.ReduceMotion,
                disableTopEdgeInFullscreen = CurrentSettings.DisableTopEdgeInFullscreen,
                providerOrder = EffectiveProviderOrder(),
                providerVisibility = CurrentSettings.ProviderVisibility
            },
            openSettingsCategory = includeOpenCategory ? TakePendingSettingsCategory() : null,
            weatherRegions = WeatherRegions.All,
            updater = _updaterService.Snapshot,
            // The last published capture state and its revision: the page ignores an older one from a late reply.
            capture = new { recording = _publishedCapture.Recording, stopping = _publishedCapture.Stopping, revision = _captureRevision },
            panel = new
            {
                headerHeight = PanelSizeCatalog.HeaderHeight,
                aiLaneHeight = PanelSizeCatalog.AiLaneHeight,
                voiceLaneHeight,
                chatHeight = ChatHeight,
                voiceLaneMode = ToWireValue(_resolvedVoiceLaneMode),
                width = metrics.Width,
                providerHeight = metrics.ProviderHeight,
                baselineHeight = metrics.TotalHeight,
                totalHeight = metrics.TotalHeight + voiceLaneHeight + ChatHeight,
                sizes = PanelSizeCatalog.All.Select(size => new
                {
                    id = size.Id,
                    label = size.Label,
                    width = size.Width,
                    providerHeight = size.ProviderHeight,
                    totalHeight = size.TotalHeight
                })
            },
            providers = orderedProviders.Select(provider => new
            {
                id = provider.Id,
                title = ProviderText(provider, ProviderTextKind.Title),
                icon = provider.Icon,
                summary = ProviderText(provider, ProviderTextKind.Summary),
                body = ProviderText(provider, ProviderTextKind.Body),
                selected = selected is not null && string.Equals(provider.Id, selected.Id, StringComparison.OrdinalIgnoreCase)
            }),
            allProviders = allProviders.Select(provider => new
            {
                id = provider.Id,
                title = ProviderText(provider, ProviderTextKind.Title),
                icon = provider.Icon,
                summary = ProviderText(provider, ProviderTextKind.Summary),
                body = ProviderText(provider, ProviderTextKind.Body)
            }),
            selectedProvider = selected is null
                ? null
                : new
                {
                    id = selected.Id,
                    title = ProviderText(selected, ProviderTextKind.Title),
                    icon = selected.Icon,
                    summary = ProviderText(selected, ProviderTextKind.Summary),
                    body = ProviderText(selected, ProviderTextKind.Body)
                }
            ,
            voiceLane = surface == BridgeSurface.Panel
                ? (object)new
                {
                    mode = ToWireValue(_resolvedVoiceLaneMode),
                    preferredLayout = ToWireValue(CurrentSettings.VoiceLaneLayout),
                    expansionBlocked = CurrentSettings.VoiceEnabled
                        && CurrentSettings.VoiceLaneLayout == VoiceLaneLayoutPreference.Expanded
                        && _resolvedVoiceLaneMode != VoiceLaneMode.Expanded,
                    availability = ToVoiceAvailabilityWireValue(voiceSnapshot.Availability),
                    sessionStatus = ToWireValue(voiceSnapshot.SessionStatus),
                    activity = ToWireValue(voiceSnapshot.Activity),
                    muted = voiceSnapshot.Muted,
                    uiAttached = voiceSnapshot.UiAttached,
                    transportAttached = voiceSnapshot.TransportAttached,
                    realtimeAttached = voiceSnapshot.RealtimeAttached,
                    rootSessionId = voiceSnapshot.RootSessionId,
                    visibleSessionCount = voiceSnapshot.VisibleSessionCount,
                    transcriptPreview = voiceSnapshot.TranscriptPreview,
                    transcript = voiceSnapshot.Transcript.Select(item => new
                    {
                        id = item.Id,
                        role = item.Role,
                        text = item.Text,
                        isFinal = item.IsFinal,
                        timestamp = item.Timestamp
                    }),
                    sessions = voiceSnapshot.Sessions.Select(item => new
                    {
                        sessionId = item.SessionId,
                        rootSessionId = item.RootSessionId,
                        parentSessionId = item.ParentSessionId,
                        title = item.Title,
                        status = ToWireValue(item.Status),
                        safeSummary = item.SafeSummary,
                        progress = item.Progress,
                        updatedAt = item.UpdatedAt,
                        navigation = "lane_detail"
                    }),
                    safeErrorCode = voiceSnapshot.LastErrorCode,
                    providerId = _voiceCoordinator.ProviderId,
                    e2ePhysicalConfirmationEnabled = _voiceE2EReceiptStore is not null,
                    physicalMediaConfirmationAvailable =
                        _voiceE2EReceiptStore?.CanRequestPhysicalMediaConfirmation == true,
                    physicalMediaUserConfirmed =
                        _voiceE2EReceiptStore?.PhysicalMediaUserConfirmed == true
                }
                : null,
            pocketSurface = selectedPocketSurface,
            pocketApps = !builtInPocketAppAvailable || _pocketAppHostController is null
                ? Array.Empty<object>()
                : new[] { _pocketAppHostController.BuildManagerState() },
            pocketAppGeneration = includeGeneration && CurrentSettings.AiNativeEnabled
                ? _pocketAppGenerationController?.BuildState()
                : null,
            codexGenerationSandbox = includeGeneration
                ? _codexGenerationSandboxProvisioner.Check()
                : null,
            capabilityDataGovernance = includeGeneration
                ? BuildCapabilityDataGovernanceState()
                : null
        };
    }

    private async Task<object?> CheckCodexGenerationSandboxAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        _ = _codexGenerationSandboxProvisioner.Refresh();
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetupCodexGenerationSandboxAsync(
        JsonElement? parameters,
        Func<string?>? executablePicker,
        Func<bool>? provisionDecision,
        CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        if (!_externalIntegrationsEnabled || executablePicker is null || provisionDecision is null)
        {
            return await PublishStateAsync(cancellationToken);
        }
        if (!_codexGenerationSandboxProvisioner.Check().SetupAvailable)
        {
            return await PublishStateAsync(cancellationToken);
        }
        var sourceExecutable = executablePicker();
        if (string.IsNullOrWhiteSpace(sourceExecutable) || !provisionDecision())
        {
            return await PublishStateAsync(cancellationToken);
        }
        _ = await _codexGenerationSandboxProvisioner.ProvisionAsync(
            sourceExecutable,
            cancellationToken);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetCapabilityRetentionAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var period = ParseCapabilityDataRetentionPeriod(ReadRequiredString(parameters, "period"));
        var governance = _capabilityDataGovernance
            ?? throw new CapabilityBrokerException("CAPABILITY_AUDIT_UNAVAILABLE", "audit");
        _ = governance.ApplyRetention(period);
        if (CurrentSettings.CapabilityDataRetentionPeriod != period)
        {
            var updated = CurrentSettings.Clone();
            updated.CapabilityDataRetentionPeriod = period;
            SaveSettings(updated);
        }
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> ClearCapabilityHistoryAsync(
        JsonElement? parameters,
        Func<System.Windows.Window?>? approvalOwner,
        Func<bool>? deleteDecision,
        CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        var approved = deleteDecision is not null
            ? deleteDecision()
            : ShowCapabilityHistoryDeleteApproval(approvalOwner?.Invoke());
        cancellationToken.ThrowIfCancellationRequested();
        if (!approved)
        {
            return await PublishStateAsync(cancellationToken);
        }
        var governance = _capabilityDataGovernance
            ?? throw new CapabilityBrokerException("CAPABILITY_AUDIT_UNAVAILABLE", "audit");
        _ = governance.ClearHistory();
        return await PublishStateAsync(cancellationToken);
    }

    private bool ShowCapabilityHistoryDeleteApproval(System.Windows.Window? owner)
    {
        var english = CurrentSettings.Language == AppLanguage.English;
        var message = english
            ? "Delete audit logs and receipt content? Minimal completion tombstones remain to prevent duplicate execution."
            : "監査ログと実行履歴の内容を削除しますか？ 重複実行を防ぐ最小限の実行済み情報は残ります。";
        var title = english ? "Delete capability history" : "Capability履歴を削除";
        var result = owner is null
            ? System.Windows.MessageBox.Show(
                message,
                title,
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning,
                System.Windows.MessageBoxResult.No)
            : System.Windows.MessageBox.Show(
                owner,
                message,
                title,
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning,
                System.Windows.MessageBoxResult.No);
        return result == System.Windows.MessageBoxResult.Yes;
    }

    private bool VoiceOpenAIKeyConfiguredForPublicState()
    {
        if (CurrentSettings.VoiceProviderId != VoiceProviderIds.OpenAIRealtimeByok)
        {
            return false;
        }
        try
        {
            return _openAIRealtimeCredentialStore.HasCredential();
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private object BuildCapabilityDataGovernanceState()
    {
        try
        {
            var snapshot = _capabilityDataGovernance?.Snapshot();
            return snapshot is null
                ? (object)new { available = false }
                : new
                {
                    available = true,
                    snapshot.AuditFileCount,
                    snapshot.AuditByteCount,
                    snapshot.StoredReceiptCount,
                    snapshot.RedactedTombstoneCount,
                    snapshot.PendingCount,
                    snapshot.LastAppliedAt
                };
        }
        catch
        {
            return new { available = false };
        }
    }

    public void SetPocketAppStateFlush(
        Func<string, CancellationToken, Task<PocketAppStateTransitionLease>>? begin,
        Func<PocketAppStateTransitionLease, Task>? complete = null)
    {
        _pocketAppStateTransitionBegin = begin;
        _pocketAppStateTransitionComplete = complete;
        _pocketAppGenerationController?.SetBeforeDeactivate(begin, complete);
    }

    private Task<object?> RoutePocketAppLoadAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken) =>
        ResolveSelectedPocketAppHost(parameters).LoadAsync(parameters, cancellationToken);

    private Task<object?> RoutePocketAppInvokeWorkflowAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken) =>
        ResolveSelectedPocketAppHost(parameters).InvokeWorkflowAsync(parameters, cancellationToken);

    private Task<object?> RoutePocketAppUpdateStateAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken) =>
        ResolveSelectedPocketAppHost(parameters).UpdateStateAsync(parameters, cancellationToken);

    private PocketAppHostController ResolveSelectedPocketAppHost(JsonElement? parameters)
    {
        var appId = ReadRequiredString(parameters, "appId");
        if (_pocketAppHostController is not null && !CurrentSettings.TodayFocusRemoved
            && string.Equals(_selectedProviderId, "today-focus", StringComparison.OrdinalIgnoreCase)
            && string.Equals(_pocketAppHostController.AppId, appId, StringComparison.Ordinal))
        {
            return _pocketAppHostController;
        }

        var route = SelectedGeneratedRoute();
        if (route is not null
            && string.Equals(route.AppId, appId, StringComparison.Ordinal)
            && _generatedPocketApps?.SurfaceRegistry.HostController(appId, route.SurfaceId) is { } generatedHost)
        {
            _generatedPocketApps?.RecordUse(appId);
            _pocketAppGenerationController?.RefreshHealth();
            return generatedHost;
        }

        throw new CapabilityBrokerException("CAPABILITY_UNAVAILABLE", "pocket_app_route");
    }

    private async Task<object?> SelectProviderAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var providerId = ReadRequiredString(parameters, "id");
        var provider = FindProvider(providerId);
        if (provider is null || !IsVisible(provider.Id))
        {
            throw new InvalidOperationException($"Provider is not visible: {providerId}");
        }

        _selectedProviderId = provider.Id;
        if (SelectedGeneratedRoute() is { } generatedRoute)
        {
            _generatedPocketApps?.RecordUse(generatedRoute.AppId);
            _pocketAppGenerationController?.RefreshHealth();
        }
        PersistLastSelectedProvider(provider.Id);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> RefreshPlaceholderAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetPanelSizeAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var panelSize = ParsePanelSize(ReadRequiredString(parameters, "panelSize"));
        if (CurrentSettings.PanelSize != panelSize || CurrentSettings.PanelWidthDips is not null || CurrentSettings.PanelHeightDips is not null)
        {
            var updated = CurrentSettings.Clone();
            updated.PanelSize = panelSize; updated.PanelWidthDips = null; updated.PanelHeightDips = null;
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetWeatherLocationAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (parameters is not { } value || !value.TryGetProperty("location", out var item))
            throw new InvalidOperationException("Choose a weather location.");
        var location = item.Deserialize<WeatherLocation>(BridgeJson.Options);
        if (location is not { IsValid: true }) throw new InvalidOperationException("Invalid weather location.");
        var updated = CurrentSettings.Clone();
        updated.WeatherLocation = location;
        _lastWeatherForecast = null;
        SaveSettings(updated);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetWeatherUnitAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var unit = ReadRequiredString(parameters, "unit");
        if (unit is not ("automatic" or "celsius" or "fahrenheit"))
            throw new InvalidOperationException("Invalid temperature unit.");
        var updated = CurrentSettings.Clone();
        updated.WeatherTemperatureUnit = unit;
        SaveSettings(updated);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> UseCurrentWeatherLocationAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        var location = await WindowsWeatherLocation.GetAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var updated = CurrentSettings.Clone();
        updated.WeatherLocation = location;
        _lastWeatherForecast = null;
        SaveSettings(updated);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetDisplayPlacementAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var placement = ParseDisplayPlacement(ReadRequiredString(parameters, "displayPlacement"));
        if (CurrentSettings.DisplayPlacement != placement)
        {
            var updated = CurrentSettings.Clone();
            updated.DisplayPlacement = placement;
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetTextSizeAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var textSize = ParseTextSize(ReadRequiredString(parameters, "textSize"));
        if (CurrentSettings.TextSize != textSize)
        {
            var updated = CurrentSettings.Clone();
            updated.TextSize = textSize;
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetSwitchingModeAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var switchingMode = ParseSwitchingMode(ReadRequiredString(parameters, "switchingMode"));
        if (CurrentSettings.SwitchingMode != switchingMode)
        {
            var updated = CurrentSettings.Clone();
            updated.SwitchingMode = switchingMode;
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetLanguageAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var language = ParseLanguage(ReadRequiredString(parameters, "language"));
        if (CurrentSettings.Language != language)
        {
            var updated = CurrentSettings.Clone();
            updated.Language = language;
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetProviderVisibilityAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var providerId = ReadRequiredString(parameters, "id");
        var visible = ReadRequiredBool(parameters, "visible");
        if (_isolatedVoiceE2EDefaults is not null
            && (!string.Equals(providerId, "timer", StringComparison.OrdinalIgnoreCase) || !visible))
        {
            return await PublishStateAsync(cancellationToken);
        }
        if (FindProvider(providerId) is null)
        {
            throw new InvalidOperationException($"Unknown provider: {providerId}");
        }

        var updated = CurrentSettings.Clone();
        updated.ProviderVisibility[providerId] = visible;
        if (updated.ProviderVisibility.Count > 0 && updated.ProviderVisibility.Values.All(value => !value))
        {
            updated.ProviderVisibility[providerId] = true;
        }

        SaveSettings(updated);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> MoveProviderAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var providerId = ReadRequiredString(parameters, "id");
        var direction = ReadRequiredString(parameters, "direction");
        var updated = CurrentSettings.Clone();
        var index = updated.ProviderOrder.FindIndex(id => string.Equals(id, providerId, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new InvalidOperationException($"Unknown provider: {providerId}");
        }

        var nextIndex = direction.Equals("up", StringComparison.OrdinalIgnoreCase)
            ? Math.Max(0, index - 1)
            : Math.Min(updated.ProviderOrder.Count - 1, index + 1);
        if (nextIndex != index)
        {
            (updated.ProviderOrder[index], updated.ProviderOrder[nextIndex]) =
                (updated.ProviderOrder[nextIndex], updated.ProviderOrder[index]);
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetProviderOrderAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var order = ReadRequiredStringArray(parameters, "providerOrder");
        var updated = CurrentSettings.Clone();
        updated.ProviderOrder = order;
        SaveSettings(updated);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetProviderSelectionAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var rememberLast = ReadRequiredBool(parameters, "rememberLast");
        if (CurrentSettings.RememberLastSelectedProvider != rememberLast)
        {
            var updated = CurrentSettings.Clone();
            updated.RememberLastSelectedProvider = rememberLast;
            SaveSettings(updated);
        }

        if (!rememberLast)
        {
            _selectedProviderId = ResolvePreferredProviderId();
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetPreferredProviderAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var providerId = ReadRequiredString(parameters, "id");
        var provider = FindProvider(providerId);
        if (provider is null || !IsVisible(provider.Id))
        {
            throw new InvalidOperationException($"Provider is not visible: {providerId}");
        }

        var updated = CurrentSettings.Clone();
        updated.PreferredProviderId = provider.Id;
        SaveSettings(updated);
        if (!updated.RememberLastSelectedProvider)
        {
            _selectedProviderId = provider.Id;
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetPanelAttachmentAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var updated = CurrentSettings.Clone();
        if (parameters is { } p)
        {
            if (p.TryGetProperty("style", out var style))
            {
                updated.PanelAttachmentStyle = style.GetString() switch
                {
                    "preserveMenu" => PanelAttachmentStyle.PreserveMenu,
                    "coverMenu" => PanelAttachmentStyle.CoverMenu,
                    _ => throw new ArgumentException("Unknown panel attachment style.")
                };
            }
            if (p.TryGetProperty("automatic", out var automatic)) updated.AutomaticScreenEdgeAttachment = automatic.GetBoolean();
            if (p.TryGetProperty("reduceMotion", out var reduce)) updated.ReduceMotion = reduce.GetBoolean();
        }
        SaveSettings(updated);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetAutoHideTopHandleAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var updated = CurrentSettings.Clone();
        updated.AutoHideTopHandle = ReadRequiredBool(parameters, "enabled");
        SaveSettings(updated);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetDisableTopEdgeInFullscreenAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var disabled = ReadRequiredBool(parameters, "disabled");
        if (CurrentSettings.DisableTopEdgeInFullscreen != disabled)
        {
            var updated = CurrentSettings.Clone();
            updated.DisableTopEdgeInFullscreen = disabled;
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetStartWithWindowsAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var enabled = ReadRequiredBool(parameters, "enabled");
        if (enabled && !_externalIntegrationsEnabled)
        {
            return await PublishStateAsync(cancellationToken);
        }
        if (CurrentSettings.StartWithWindows != enabled || IsStartupRegistered() != enabled)
        {
            _startupRegistration.SetRegistered(enabled);
            var updated = CurrentSettings.Clone();
            updated.StartWithWindows = enabled;
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetAutoCheckForUpdatesAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var enabled = ReadRequiredBool(parameters, "enabled");
        if (enabled && !_externalIntegrationsEnabled)
        {
            return await PublishStateAsync(cancellationToken);
        }
        if (CurrentSettings.AutoCheckForUpdates != enabled)
        {
            var updated = CurrentSettings.Clone();
            updated.AutoCheckForUpdates = enabled;
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetAiNativeEnabledAsync(
        JsonElement? parameters,
        Func<System.Windows.Window?>? approvalOwner,
        Func<bool>? enableDecision,
        CancellationToken cancellationToken)
    {
        var enabled = ReadRequiredBool(parameters, "enabled");
        if (enabled && _isolatedVoiceE2EDefaults is not null)
        {
            return await PublishStateAsync(cancellationToken);
        }
        PocketAppStateTransitionLease? stateTransition = null;
        if (enabled && !CurrentSettings.AiNativeEnabled)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var approved = enableDecision is not null
                ? enableDecision()
                : ShowAiNativeEnableApproval(approvalOwner?.Invoke());
            cancellationToken.ThrowIfCancellationRequested();
            if (!approved)
            {
                return await PublishStateAsync(cancellationToken);
            }
        }
        if (!enabled)
        {
            stateTransition = await BeginSelectedPocketAppStateTransitionAsync(cancellationToken);
            if (!stateTransition.Saved)
            {
                await CompletePocketAppStateTransitionAsync(stateTransition);
                stateTransition = null;
                return await PublishStateAsync(cancellationToken);
            }
        }
        try
        {
            if (!enabled)
            {
                _aiNativeExecutionLease?.Invalidate();
                _pocketAppGenerationController?.SetEnabled(false);
                _generatedPocketApps?.SetEnabled(false);
            }
            if (CurrentSettings.AiNativeEnabled != enabled)
            {
                var updated = CurrentSettings.Clone();
                updated.AiNativeEnabled = enabled;
                SaveSettings(updated);
            }

            // Never hot-create a generation composition root. If one exists from startup, disabling
            // cancels an in-flight Codex process immediately and gates every generation bridge route.
            if (enabled && _aiNativeExecutionLease?.IsActive == true)
            {
                _generatedPocketApps?.SetEnabled(true);
                _pocketAppGenerationController?.SetEnabled(true);
            }
            var published = await PublishStateAsync(cancellationToken);
            await CompletePocketAppStateTransitionAsync(stateTransition);
            stateTransition = null;
            return published;
        }
        catch
        {
            await CompletePocketAppStateTransitionAsync(stateTransition);
            throw;
        }
    }

    private bool ShowAiNativeEnableApproval(System.Windows.Window? owner)
    {
        var english = CurrentSettings.Language == AppLanguage.English;
        var message = english
            ? "Enable AI-native features? HoverPocket will make the Capability Broker and Pocket App management available after restart. Real Codex generation remains unavailable until the local-file confinement gate passes."
            : "AIネイティブ機能を有効にしますか？ 再起動後にCapability BrokerとPocket App管理が利用可能になります。ローカルファイルの隔離検証が完了するまで、実Codex生成は利用できません。";
        var title = english ? "Enable AI-native features" : "AIネイティブ機能を有効化";
        var result = owner is null
            ? System.Windows.MessageBox.Show(
                message,
                title,
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning,
                System.Windows.MessageBoxResult.No)
            : System.Windows.MessageBox.Show(
                owner,
                message,
                title,
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Warning,
                System.Windows.MessageBoxResult.No);
        return result == System.Windows.MessageBoxResult.Yes;
    }

    private async Task<object?> SetClipboardPrivateModeAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        return await SetClipboardPrivateModeAsync(ReadRequiredBool(parameters, "enabled"), cancellationToken);
    }

    private async Task<object?> SetClipboardPrivateModeAsync(bool enabled, CancellationToken cancellationToken)
    {
        if (!enabled && !_externalIntegrationsEnabled)
        {
            return await PublishStateAsync(cancellationToken);
        }
        if (CurrentSettings.ClipboardPrivateMode != enabled)
        {
            var updated = CurrentSettings.Clone();
            updated.ClipboardPrivateMode = enabled;
            SaveSettings(updated);
        }

        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> ResetDefaultsAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        var stateTransition = await BeginSelectedPocketAppStateTransitionAsync(cancellationToken);
        if (!stateTransition.Saved)
        {
            await CompletePocketAppStateTransitionAsync(stateTransition);
            return await PublishStateAsync(cancellationToken);
        }
        try
        {
            _startupRegistration.SetRegistered(false);
            _aiNativeExecutionLease?.Invalidate();
            _pocketAppGenerationController?.SetEnabled(false);
            _generatedPocketApps?.SetEnabled(false);
            SaveSettings(
                _isolatedVoiceE2EDefaults?.Clone()
                ?? UserSettingsStore.CreateDefault(_providerRegistry.ProviderIds));
            await _voiceCoordinator.SetFeatureEnabledAsync(false, CancellationToken.None);
            await _voiceCoordinator.SetProviderAsync(VoiceProviderIds.Off, CancellationToken.None);
            _resolvedVoiceLaneMode = VoiceLaneMode.Disabled;
            var published = await PublishStateAsync(cancellationToken);
            await CompletePocketAppStateTransitionAsync(stateTransition);
            stateTransition = null;
            return published;
        }
        catch
        {
            await CompletePocketAppStateTransitionAsync(stateTransition);
            throw;
        }
    }

    private async Task<object?> ResetPanelBindingAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        var updated = CurrentSettings.Clone();
        updated.DisplayPlacement = DisplayPlacement.Main;
        SaveSettings(updated);
        return await PublishStateAsync(cancellationToken);
    }

    private Task<object?> OpenDataFolderAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(_settingsStore.RootDirectory);
        using var process = Process.Start(new ProcessStartInfo(_settingsStore.RootDirectory)
        {
            UseShellExecute = true
        });
        return Task.FromResult<object?>(new { opened = true });
    }

    private async Task<object?> OpenSettingsAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        SettingsOpenRequested?.Invoke(this, EventArgs.Empty);
        return await Task.FromResult<object?>(new { opened = true });
    }

    private async Task<object?> CheckForUpdatesAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        if (!_externalIntegrationsEnabled)
        {
            return new
            {
                status = "disabled",
                updateAvailable = false,
                message = "Update checks are disabled in isolated Voice E2E mode."
            };
        }
        return await _updaterService.CheckWithPromptsAsync(cancellationToken: cancellationToken);
    }

    private async Task<object?> SetVoiceEnabledAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        await _voiceSettingsTransitionGate.WaitAsync(cancellationToken);
        try
        {
            var enabled = ReadRequiredBool(parameters, "enabled");
            if (enabled && CurrentSettings.VoiceProviderId == VoiceProviderIds.Off)
            {
                return await PublishStateAsync(cancellationToken);
            }
            var previousSettings = CurrentSettings.Clone();
            var previousResolvedMode = _resolvedVoiceLaneMode;
            var updated = CurrentSettings.Clone();
            updated.VoiceEnabled = enabled;
            if (!enabled) _voiceLogin.Cancel();
            if (enabled)
            {
                _resolvedVoiceLaneMode = VoicePanelGeometry.PreferredMode(updated);
            }
            else
            {
                _resolvedVoiceLaneMode = VoiceLaneMode.Disabled;
            }
            try
            {
                await _voiceCoordinator.SetFeatureEnabledAsync(
                    enabled,
                    enabled ? cancellationToken : CancellationToken.None);
                if (enabled && CurrentSettings.VoiceProviderId != VoiceProviderIds.CodexAppServer
                    && _voiceCoordinator.Snapshot.Availability != CodexVoiceAvailability.Ready)
                {
                    throw new CodexAppServerProtocolException("voice_provider_unavailable");
                }
                SaveSettings(updated);
            }
            catch
            {
                if (!await RollbackVoiceProviderTransitionAsync(previousSettings, previousResolvedMode))
                {
                    throw new CodexAppServerProtocolException("voice_enabled_transition_failed_closed");
                }
                throw;
            }
            return await PublishStateAsync(cancellationToken);
        }
        finally
        {
            _voiceSettingsTransitionGate.Release();
        }
    }

    private async Task<object?> SetVoiceProviderAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var rawProvider = ReadRequiredString(parameters, "providerId");
        var providerId = VoiceProviderIds.Normalize(rawProvider);
        if (!string.Equals(rawProvider, providerId, StringComparison.Ordinal))
        {
            throw new CodexAppServerProtocolException("voice_provider_invalid");
        }
        if (_isolatedVoiceE2EDefaults is not null
            && providerId != VoiceProviderIds.CodexAppServer
            && providerId != VoiceProviderIds.Off)
        {
            return await PublishStateAsync(cancellationToken);
        }
        await _voiceSettingsTransitionGate.WaitAsync(cancellationToken);
        try
        {
            if (string.Equals(CurrentSettings.VoiceProviderId, providerId, StringComparison.Ordinal))
            {
                return await PublishStateAsync(cancellationToken);
            }
            var previousSettings = CurrentSettings.Clone();
            var previousResolvedMode = _resolvedVoiceLaneMode;
            var updated = CurrentSettings.Clone();
            updated.VoiceProviderId = providerId;
            _voiceLogin.Cancel();
            try
            {
                await _voiceCoordinator.SetProviderAsync(providerId, CancellationToken.None);
                if (providerId == VoiceProviderIds.Off)
                {
                    updated.VoiceEnabled = false;
                    await _voiceCoordinator.SetFeatureEnabledAsync(false, CancellationToken.None);
                    _resolvedVoiceLaneMode = VoiceLaneMode.Disabled;
                }
                else if (updated.VoiceEnabled && providerId != VoiceProviderIds.CodexAppServer
                    && _voiceCoordinator.Snapshot.Availability != CodexVoiceAvailability.Ready)
                {
                    throw new CodexAppServerProtocolException("voice_provider_unavailable");
                }
                SaveSettings(updated);
            }
            catch
            {
                if (!await RollbackVoiceProviderTransitionAsync(previousSettings, previousResolvedMode))
                {
                    throw new CodexAppServerProtocolException("voice_provider_transition_failed_closed");
                }
                throw;
            }
            return await PublishStateAsync(cancellationToken);
        }
        finally
        {
            _voiceSettingsTransitionGate.Release();
        }
    }

    private async Task<object?> RetryVoiceAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        await _voiceSettingsTransitionGate.WaitAsync(cancellationToken);
        try
        {
            if (CurrentSettings.VoiceEnabled && _voiceLogin.Status != "waiting")
                await _voiceCoordinator.RestartSelectedProviderAsync(cancellationToken);
            return await PublishStateAsync(cancellationToken);
        }
        finally { _voiceSettingsTransitionGate.Release(); }
    }

    private async Task<object?> LoginVoiceAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        if (!_externalIntegrationsEnabled || CurrentSettings.VoiceProviderId != VoiceProviderIds.CodexAppServer || !CurrentSettings.VoiceEnabled)
            throw new CodexAppServerProtocolException("voice_runtime_not_ready");
        await _voiceSettingsTransitionGate.WaitAsync(cancellationToken);
        try
        {
            await _voiceCoordinator.SetFeatureEnabledAsync(false, CancellationToken.None);
            await _voiceLogin.StartAsync(Path.Combine(_settingsStore.RootDirectory, "CodexVoice"), cancellationToken);
            return await PublishStateAsync(cancellationToken);
        }
        finally { _voiceSettingsTransitionGate.Release(); }
    }

    private void OnVoiceLoginChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        if (_voiceLogin.Status == "succeeded") OnChatGptSignedIn();
        _ = RefreshVoiceAfterLoginAsync();
    }

    private async Task RefreshVoiceAfterLoginAsync()
    {
        try
        {
            await _voiceSettingsTransitionGate.WaitAsync();
            try
            {
                if (_disposed) return;
                if (_voiceLogin.Status != "waiting" && CurrentSettings.VoiceEnabled
                    && CurrentSettings.VoiceProviderId == VoiceProviderIds.CodexAppServer)
                    await _voiceCoordinator.SetFeatureEnabledAsync(true);
            }
            finally { _voiceSettingsTransitionGate.Release(); }
            await PostStateEventOnUiThreadAsync("voice.stateChanged");
        }
        catch (Exception) when (_disposed) { }
        catch (Exception) { await PostStateEventOnUiThreadAsync("voice.stateChanged"); }
    }

    private async Task<bool> RollbackVoiceProviderTransitionAsync(
        UserSettings previousSettings,
        VoiceLaneMode previousResolvedMode)
    {
        try
        {
            await _voiceCoordinator.SetProviderAsync(
                previousSettings.VoiceProviderId,
                CancellationToken.None);
            await _voiceCoordinator.SetFeatureEnabledAsync(
                previousSettings.VoiceEnabled,
                CancellationToken.None);
            _resolvedVoiceLaneMode = previousResolvedMode;
            return true;
        }
        catch
        {
            await ForceVoiceRuntimeOffAsync();

            var failClosedSettings = previousSettings.Clone();
            failClosedSettings.VoiceProviderId = VoiceProviderIds.Off;
            failClosedSettings.VoiceEnabled = false;
            var normalized = NormalizeSettings(failClosedSettings);
            try
            {
                _settingsStore.Save(normalized);
            }
            catch
            {
                // Runtime remains OFF even if durable storage is unavailable.
            }
            CurrentSettings = normalized;
            _resolvedVoiceLaneMode = VoiceLaneMode.Disabled;
            SettingsChanged?.Invoke(this, CurrentSettings);
            return false;
        }
    }

    private async Task ForceVoiceRuntimeOffAsync()
    {
        try
        {
            await _voiceCoordinator.SetFeatureEnabledAsync(false, CancellationToken.None);
        }
        catch
        {
        }
        try
        {
            await _voiceCoordinator.SetProviderAsync(VoiceProviderIds.Off, CancellationToken.None);
        }
        catch
        {
        }
    }

    private async Task<object?> ConfigureVoiceOpenAIKeyAsync(
        JsonElement? parameters,
        Func<OpenAIRealtimeApiKey?>? keyPrompt,
        CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        if (keyPrompt is null)
        {
            throw new CodexAppServerProtocolException("voice_key_prompt_unavailable");
        }
        using var apiKey = keyPrompt();
        if (apiKey is null)
        {
            return await PublishStateAsync(cancellationToken);
        }
        await _voiceSettingsTransitionGate.WaitAsync(cancellationToken);
        try
        {
            _openAIRealtimeCredentialStore.Save(apiKey);
            _voiceE2EReceiptStore?.RecordCredentialState(credentialCurrent: true);
            if (CurrentSettings.VoiceEnabled
                && CurrentSettings.VoiceProviderId == VoiceProviderIds.OpenAIRealtimeByok)
            {
                await _voiceCoordinator.RestartSelectedProviderAsync(CancellationToken.None);
            }
            return await PublishStateAsync(cancellationToken);
        }
        finally
        {
            _voiceSettingsTransitionGate.Release();
        }
    }

    private async Task<object?> DeleteVoiceOpenAIKeyAsync(
        JsonElement? parameters,
        Func<System.Windows.Window?>? approvalOwner,
        Func<bool>? approvalDecision,
        CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        if (!ApproveVoiceOpenAIKeyDeletion(approvalOwner, approvalDecision))
        {
            return await PublishStateAsync(cancellationToken);
        }
        await _voiceSettingsTransitionGate.WaitAsync(cancellationToken);
        try
        {
            var restart = CurrentSettings.VoiceEnabled
                && CurrentSettings.VoiceProviderId == VoiceProviderIds.OpenAIRealtimeByok;
            var credentialDeleted = false;
            if (restart)
            {
                await _voiceCoordinator.SetFeatureEnabledAsync(false, CancellationToken.None);
            }
            try
            {
                _openAIRealtimeCredentialStore.Delete();
                credentialDeleted = true;
                if (_openAIRealtimeCredentialStore.HasCredential())
                {
                    throw new CodexAppServerProtocolException("voice_key_delete_unverified");
                }
                _voiceE2EReceiptStore?.RecordCredentialState(credentialCurrent: false);
                if (restart)
                {
                    var disabled = CurrentSettings.Clone();
                    disabled.VoiceEnabled = false;
                    _resolvedVoiceLaneMode = VoiceLaneMode.Disabled;
                    SaveSettings(disabled);
                }
            }
            catch
            {
                if (restart && !credentialDeleted)
                {
                    try
                    {
                        await _voiceCoordinator.SetFeatureEnabledAsync(true, CancellationToken.None);
                    }
                    catch
                    {
                        await ForceVoiceRuntimeOffAsync();
                        var failClosed = CurrentSettings.Clone();
                        failClosed.VoiceProviderId = VoiceProviderIds.Off;
                        failClosed.VoiceEnabled = false;
                        SaveFailClosedVoiceSettings(failClosed);
                    }
                }
                else if (restart)
                {
                    await ForceVoiceRuntimeOffAsync();
                    var failClosed = CurrentSettings.Clone();
                    failClosed.VoiceProviderId = VoiceProviderIds.Off;
                    failClosed.VoiceEnabled = false;
                    SaveFailClosedVoiceSettings(failClosed);
                }
                throw;
            }
            return await PublishStateAsync(cancellationToken);
        }
        finally
        {
            _voiceSettingsTransitionGate.Release();
        }
    }

    private void SaveFailClosedVoiceSettings(UserSettings settings)
    {
        var normalized = NormalizeSettings(settings);
        try
        {
            _settingsStore.Save(normalized);
        }
        catch
        {
            // Keep the current process fail-closed even when disk persistence fails.
        }
        CurrentSettings = normalized;
        _resolvedVoiceLaneMode = VoiceLaneMode.Disabled;
        SettingsChanged?.Invoke(this, CurrentSettings);
    }

    private async Task<object?> SetVoiceLayoutAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var layout = ParseVoiceLaneLayout(ReadRequiredString(parameters, "layout"));
        if (CurrentSettings.VoiceLaneLayout != layout)
        {
            var updated = CurrentSettings.Clone();
            updated.VoiceLaneLayout = layout;
            _resolvedVoiceLaneMode = VoicePanelGeometry.PreferredMode(updated);
            SaveSettings(updated);
        }
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> SetVoiceCalendarAccessAsync(
        JsonElement? parameters,
        Func<System.Windows.Window?>? approvalOwner,
        Func<bool>? approvalDecision,
        CancellationToken cancellationToken)
    {
        await _voiceSettingsTransitionGate.WaitAsync(cancellationToken);
        try
        {
            var enabled = ReadRequiredBool(parameters, "enabled");
            cancellationToken.ThrowIfCancellationRequested();
            if (enabled && !_externalIntegrationsEnabled)
            {
                return await PublishStateAsync(cancellationToken);
            }
            if (enabled
                && !CurrentSettings.VoiceCalendarAccessGranted
                && !ApproveVoiceCalendarAccess(approvalOwner, approvalDecision))
            {
                return await PublishStateAsync(cancellationToken);
            }
            if (CurrentSettings.VoiceCalendarAccessGranted == enabled)
            {
                return await PublishStateAsync(cancellationToken);
            }

            var voiceWasEnabled = CurrentSettings.VoiceEnabled;
            var stoppedForRevocation = false;
            if (!enabled && voiceWasEnabled)
            {
                await _voiceCoordinator.SetFeatureEnabledAsync(false, CancellationToken.None);
                stoppedForRevocation = true;
            }

            var updated = CurrentSettings.Clone();
            updated.VoiceCalendarAccessGranted = enabled;
            SaveSettings(updated);
            if (voiceWasEnabled)
            {
                if (!stoppedForRevocation)
                {
                    await _voiceCoordinator.SetFeatureEnabledAsync(false, cancellationToken);
                }
                await _voiceCoordinator.SetFeatureEnabledAsync(true, cancellationToken);
            }
            return await PublishStateAsync(cancellationToken);
        }
        finally
        {
            _voiceSettingsTransitionGate.Release();
        }
    }

    private bool ApproveVoiceOpenAIKeyDeletion(
        Func<System.Windows.Window?>? approvalOwner,
        Func<bool>? approvalDecision)
    {
        if (approvalDecision is not null)
        {
            return approvalDecision();
        }
        var owner = approvalOwner?.Invoke();
        if (owner is null || !owner.IsVisible)
        {
            return false;
        }
        var english = CurrentSettings.Language == AppLanguage.English;
        var result = System.Windows.MessageBox.Show(
            owner,
            !_externalIntegrationsEnabled
                ? english
                    ? "Delete the OpenAI Realtime API key from this isolated E2E process? Voice will stop until a key is configured again."
                    : "この隔離E2EプロセスからOpenAI Realtime APIキーを削除しますか？再設定するまでVoiceは停止します。"
                : english
                    ? "Delete the OpenAI Realtime API key from Windows Credential Manager? Voice will stop until a key is configured again."
                    : "OpenAI Realtime APIキーをWindows Credential Managerから削除しますか？再設定するまでVoiceは停止します。",
            english ? "Delete OpenAI API key" : "OpenAI APIキーを削除",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Warning,
            System.Windows.MessageBoxResult.No);
        return result == System.Windows.MessageBoxResult.Yes;
    }

    private bool ApproveVoiceCalendarAccess(
        Func<System.Windows.Window?>? approvalOwner,
        Func<bool>? approvalDecision)
    {
        if (approvalDecision is not null)
        {
            return approvalDecision();
        }
        var owner = approvalOwner?.Invoke();
        if (owner is null || !owner.IsVisible)
        {
            return false;
        }
        var english = CurrentSettings.Language == AppLanguage.English;
        var result = System.Windows.MessageBox.Show(
            owner,
            english
                ? "Voice Lane may send today's Calendar event titles and times to the selected Voice provider and may request approved Calendar creation.\n\nAllow Calendar access for Voice Lane?"
                : "Voice Laneは今日のCalendar予定名と時刻を選択中のVoice Providerへ送信し、承認付きの予定作成を要求する場合があります。\n\nVoice LaneのCalendarアクセスを許可しますか？",
            english ? "Allow Voice Calendar access" : "VoiceのCalendarアクセスを許可",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Warning,
            System.Windows.MessageBoxResult.No);
        return result == System.Windows.MessageBoxResult.Yes;
    }

    private async Task<object?> SetVoiceMutedAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _voiceCoordinator.SetMuted(ReadRequiredBool(parameters, "muted"));
        return await PublishStateAsync(cancellationToken);
    }

    private Task<object?> RequestVoiceMicrophoneAsync(
        JsonElement? parameters,
        Func<bool>? registerGesture,
        CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        if (!CurrentSettings.VoiceEnabled
            || !_panelOpen
            || _voiceCoordinator.Snapshot.Availability != CodexVoiceAvailability.Ready
            || registerGesture?.Invoke() != true)
        {
            throw new CodexAppServerProtocolException("microphone_request_not_allowed");
        }
        _voiceCoordinator.BeginMicrophonePermissionRequest();
        var mediaLease = _voiceE2EReceiptStore?.BeginMediaAttempt();
        return Task.FromResult<object?>(new
        {
            allowedForPrompt = true,
            mediaLease
        });
    }

    private async Task<object?> StartVoiceRealtimeAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        var sdp = ReadRequiredString(parameters, "sdp");
        var result = await _voiceCoordinator.StartRealtimeAsync(sdp, cancellationToken);
        return new
        {
            generation = result.Generation,
            threadId = result.ThreadId,
            providerId = _voiceCoordinator.ProviderId
        };
    }

    private Task<object?> ConfirmVoiceRealtimeAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _voiceCoordinator.ConfirmRealtimeConnected(
            ReadRequiredInt(parameters, "generation"),
            ReadRequiredString(parameters, "threadId"));
        _voiceE2EReceiptStore?.RecordMediaEvent(VoiceE2EMediaEventKind.TransportAttached);
        _ = PostStateEventOnUiThreadAsync("voice.stateChanged");
        return Task.FromResult<object?>(new { connected = true });
    }

    private async Task<object?> AbortVoiceRealtimeAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        await _voiceCoordinator.AbortRealtimeStartAsync(
            ReadRequiredString(parameters, "reason"),
            cancellationToken);
        _voiceE2EReceiptStore?.RecordMediaEvent(VoiceE2EMediaEventKind.TransportDetached);
        return new { aborted = true };
    }

    private Task<object?> RecordVoiceMediaEventAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var value = ReadRequiredString(parameters, "kind");
        if (!VoiceE2EReceiptStore.TryParseMediaEvent(value, out var eventKind))
        {
            throw new InvalidOperationException("Unknown Voice E2E media event.");
        }
        var mediaLease = ReadRequiredString(parameters, "mediaLease");
        if (_voiceE2EReceiptStore?.RecordRendererMediaEvent(mediaLease, eventKind) != true)
        {
            throw new InvalidOperationException("Voice E2E media event was stale or out of sequence.");
        }
        _ = PostStateEventOnUiThreadAsync("voice.stateChanged");
        return Task.FromResult<object?>(new { recorded = true });
    }

    private async Task<object?> ConfirmVoicePhysicalMediaAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        var store = _voiceE2EReceiptStore
            ?? throw new InvalidOperationException("Voice E2E confirmation is unavailable.");
        if (!store.CanRequestPhysicalMediaConfirmation)
        {
            throw new InvalidOperationException("Voice E2E media diagnostics are not ready for confirmation.");
        }

        var english = CurrentSettings.Language == AppLanguage.English;
        var message = english
            ? "Did you personally speak through the microphone and hear the remote assistant audio in this Voice E2E session?"
            : "このVoice E2Eセッションで、実際にマイクへ話し、相手の応答音声が聞こえたことを確認しましたか？";
        var title = english ? "Confirm physical Voice media" : "実音声の確認";
        var owner = _voiceApprovalOwner?.Invoke();
        var result = owner is null
            ? System.Windows.MessageBox.Show(
                message,
                title,
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Question,
                System.Windows.MessageBoxResult.No)
            : System.Windows.MessageBox.Show(
                owner,
                message,
                title,
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Question,
                System.Windows.MessageBoxResult.No);
        cancellationToken.ThrowIfCancellationRequested();
        if (result == System.Windows.MessageBoxResult.Yes
            && !store.RecordPhysicalMediaUserConfirmation())
        {
            throw new InvalidOperationException("Voice E2E media state changed before confirmation.");
        }
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<object?> HandleVoiceRealtimeEventAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        var eventPayload = ReadRequiredObject(parameters, "event");
        var result = await _voiceCoordinator.HandleRealtimeFunctionEventAsync(
            ReadRequiredInt(parameters, "generation"),
            ReadRequiredString(parameters, "threadId"),
            eventPayload,
            cancellationToken);
        if (IsVerifiedTimerCapabilityReadback(eventPayload, result))
        {
            _voiceE2EReceiptStore?.RecordTimerCapabilityReadback();
        }
        return new
        {
            handled = result.Handled,
            callId = result.CallId,
            output = result.Output
        };
    }

    private static bool IsVerifiedTimerCapabilityReadback(
        JsonElement eventPayload,
        VoiceRealtimeFunctionResult result)
    {
        if (!result.Handled
            || string.IsNullOrWhiteSpace(result.Output)
            || !eventPayload.TryGetProperty("name", out var name)
            || name.ValueKind != JsonValueKind.String
            || name.GetString() != OpenAIRealtimeCapabilityRuntime.TimerStartTool)
        {
            return false;
        }
        try
        {
            using var document = JsonDocument.Parse(result.Output);
            var root = document.RootElement;
            return root.TryGetProperty("status", out var status)
                && status.ValueKind == JsonValueKind.String
                && status.GetString() == "succeeded"
                && root.TryGetProperty("readback", out var readback)
                && readback.ValueKind == JsonValueKind.String
                && readback.GetString() == "verified";
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task<object?> EndVoiceSessionAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        await _voiceCoordinator.StopRealtimeAsync(cancellationToken);
        _voiceE2EReceiptStore?.RecordMediaEvent(VoiceE2EMediaEventKind.TransportDetached);
        return await PublishStateAsync(cancellationToken);
    }

    private async Task<bool> RequestVoiceNativeApprovalAsync(VoiceNativeApproval request, CancellationToken cancellationToken)
    {

        cancellationToken.ThrowIfCancellationRequested();
        if (CurrentSettings.CodexAllowAllAppActions) return true;
        return await _voiceTimerApprovalCoordinator.RequestAsync(new VoiceTimerApprovalRequest(request.Title, 0),
            async (_, token) =>
            {
                var owner = ChatApprovalOwner?.Invoke() ?? _voiceApprovalOwner?.Invoke();
                if (owner is null) return false;
                return await VoiceTimerApprovalDialog.ShowContentAsync(owner, request.Title, request.Details,
                    CurrentSettings.Language == AppLanguage.English, token).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> RequestVoiceTimerApprovalAsync(
        VoiceTimerApprovalRequest request,
        CancellationToken cancellationToken)
    {

        cancellationToken.ThrowIfCancellationRequested();
        if (CurrentSettings.CodexAllowAllAppActions) return true;
        return await _voiceTimerApprovalCoordinator.RequestAsync(
            request,
            PresentVoiceTimerApprovalAsync,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> RequestVoiceCalendarCreateApprovalAsync(
        VoiceCalendarCreateApprovalRequest request,
        CancellationToken cancellationToken)
    {

        cancellationToken.ThrowIfCancellationRequested();
        if (CurrentSettings.CodexAllowAllAppActions) return true;
        return await _voiceCalendarCreateApprovalCoordinator.RequestAsync(
            request,
            PresentVoiceCalendarCreateApprovalAsync,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> PresentVoiceCalendarCreateApprovalAsync(
        VoiceCalendarCreateApprovalRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var owner = ChatApprovalOwner?.Invoke() ?? _voiceApprovalOwner?.Invoke();
        if (owner is null)
        {
            return false;
        }
        return await VoiceCalendarCreateApprovalDialog.ShowAsync(
            owner,
            request,
            CurrentSettings.Language == AppLanguage.English,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> PresentVoiceTimerApprovalAsync(
        VoiceTimerApprovalRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var owner = ChatApprovalOwner?.Invoke() ?? _voiceApprovalOwner?.Invoke();
        if (owner is null)
        {
            return false;
        }
        return await VoiceTimerApprovalDialog.ShowAsync(
            owner,
            request,
            CurrentSettings.Language == AppLanguage.English,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<object?> StartTodayFocusFromCalendarAsync(
        JsonElement? parameters,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CurrentSettings.AiNativeEnabled
            || _capabilityBroker is null
            || _todayFocusTextAdapter is null
            || _aiNativeExecutionLease is null)
        {
            throw new CapabilityBrokerException("CAPABILITY_UNAVAILABLE", "today_focus");
        }
        _aiNativeExecutionLease.RequireActive();
        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _aiNativeExecutionLease.CancellationToken);
        var effectiveCancellation = linkedCancellation.Token;
        effectiveCancellation.ThrowIfCancellationRequested();

        var eventRef = ReadRequiredString(parameters, "eventRef");
        if (string.IsNullOrEmpty(eventRef) || eventRef.EnumerateRunes().Count() > 256)
        {
            throw new CapabilityBrokerException("CAPABILITY_PLAN_INVALID", "event_ref");
        }

        var principal = new CapabilityPrincipal("local-user");
        var permissions = new CapabilityPermissionSet(
            principal,
            new HashSet<string>(
                ["calendar.events.read", "sticky.write", "timer.write"],
                StringComparer.Ordinal));
        var now = DateTimeOffset.Now;
        var events = await _todayFocusTextAdapter.ListTodayAsync(
            CapabilityTimeZoneId(),
            principal,
            permissions,
            now,
            effectiveCancellation);
        var selected = events.FirstOrDefault(item => item.EventRef == eventRef)
            ?? throw new CapabilityBrokerException("CAPABILITY_UNAVAILABLE", "calendar_event");
        var purpose = string.IsNullOrEmpty(selected.SafeTitle) ? "今日の予定" : selected.SafeTitle;
        var draft = _todayFocusTextAdapter.PrepareFocus(
            selected,
            1_500,
            purpose,
            principal,
            permissions,
            now);
        var request = draft.Preparation.ApprovalRequest
            ?? throw new CapabilityBrokerException("CAPABILITY_APPROVAL_REQUIRED", draft.Plan.Id);

        var english = CurrentSettings.Language == AppLanguage.English;
        var result = System.Windows.MessageBox.Show(
            english
                ? $"{draft.ApprovalText}\n\nStart a 25-minute Timer and save this purpose to Sticky Notes?"
                : $"{draft.ApprovalText}\n\n25分Timerを開始し、この目的をSticky Notesへ保存します。",
            english ? "Approve Today Focus" : "Today Focusを承認",
            System.Windows.MessageBoxButton.YesNo,
            System.Windows.MessageBoxImage.Question,
            System.Windows.MessageBoxResult.No);
        effectiveCancellation.ThrowIfCancellationRequested();
        if (result != System.Windows.MessageBoxResult.Yes)
        {
            try
            {
                _ = _capabilityBroker.DecideApproval(
                    request.Id,
                    draft.Preparation.PlanDigest,
                    CapabilityApprovalDecision.Reject,
                    now);
            }
            catch (CapabilityBrokerException ex) when (ex.Code == "CAPABILITY_APPROVAL_REJECTED")
            {
            }
            return new { status = "rejected" };
        }

        var receipt = await _todayFocusTextAdapter.ApproveAndExecuteAsync(
            draft,
            permissions,
            DateTimeOffset.Now,
            effectiveCancellation);
        return new
        {
            status = receipt.Status.WireValue(),
            replayed = receipt.Replayed,
            readbackVerified = receipt.Steps.All(step => step.Readback.Status == CapabilityReadbackStatus.Verified),
            capabilities = receipt.Steps.Select(step => step.Capability.Id).ToArray()
        };
    }

    private static string CapabilityTimeZoneId()
    {
        var identifier = TimeZoneInfo.Local.Id;
        if (identifier == "UTC" || identifier.Contains('/'))
        {
            return identifier;
        }
        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(identifier, out var converted)
            && !string.IsNullOrEmpty(converted))
        {
            return converted;
        }
        throw new CapabilityBrokerException("CAPABILITY_UNAVAILABLE", "timezone");
    }

    public async Task NotifyPanelOpenedAsync()
    {
        _panelOpen = true;
        _voiceCoordinator.SetUiAttached(true);
        if (!CurrentSettings.RememberLastSelectedProvider && _assetDropPreviousProvider is null)
        {
            _selectedProviderId = ResolvePreferredProviderId();
        }

        await SynchronizeControlsLifecycleAsync();
        await PostStateEventAsync("panel.opened");
    }

    public async Task NotifyPanelClosedAsync()
    {
        if (_inlineChat is not null) { _inlineChat.Focused = false; _inlineChat.MenuOpen = false; }
        if (_assetDropPreviousProvider is not null) await FinishAssetDropAsync(false);
        _panelOpen = false;
        _voiceCoordinator.SetMuted(true);
        _voiceCoordinator.SetUiAttached(false);
        await SynchronizeControlsLifecycleAsync();
        await PostEventAsync("panel.closed", new { closed = true });
    }

    public async Task SelectProviderFromShellAsync(string providerId, CancellationToken cancellationToken = default)
    {
        var provider = FindProvider(providerId);
        if (provider is null || !IsVisible(provider.Id))
        {
            return;
        }

        _selectedProviderId = provider.Id;
        PersistLastSelectedProvider(provider.Id);
        await PublishStateAsync(cancellationToken);
    }

    public void SetResolvedVoiceLaneMode(VoiceLaneMode mode)
    {
        if (_resolvedVoiceLaneMode == mode)
        {
            return;
        }
        _resolvedVoiceLaneMode = mode;
        _ = PostStateEventOnUiThreadAsync("state.changed");
    }

    public async Task NotifySystemTransitionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await _voiceCoordinator.NotifySystemTransitionAsync(cancellationToken);
        }
        finally
        {
            try { _ = _generatedPocketApps?.RecoverAfterSystemTransition(); } catch { }
            _pocketAppGenerationController?.RecoverAfterSystemTransition();
        }
    }

    private void OnVoiceSnapshotChanged(object? sender, CodexVoiceSnapshot snapshot)
    {
        _ = sender;
        var runtimeActive = snapshot.Availability != CodexVoiceAvailability.Disabled;
        if (_voiceRuntimeActive != runtimeActive)
        {
            _voiceRuntimeActive = runtimeActive;
            _resolvedVoiceLaneMode = runtimeActive
                ? CurrentSettings.VoiceLaneLayout == VoiceLaneLayoutPreference.Expanded
                    ? VoiceLaneMode.Expanded
                    : VoiceLaneMode.Compact
                : VoiceLaneMode.Disabled;
            SettingsChanged?.Invoke(this, CurrentSettings);
        }
        RecordVoiceE2EReceipt(snapshot);
        _ = PostStateEventOnUiThreadAsync("voice.stateChanged");
    }

    private void RecordVoiceE2EReceipt(CodexVoiceSnapshot snapshot)
    {
        if (_voiceE2EReceiptStore is null)
        {
            return;
        }
        var credentialCurrent = false;
        try
        {
            credentialCurrent = _openAIRealtimeCredentialStore.HasCredential();
        }
        catch (InvalidOperationException)
        {
        }
        _voiceE2EReceiptStore.RecordSnapshot(
            snapshot,
            CurrentSettings.VoiceEnabled,
            CurrentSettings.VoiceProviderId,
            credentialCurrent);
    }

    private void OnVoiceTransportSignal(object? sender, VoiceTransportSignal signal)
    {
        _ = sender;
        _ = PostPanelEventOnUiThreadAsync(
            "voice.transportSignal",
            new
            {
                generation = signal.Generation,
                threadId = signal.ThreadId,
                type = "answer",
                sdp = signal.Sdp
            });
    }

    private void SaveSettings(UserSettings settings)
    {
        var normalized = NormalizeSettings(settings);
        _settingsStore.Save(normalized);
        CurrentSettings = normalized;
        _clipboardBridgeController.ApplySettings(CurrentSettings, IsVisible("clipboard"));
        SettingsChanged?.Invoke(this, CurrentSettings);
    }

    private async Task<object> PublishStateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var state = BuildState(_requestSurface.Value ?? BridgeSurface.Panel);
        await SynchronizeControlsLifecycleAsync(cancellationToken);
        await PostStateEventAsync("state.changed");
        return state;
    }

    private Task SynchronizeControlsLifecycleAsync(CancellationToken cancellationToken = default)
    {
        var shouldBeActive = _panelOpen
            && string.Equals(_selectedProviderId, "controls", StringComparison.OrdinalIgnoreCase)
            && IsVisible("controls");
        return _controlsBridgeController.SetActiveAsync(shouldBeActive, cancellationToken);
    }

    private void OnControlsSnapshotChanged(object? sender, ControlsSnapshot snapshot)
    {
        _ = sender;
        _ = PostEventOnUiThreadAsync("controls.stateChanged", snapshot);
    }

    private void OnControlsMediaSourceOpened(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        PanelCloseRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnControlsPreviewStateChanged(object? sender, MediaPreviewState preview)
    {
        _ = sender;
        _ = PostEventOnUiThreadAsync("controls.previewState", preview);
    }

    private void OnControlsPreviewFrameArrived(object? sender, MediaPreviewFrame frame)
    {
        _ = sender;
        lock (_previewFrameSync)
        {
            _pendingPreviewFrame = frame;
            if (_previewPostScheduled)
            {
                return;
            }

            _previewPostScheduled = true;
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            lock (_previewFrameSync)
            {
                _previewPostScheduled = false;
            }

            return;
        }

        _ = dispatcher.InvokeAsync(DrainPreviewFramesAsync).Task.Unwrap();
    }

    private async Task DrainPreviewFramesAsync()
    {
        while (true)
        {
            MediaPreviewFrame? frame;
            lock (_previewFrameSync)
            {
                frame = _pendingPreviewFrame;
                _pendingPreviewFrame = null;
                if (frame is null)
                {
                    _previewPostScheduled = false;
                    return;
                }
            }

            await PostEventAsync("controls.previewFrame", frame);
        }
    }

    private Task PostEventOnUiThreadAsync(string eventName, object? payload)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            return PostEventAsync(eventName, payload);
        }

        return dispatcher.InvokeAsync(() => PostEventAsync(eventName, payload)).Task.Unwrap();
    }

    private Task PostPanelEventOnUiThreadAsync(string eventName, object? payload)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            return PostPanelEventAsync(eventName, payload);
        }
        return dispatcher.InvokeAsync(() => PostPanelEventAsync(eventName, payload)).Task.Unwrap();
    }

    private Task PostStateEventOnUiThreadAsync(string eventName)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            return PostStateEventAsync(eventName);
        }

        return dispatcher.InvokeAsync(() => PostStateEventAsync(eventName)).Task.Unwrap();
    }

    private async Task PostEventAsync(string eventName, object? payload)
    {
        foreach (var dispatcher in _dispatchers.Keys.ToArray())
        {
            await dispatcher.PostEventAsync(eventName, payload);
        }
    }

    private async Task PostPanelEventAsync(string eventName, object? payload)
    {
        foreach (var item in _dispatchers.ToArray())
        {
            if (item.Value == BridgeSurface.Panel)
            {
                await item.Key.PostEventAsync(eventName, payload);
            }
        }
    }

    private async Task PostStateEventAsync(string eventName)
    {
        foreach (var item in _dispatchers.ToArray())
        {
            await item.Key.PostEventAsync(
                eventName,
                BuildState(item.Value));
        }
    }

    private string ResolveInitialProviderId()
    {
        if (CurrentSettings.RememberLastSelectedProvider
            && IsSelectableProvider(CurrentSettings.LastSelectedProviderId))
        {
            return CurrentSettings.LastSelectedProviderId!;
        }

        if (IsSelectableProvider(CurrentSettings.PreferredProviderId))
        {
            return CurrentSettings.PreferredProviderId!;
        }

        return OrderedProviders().FirstOrDefault()?.Id
            ?? _providerRegistry.Providers.FirstOrDefault()?.Id
            ?? string.Empty;
    }

    private IEnumerable<ProviderDescriptor> OrderedProviders()
    {
        var yielded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var providerId in CurrentSettings.ProviderOrder)
        {
            var provider = FindProvider(providerId);
            if (provider is not null && IsVisible(provider.Id))
            {
                yielded.Add(provider.Id);
                yield return provider;
            }
        }
        foreach (var provider in AvailableProviders())
        {
            if (yielded.Add(provider.Id) && IsVisible(provider.Id))
            {
                yield return provider;
            }
        }
    }

    private bool IsVisible(string providerId)
    {
        var provider = FindProvider(providerId);
        if (provider is null
            || (providerId == "today-focus" && CurrentSettings.TodayFocusRemoved)
            || (!provider.DefaultVisible && !CurrentSettings.AiNativeEnabled))
        {
            return false;
        }
        return !CurrentSettings.ProviderVisibility.TryGetValue(providerId, out var visible) || visible;
    }

    private string ResolvePreferredProviderId()
    {
        return IsSelectableProvider(CurrentSettings.PreferredProviderId)
            ? CurrentSettings.PreferredProviderId!
            : OrderedProviders().FirstOrDefault()?.Id ?? string.Empty;
    }

    private bool IsSelectableProvider(string? providerId)
    {
        return !string.IsNullOrWhiteSpace(providerId)
            && FindProvider(providerId) is not null
            && IsVisible(providerId);
    }

    private void PersistLastSelectedProvider(string providerId)
    {
        if (!CurrentSettings.RememberLastSelectedProvider
            || string.Equals(CurrentSettings.LastSelectedProviderId, providerId, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var updated = CurrentSettings.Clone();
        updated.LastSelectedProviderId = providerId;
        CurrentSettings = NormalizeSettings(updated);
        _settingsStore.Save(CurrentSettings);
    }

    private void OnGeneratedPocketAppsRefreshed()
    {
        CurrentSettings = NormalizeSettings(CurrentSettings.Clone());
        if (!IsSelectableProvider(_selectedProviderId))
        {
            _selectedProviderId = ResolveInitialProviderId();
        }
        _settingsStore.Save(CurrentSettings);
        SettingsChanged?.Invoke(this, CurrentSettings);
        _ = PostStateEventOnUiThreadAsync("state.changed");
    }

    private UserSettings NormalizeSettings(UserSettings settings)
    {
        var activeProviderIds = AvailableProviderIds();
        if (_generatedPocketApps is null
            || !_generatedPocketApps.TryGetManagedAppIds(out var managedAppIds))
        {
            return UserSettingsStore.NormalizeForBootstrap(settings, activeProviderIds);
        }
        var knownProviderIds = activeProviderIds
            .Concat(managedAppIds.Select(PocketSurfaceRegistry.GeneratedProviderId))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return UserSettingsStore.Normalize(settings, knownProviderIds);
    }

    private IReadOnlyList<ProviderDescriptor> AvailableProviders()
    {
        var generated = _generatedPocketApps?.SurfaceRegistry.Routes
            .Select(route => new ProviderDescriptor(
                route.ProviderId,
                route.Title,
                "target",
                "Personal Pocket App",
                "A generated Pocket App running through the shared Capability Broker."))
            ?? Enumerable.Empty<ProviderDescriptor>();
        return _providerRegistry.Providers
            .Concat(generated)
            .GroupBy(provider => provider.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToArray();
    }

    private IReadOnlyList<string> AvailableProviderIds() =>
        AvailableProviders().Select(provider => provider.Id).ToArray();

    private IReadOnlyList<string> EffectiveProviderOrder()
    {
        var available = AvailableProviderIds();
        var availableSet = available.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ordered = CurrentSettings.ProviderOrder
            .Where(availableSet.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var orderedSet = ordered.ToHashSet(StringComparer.OrdinalIgnoreCase);
        ordered.AddRange(available.Where(orderedSet.Add));
        return ordered;
    }

    private ProviderDescriptor? FindProvider(string id) =>
        AvailableProviders().FirstOrDefault(
            provider => string.Equals(provider.Id, id, StringComparison.OrdinalIgnoreCase));

    private PocketSurfaceRegistry.Route? SelectedGeneratedRoute() =>
        _generatedPocketApps?.SurfaceRegistry.Routes.FirstOrDefault(
            route => string.Equals(route.ProviderId, _selectedProviderId, StringComparison.OrdinalIgnoreCase));

    private string? SelectedPocketSurfaceAppId() =>
        string.Equals(_selectedProviderId, "today-focus", StringComparison.OrdinalIgnoreCase)
            ? _pocketAppHostController?.AppId
            : SelectedGeneratedRoute()?.AppId;

    private async Task<PocketAppStateTransitionLease> BeginSelectedPocketAppStateTransitionAsync(
        CancellationToken cancellationToken)
    {
        var appId = SelectedPocketSurfaceAppId();
        if (appId is null) { return PocketAppStateTransitionLease.Noop(string.Empty); }
        var begin = _pocketAppStateTransitionBegin;
        if (begin is null) { return PocketAppStateTransitionLease.Noop(appId); }
        try
        {
            return await begin(appId, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return PocketAppStateTransitionLease.Failed(appId);
        }
    }

    private async Task CompletePocketAppStateTransitionAsync(PocketAppStateTransitionLease? lease)
    {
        var complete = _pocketAppStateTransitionComplete;
        if (lease is null || complete is null) { return; }
        try
        {
            await complete(lease);
        }
        catch
        {
        }
    }

    private static object? DeserializeObject(JsonElement? parameters)
    {
        if (parameters is null)
        {
            return null;
        }

        return JsonSerializer.Deserialize<object>(parameters.Value.GetRawText(), BridgeJson.Options);
    }

    private static JsonElement ReadRequiredObject(JsonElement? parameters, string propertyName)
    {
        if (parameters is null
            || parameters.Value.ValueKind != JsonValueKind.Object
            || !parameters.Value.TryGetProperty(propertyName, out var value)
            || value.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException($"Missing object parameter: {propertyName}");
        }
        return value.Clone();
    }

    private static string ReadRequiredString(JsonElement? parameters, string propertyName)
    {
        if (parameters is null
            || !parameters.Value.TryGetProperty(propertyName, out var property)
            || property.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException($"Missing string parameter: {propertyName}");
        }

        return property.GetString() ?? string.Empty;
    }

    private static bool ReadRequiredBool(JsonElement? parameters, string propertyName)
    {
        if (parameters is null
            || !parameters.Value.TryGetProperty(propertyName, out var property)
            || property.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new InvalidOperationException($"Missing bool parameter: {propertyName}");
        }

        return property.GetBoolean();
    }

    private static int ReadRequiredInt(JsonElement? parameters, string propertyName)
    {
        if (parameters is null
            || !parameters.Value.TryGetProperty(propertyName, out var property)
            || property.ValueKind != JsonValueKind.Number
            || !property.TryGetInt32(out var value)
            || value <= 0)
        {
            throw new InvalidOperationException($"Missing integer parameter: {propertyName}");
        }
        return value;
    }

    private static List<string> ReadRequiredStringArray(JsonElement? parameters, string propertyName)
    {
        if (parameters is null
            || !parameters.Value.TryGetProperty(propertyName, out var property)
            || property.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException($"Missing string array parameter: {propertyName}");
        }

        return property.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => item.GetString() ?? string.Empty)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToList();
    }

    private static PanelSize ParsePanelSize(string value)
    {
        return value.ToLowerInvariant() switch
        {
            "small" => PanelSize.Small,
            "large" => PanelSize.Large,
            "extralarge" => PanelSize.ExtraLarge,
            _ => PanelSize.Medium
        };
    }

    private static DisplayPlacement ParseDisplayPlacement(string value)
    {
        return value.ToLowerInvariant() switch
        {
            "sub" => DisplayPlacement.Sub,
            "all" => DisplayPlacement.All,
            _ => DisplayPlacement.Main
        };
    }

    private static ProviderSwitchingMode ParseSwitchingMode(string value)
    {
        return value.Equals("hover", StringComparison.OrdinalIgnoreCase)
            ? ProviderSwitchingMode.Hover
            : ProviderSwitchingMode.Click;
    }

    private static PanelTextSize ParseTextSize(string value)
    {
        return value.ToLowerInvariant() switch
        {
            "small" => PanelTextSize.Small,
            "large" => PanelTextSize.Large,
            "extralarge" => PanelTextSize.ExtraLarge,
            _ => PanelTextSize.Medium
        };
    }

    private static AppLanguage ParseLanguage(string value)
    {
        return value.Equals("en", StringComparison.OrdinalIgnoreCase)
            ? AppLanguage.English
            : AppLanguage.Japanese;
    }

    private static VoiceLaneLayoutPreference ParseVoiceLaneLayout(string value)
    {
        return value.Equals("expanded", StringComparison.OrdinalIgnoreCase)
            ? VoiceLaneLayoutPreference.Expanded
            : VoiceLaneLayoutPreference.Compact;
    }

    private static CapabilityDataRetentionPeriod ParseCapabilityDataRetentionPeriod(string value)
    {
        return value switch
        {
            "sevenDays" => CapabilityDataRetentionPeriod.SevenDays,
            "thirtyDays" => CapabilityDataRetentionPeriod.ThirtyDays,
            "ninetyDays" => CapabilityDataRetentionPeriod.NinetyDays,
            "forever" => CapabilityDataRetentionPeriod.Forever,
            _ => throw new InvalidOperationException("Unknown capability data retention period.")
        };
    }

    // Called once at normal startup. The Run entry may point at another build's folder that no longer exists,
    // so it is re-registered whenever the setting is on and the entry differs from the expected command.
    internal bool RepairStartupRegistration()
    {
        if (!_externalIntegrationsEnabled || !CurrentSettings.StartWithWindows)
        {
            return false;
        }

        try
        {
            if (_startupRegistration.IsRegistered())
            {
                return false;
            }

            _startupRegistration.SetRegistered(true);
            Services.AppDiagnostics.Record("startup.registration.repaired");
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or IOException
            or System.Security.SecurityException)
        {
            Services.AppDiagnostics.Record("startup.registration.repair.failed", ex);
            return false;
        }
    }

    private bool IsStartupRegistered()
    {
        try
        {
            return _startupRegistration.IsRegistered();
        }
        catch (UnauthorizedAccessException)
        {
            return CurrentSettings.StartWithWindows;
        }
        catch (InvalidOperationException)
        {
            return CurrentSettings.StartWithWindows;
        }
    }

    private void OnTimerAlertFired(object? sender, TimerAlert alert)
    {
        _ = sender;
        TimerAlertFired?.Invoke(this, alert);
        _ = PostEventOnUiThreadAsync("timer.alert", new { alert, state = _timerBridgeHandlers.GetSnapshot() });
    }

    private void OnTimerAlertChanged(object? sender, TimerAlert? alert)
    {
        _ = sender;
        TimerAlertChanged?.Invoke(this, alert);
    }

    private void OnClipboardExternalDragStarted(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        ExternalDragStarted?.Invoke(this, EventArgs.Empty);
    }

    private static string ToWireValue(PanelSize panelSize)
    {
        return panelSize switch
        {
            PanelSize.Small => "small",
            PanelSize.Large => "large",
            PanelSize.ExtraLarge => "extraLarge",
            _ => "medium"
        };
    }

    private static string ToWireValue(DisplayPlacement placement)
    {
        return placement switch
        {
            DisplayPlacement.Sub => "sub",
            DisplayPlacement.All => "all",
            _ => "main"
        };
    }

    private static string ToWireValue(PanelTextSize textSize)
    {
        return textSize switch
        {
            PanelTextSize.Small => "small",
            PanelTextSize.Large => "large",
            PanelTextSize.ExtraLarge => "extraLarge",
            _ => "medium"
        };
    }

    private static string ToWireValue(ProviderSwitchingMode switchingMode)
    {
        return switchingMode == ProviderSwitchingMode.Hover ? "hover" : "click";
    }

    private static string ToWireValue(AppLanguage language)
    {
        return language == AppLanguage.English ? "en" : "ja";
    }

    private static string ToWireValue(VoiceLaneLayoutPreference layout)
    {
        return layout == VoiceLaneLayoutPreference.Expanded ? "expanded" : "compact";
    }

    private static string ToWireValue(CapabilityDataRetentionPeriod period)
    {
        return period switch
        {
            CapabilityDataRetentionPeriod.SevenDays => "sevenDays",
            CapabilityDataRetentionPeriod.ThirtyDays => "thirtyDays",
            CapabilityDataRetentionPeriod.NinetyDays => "ninetyDays",
            CapabilityDataRetentionPeriod.Forever => "forever",
            _ => "ninetyDays"
        };
    }

    private static string ToWireValue(VoiceLaneMode mode)
    {
        return mode switch
        {
            VoiceLaneMode.Compact => "compact",
            VoiceLaneMode.Expanded => "expanded",
            _ => "disabled"
        };
    }

    internal static string ToVoiceAvailabilityWireValue(CodexVoiceAvailability availability) =>
        availability switch
        {
            CodexVoiceAvailability.Disabled => "disabled",
            CodexVoiceAvailability.Ready => "ready",
            CodexVoiceAvailability.Unavailable => "unavailable",
            CodexVoiceAvailability.SignedOut => "signedOut",
            CodexVoiceAvailability.SchemaMismatch => "schemaMismatch",
            CodexVoiceAvailability.CapabilityBlocked => "capabilityBlocked",
            _ => "unavailable"
        };

    private static string ToWireValue(CodexVoiceSessionStatus status) =>
        status switch
        {
            CodexVoiceSessionStatus.RequestingPermission => "requesting_permission",
            CodexVoiceSessionStatus.RecoverableFailure => "recoverable_failure",
            CodexVoiceSessionStatus.BlockedFailure => "blocked_failure",
            _ => status.ToString().ToLowerInvariant()
        };

    private static string ToWireValue(VoiceActivity activity) =>
        activity == VoiceActivity.WaitingForApproval
            ? "waiting_for_approval"
            : activity.ToString().ToLowerInvariant();

    private static string ToWireValue(AgentSessionStatus status) =>
        status == AgentSessionStatus.WaitingForUser
            ? "waiting_for_user"
            : status.ToString().ToLowerInvariant();

    private string ProviderText(ProviderDescriptor provider, ProviderTextKind kind)
    {
        if (CurrentSettings.Language == AppLanguage.English)
        {
            return kind switch
            {
                ProviderTextKind.Summary => provider.Summary,
                ProviderTextKind.Body => provider.Body,
                _ => provider.Title
            };
        }

        return (provider.Id.ToLowerInvariant(), kind) switch
        {
            ("controls", ProviderTextKind.Title) => "コントロール",
            ("controls", ProviderTextKind.Summary) => "ディスプレイ・音量・メディア",
            ("controls", ProviderTextKind.Body) => "明るさ、音量、ミュート、再生中のメディアを操作します。",
            ("calculator", ProviderTextKind.Title) => "電卓",
            ("calculator", ProviderTextKind.Summary) => "履歴付き電卓",
            ("calculator", ProviderTextKind.Body) => "四則演算、履歴、キーボード入力、コピーに対応しています。",
            ("calendar", ProviderTextKind.Title) => "カレンダー",
            ("calendar", ProviderTextKind.Summary) => "Google カレンダー",
            ("calendar", ProviderTextKind.Body) => "月間予定の確認と予定の追加・編集・削除ができます。",
            ("today-focus", ProviderTextKind.Title) => "Today Focus",
            ("today-focus", ProviderTextKind.Summary) => "今日の予定に集中",
            ("today-focus", ProviderTextKind.Body) => "予定を選び、タイマーと今日の目的をまとめて開始します。",
            ("clipboard", ProviderTextKind.Title) => "クリップボード",
            ("assets", ProviderTextKind.Title) => "素材",
            ("assets", ProviderTextKind.Summary) => "ローカル素材ライブラリ",
            ("assets", ProviderTextKind.Body) => "画像・動画・PDF・ファイルを保存、分類、検索し、パネル内でプレビューします。",
            ("clipboard", ProviderTextKind.Summary) => "クリップボード履歴",
            ("clipboard", ProviderTextKind.Body) => "テキストと画像の履歴を確認し、お気に入り、全体プレビュー、コピー、個別削除を行えます。",
            ("sticky", ProviderTextKind.Title) => "付箋",
            ("sticky", ProviderTextKind.Summary) => "付箋ボード",
            ("sticky", ProviderTextKind.Body) => "付箋の作成、編集、色分け、並び替え、アーカイブができます。",
            ("timer", ProviderTextKind.Title) => "タイマー",
            ("timer", ProviderTextKind.Summary) => "タイマーとポモドーロ",
            ("timer", ProviderTextKind.Body) => "タイマーの同時実行、プリセット、休止、再開に対応しています。",
            _ => kind switch
            {
                ProviderTextKind.Summary => provider.Summary,
                ProviderTextKind.Body => provider.Body,
                _ => provider.Title
            }
        };
    }

    private enum ProviderTextKind
    {
        Title,
        Summary,
        Body
    }

    private sealed class BridgeAttachment : IDisposable
    {
        private readonly Action _dispose;
        private bool _disposed;

        public BridgeAttachment(Action dispose)
        {
            _dispose = dispose;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _dispose();
        }
    }
}
