using System.Windows;
using HoverPocket.Shell.Capabilities;
using HoverPocket.Shell.Configuration;
using HoverPocket.Shell.Providers;
using HoverPocket.Shell.Providers.Calculator;
using HoverPocket.Shell.Providers.Calendar;
using HoverPocket.Shell.Providers.Clipboard;
using HoverPocket.Shell.Providers.Controls;
using HoverPocket.Shell.Providers.Sticky;
using HoverPocket.Shell.Providers.Timer;
using HoverPocket.Shell.PocketApps;
using HoverPocket.Shell.Services;
using HoverPocket.Shell.Settings;
using HoverPocket.Shell.Verification;
using HoverPocket.Shell.Voice;
using HoverPocket.Shell.Windows;

namespace HoverPocket.Shell;

public partial class App : System.Windows.Application
{
    private SingleInstanceGate? _singleInstanceGate;
    private HoverShellController? _shellController;
    private TrayIconService? _trayIconService;
    private Capture.CaptureController? _captureController;
    private UpdaterService? _updaterService;
    private StartupOptions? _startupOptions;
    private HoverPocketApplicationData? _applicationData;
    private IOpenAIRealtimeCredentialStore? _openAIRealtimeCredentialStore;
    private GoogleOAuthCredentialStore? _googleOAuthCredentialStore;
    private VoiceE2EReceiptStore? _voiceE2EReceiptStore;

    internal void ConfigureStartup(
        StartupOptions options,
        HoverPocketApplicationData applicationData)
    {
        _startupOptions = options;
        _applicationData = applicationData;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        var options = _startupOptions ?? StartupOptions.Parse(e.Args);
        var applicationData = _applicationData ?? HoverPocketApplicationData.Resolve(options);
        base.OnStartup(e);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (options.VerifyUiModel)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new UiModelVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifySettings)
        {
            VerifyConsole.AttachParent();
            _ = RunSettingsVerificationAsync();
            return;
        }

        if (options.VerifyAiLane)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new LegacyAiLaneVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifyVoice)
        {
            VerifyConsole.AttachParent();
            if (Environment.GetEnvironmentVariable("HOVERPOCKET_CHAT_VERIFY_ONLY") == "1"
                || Environment.GetEnvironmentVariable("HOVERPOCKET_CHAT_LIVE_VERIFY_ONLY") == "1")
            {
                _ = RunChatVerificationAsync();
                return;
            }
            var foundationResult = new VoiceFoundationVerifier().Run();
            var realtimeResult = new OpenAIRealtimeVoiceVerifier().Run();
            var nativeResult = VoiceNativeVerifier.Run();
            var routeCheckResult = CodexRouteCheckCleanupVerifier.Run();
            Environment.ExitCode = foundationResult == 0 && realtimeResult == 0 && nativeResult == 0
                && routeCheckResult == 0 ? 0 : 1;
            Shutdown();
            return;
        }

        if (options.VerifyVoiceE2EIsolation)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new VoiceE2EIsolationVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifySticky)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new StickyVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifyPcMonitor)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new Providers.PcMonitor.PcMonitorVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifyCaptureDestination)
        {
            VerifyConsole.AttachParent();
            _ = RunCaptureDestinationVerificationAsync();
            return;
        }

        if (options.VerifyClipboard)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new ClipboardVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifyContrastHardware)
        {
            VerifyConsole.AttachParent();
            _ = RunContrastHardwareVerificationAsync();
            return;
        }

        if (options.VerifyControls)
        {
            VerifyConsole.AttachParent();
            _ = RunControlsVerificationAsync(options);
            return;
        }

        if (options.VerifyWeather)
        {
            VerifyConsole.AttachParent();
            _ = RunWeatherVerificationAsync();
            return;
        }

        if (options.AiUsageVerifyMode is { } aiUsageMode)
        {
            VerifyConsole.AttachParent();
            _ = RunAiUsageVerificationAsync(aiUsageMode == "live");
            return;
        }

        if (options.VerifyCalc || options.VerifyTimer || options.VerifyCalendar)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = options.VerifyCalc
                ? new CalculatorVerifier().Run()
                : options.VerifyTimer
                    ? new TimerVerifier().Run()
                    : new CalendarVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifyCalendarLive)
        {
            VerifyConsole.AttachParent();
            _ = RunCalendarLiveVerificationAsync();
            return;
        }

        if (options.VerifyCapabilities)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new CapabilityVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifyPocketSurface)
        {
            VerifyConsole.AttachParent();
            var surfaceResult = new PocketSurfaceVerifier().Run();
            var packageResult = new PocketAppPackageVerifier().Run();
            var activationResult = PocketAppRuntimeActivationVerifier.Verify();
            Environment.ExitCode = surfaceResult == 0 && packageResult == 0 && activationResult == 0 ? 0 : 1;
            Shutdown();
            return;
        }

        if (options.VerifyBroker)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new CapabilityBrokerVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifyUpdater)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new UpdaterVerifier().Run();
            Shutdown();
            return;
        }

        if (options.VerifyReleaseConfig)
        {
            VerifyConsole.AttachParent();
            Environment.ExitCode = new ReleaseConfigVerifier().Run();
            Shutdown();
            return;
        }

        var singleInstanceNames = applicationData.IsIsolatedVoiceE2E
            ? SingleInstanceNames.VoiceE2E
            : options.IsVerify
                ? SingleInstanceNames.Verification
                : SingleInstanceNames.Production;
        if (!SingleInstanceGate.TryAcquire(singleInstanceNames, out var singleInstanceGate))
        {
            Environment.ExitCode = 0;
            Shutdown();
            return;
        }

        ArgumentNullException.ThrowIfNull(singleInstanceGate);
        _singleInstanceGate = singleInstanceGate;
        var providerRegistry = ProviderRegistry.CreateDefault();
        var effectiveApplicationData = options.VerifyShell || options.VerifyDisplay || options.VerifyUi
            ? HoverPocketApplicationData.CreateTemporaryVerifier("Shell")
            : applicationData;
        _applicationData = effectiveApplicationData;
        var settingsStore = new UserSettingsStore(effectiveApplicationData.RootDirectory);
        EnsureVoiceE2EDefaults(settingsStore, providerRegistry, effectiveApplicationData);
        var isolatedVoiceE2EDefaults = effectiveApplicationData.IsIsolatedVoiceE2E
            ? effectiveApplicationData.CreateVoiceE2EDefaultSettings(providerRegistry.ProviderIds)
            : null;
        var updaterService = new UpdaterService();
        _updaterService = updaterService;
        _openAIRealtimeCredentialStore = OpenAIRealtimeCredentialStoreFactory.Create(
            effectiveApplicationData);
        _googleOAuthCredentialStore = new GoogleOAuthCredentialStore(
            effectiveApplicationData.GoogleOAuthCredentialTarget);
        _voiceE2EReceiptStore = effectiveApplicationData.IsIsolatedVoiceE2E
            ? new VoiceE2EReceiptStore(effectiveApplicationData.VoiceE2EReceiptPath)
            : null;
        var calendarStore = new CalendarStore(new GoogleOAuthService(_googleOAuthCredentialStore));
        IStartupRegistrationService startupRegistration = effectiveApplicationData.ExternalIntegrationsEnabled
            ? new RunKeyStartupRegistrationService()
            : new InMemoryStartupRegistrationService();
        var enablePanelWebView = !options.VerifyShell && !options.VerifyDisplay;
        var shellController = new HoverShellController(
            Dispatcher,
            options.Settings,
            providerRegistry,
            effectiveApplicationData,
            settingsStore,
            enablePanelWebView,
            options.EnableDevTools,
            updaterService,
            _openAIRealtimeCredentialStore,
            calendarStore,
            startupRegistration,
            _voiceE2EReceiptStore,
            isolatedVoiceE2EDefaults);
        _shellController = shellController;
        singleInstanceGate.ShowPanelRequested += (_, _) =>
            Dispatcher.BeginInvoke(shellController.ShowPanelFromUser);
        singleInstanceGate.StopRequested += (_, _) =>
            Dispatcher.BeginInvoke(new Action(Shutdown));
        shellController.Start();
        AppDiagnostics.Record("shell.ready");

        if (options.VerifyShell || options.VerifyDisplay || options.VerifyUi)
        {
            VerifyConsole.AttachParent();
            _ = options.VerifyDisplay
                ? RunDisplayVerificationAsync()
                : options.VerifyUi
                    ? RunUiVerificationAsync()
                    : RunShellVerificationAsync();
            return;
        }

        if (effectiveApplicationData.ExternalIntegrationsEnabled)
        {
            _captureController = new Capture.CaptureController(shellController.PanelBridgeController.AssetLibrary, effectiveApplicationData.RootDirectory,
                shellController.HideForCaptureAsync, shellController.RestoreAfterCapture, shellController.OpenAssetLibraryFromUser);
            shellController.PanelBridgeController.AssetCaptureRequested = _captureController.FromLibraryAsync;
            shellController.PanelBridgeController.VoiceCapture = _captureController;
            _captureController.ShortcutInvoked += shellController.RunShortcut;
            try
            {
                var conflicts = _captureController.ApplyShortcutsAtStartup(shellController.PanelBridgeController.CurrentSettings.Shortcuts);
                if (conflicts.Count > 0) Services.AppDiagnostics.Record("shortcuts.registration.partial", detail: $"conflicts={conflicts.Count}");
            }
            catch (ArgumentException ex) { Services.AppDiagnostics.Record("shortcuts.registration.failed", ex); }
            // Only an installed app repairs auto-start; a development build without an installation would
            // otherwise register its own bin folder on every launch.
            if (RunKeyStartupRegistrationService.InstalledLauncherPath() is not null)
                shellController.PanelBridgeController.RepairStartupRegistration();
            shellController.PanelBridgeController.VoiceLibraryRequested = shellController.OpenAssetLibraryForVoiceAsync;
            updaterService.BeforeRestart = _captureController.StopRecordingAsync;
            _trayIconService = new TrayIconService(shellController, updaterService, _captureController);
            if (shellController.PanelBridgeController.CurrentSettings.AutoCheckForUpdates)
            {
                _ = updaterService.CheckOnStartupAsync();
            }
        }
    }

    private async Task RunChatVerificationAsync()
    {
        Environment.ExitCode = Environment.GetEnvironmentVariable("HOVERPOCKET_CHAT_LIVE_VERIFY_ONLY") == "1"
            ? await CodexChatLiveVerifier.RunAsync() : await CodexChatVerifier.RunAsync();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppDiagnostics.Record("application.exit");
        _trayIconService?.Dispose();
        _captureController?.Dispose();
        _shellController?.Dispose();
        CleanupVoiceE2ECredentials();
        _singleInstanceGate?.Dispose();
        base.OnExit(e);
    }

    private static void EnsureVoiceE2EDefaults(
        UserSettingsStore settingsStore,
        ProviderRegistry providerRegistry,
        HoverPocketApplicationData applicationData)
    {
        if (!applicationData.IsIsolatedVoiceE2E || File.Exists(settingsStore.SettingsPath))
        {
            return;
        }
        settingsStore.Save(
            applicationData.CreateVoiceE2EDefaultSettings(providerRegistry.ProviderIds));
    }

    private void CleanupVoiceE2ECredentials()
    {
        if (_applicationData?.IsIsolatedVoiceE2E != true)
        {
            return;
        }
        var credentialCurrent = true;
        var googleCredentialCurrent = true;
        try
        {
            _openAIRealtimeCredentialStore?.Delete();
            _googleOAuthCredentialStore?.Delete();
            credentialCurrent = _openAIRealtimeCredentialStore?.HasCredential() == true;
            googleCredentialCurrent = _googleOAuthCredentialStore?.Load() is not null;
        }
        catch (InvalidOperationException)
        {
        }
        _voiceE2EReceiptStore?.RecordShutdown(credentialCurrent);
        if (credentialCurrent || googleCredentialCurrent)
        {
            Environment.ExitCode = 1;
        }
    }

    private async Task RunControlsVerificationAsync(StartupOptions options)
    {
        try
        {
            Environment.ExitCode = await new ControlsVerifier(
                options.ChangeBrightnessForVerify,
                options.TogglePlaybackForVerify,
                options.VerifyLivePreview,
                options.VerifyLivePreviewFallback).RunAsync();
        }
        catch (Exception exception)
        {
            Environment.ExitCode = 1;
            try
            {
                VerifyConsole.WriteLine($"controls_verify_failed={exception.GetType().Name}");
            }
            catch
            {
            }
        }
        finally
        {
            Shutdown();
        }
    }

    private async Task RunContrastHardwareVerificationAsync()
    {
        try
        {
            Environment.ExitCode = await ControlsVerifier.RunContrastHardwareAsync();
        }
        catch (Exception exception)
        {
            VerifyConsole.WriteLine($"contrast_hardware_failed={exception.GetType().Name}");
            Environment.ExitCode = 1;
        }
        finally
        {
            Shutdown();
        }
    }

    private async Task RunAiUsageVerificationAsync(bool live)
    {
        Environment.ExitCode = live
            ? await Providers.AiUsage.AiUsageVerifier.RunLiveAsync(VerifyConsole.WriteLine)
            : await new Providers.AiUsage.AiUsageVerifier().RunAsync(VerifyConsole.WriteLine);
        Shutdown();
    }

    private async Task RunWeatherVerificationAsync()
    {
        Environment.ExitCode = await Providers.Weather.WeatherVerifier.RunAsync(VerifyConsole.WriteLine);
        Shutdown();
    }

    private async Task RunCaptureDestinationVerificationAsync()
    {
        Environment.ExitCode = await new Capture.CaptureDestinationVerifier().RunAsync();
        Shutdown();
    }

    private async Task RunShellVerificationAsync()
    {
        if (_shellController is null)
        {
            Environment.ExitCode = 1;
            Shutdown();
            return;
        }

        var verifier = new ShellVerifier(_shellController);
        try { Environment.ExitCode = await verifier.RunAsync(); }
        catch (Exception exception)
        {
            VerifyConsole.WriteLine($"FAIL shell: {exception}");
            Environment.ExitCode = 1;
        }
        Shutdown();
    }

    private async Task RunSettingsVerificationAsync()
    {
        Environment.ExitCode = await new SettingsVerifier().RunAsync();
        Shutdown();
    }

    private async Task RunCalendarLiveVerificationAsync()
    {
        Environment.ExitCode = await new CalendarLiveVerifier().RunAsync();
        Shutdown();
    }

    private async Task RunDisplayVerificationAsync()
    {
        if (_shellController is null)
        {
            Environment.ExitCode = 1;
            Shutdown();
            return;
        }

        var verifier = new DisplayVerifier(_shellController);
        Environment.ExitCode = await verifier.RunAsync();
        Shutdown();
    }

    private async Task RunUiVerificationAsync()
    {
        if (_shellController is null)
        {
            Environment.ExitCode = 1;
            Shutdown();
            return;
        }

        var verifier = new UiVerifier(_shellController);
        Environment.ExitCode = await verifier.RunAsync();
        Shutdown();
    }
}
