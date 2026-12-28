using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HoverPocket.Assets;
using HoverPocket.Shell.Bridge;
using HoverPocket.Shell.Configuration;
using HoverPocket.Shell.Providers;
using HoverPocket.Shell.Providers.Assets;
using HoverPocket.Shell.Verification;

namespace HoverPocket.Shell.Capture;

internal sealed class CaptureDestinationVerifier
{
    private readonly List<string> _failures = [];

    public async Task<int> RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "HoverPocket", "CaptureDestinationVerify", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            VerifyProviderRegistration();
            VerifyRecordingFrameReuse();
            VerifyLegacyAndPersistence(root);
            VerifyDefaultFolderResolution();
            await VerifyFolderPendingImportAndDuplicatesAsync(root);
            await VerifyPartialPendingCleanupAsync(root);
            await VerifyMissingFolderPendingAndRetryAsync(root);
            await VerifyUnwritableFolderPendingAndRetryAsync(root);
            await VerifyControllerScreenshotPendingAndRetryAsync(root);
            if (Environment.GetEnvironmentVariable("HOVERPOCKET_CAPTURE_VIDEO_FIXTURE") is { Length: > 0 } fixture)
                await CaptureGalleryVerifier.RunAsync(root, fixture);
        }
        catch (Exception ex)
        {
            _failures.Add($"unexpected {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            try
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        if (_failures.Count == 0)
        {
            VerifyConsole.WriteLine("PASS capture-destination: registry, recording frame reuse, legacy JSON, window merge, defaults, folder move, duplicates, partial pending cleanup, missing-folder retry, screenshot pending retry, unwritable-folder retry, recent cards and preview access");
            return 0;
        }

        VerifyConsole.WriteLine($"FAIL capture-destination: {string.Join("; ", _failures)}");
        return 1;
    }

    private void VerifyRecordingFrameReuse()
    {
        var pool = new RecordingFramePool(16);
        var first = pool.Rent(); first.Hold(); first.Hold(); // Sent twice: the screen did not change.
        first.Release(); // A newer frame replaces it while the encoder still reads both samples.
        var second = pool.Rent();
        if (ReferenceEquals(first.Pixels, second.Pixels)) _failures.Add("recording frame reused while two samples still read it");
        first.Release();
        var third = pool.Rent();
        if (ReferenceEquals(first.Pixels, third.Pixels)) _failures.Add("recording frame reused while one sample still reads it");
        first.Release();
        var fourth = pool.Rent();
        if (!ReferenceEquals(first.Pixels, fourth.Pixels)) _failures.Add("recording frame not reused after its last sample");
        second.Release(); pool.Close(); third.Release(); // One buffer is spare when the recording ends, one comes back later.
        var afterClose = pool.Rent();
        if (ReferenceEquals(second.Pixels, afterClose.Pixels) || ReferenceEquals(third.Pixels, afterClose.Pixels)) _failures.Add("recording buffers kept after the recording ended");
        // A reused buffer holds an older frame, so scaling must overwrite every byte of it.
        var stale = Enumerable.Repeat((byte)0x7A, 16).ToArray();
        var source = Enumerable.Range(0, 64).Select(value => (byte)value).ToArray();
        var fresh = ScreenRecorder.ScalePixels(source, 4, new(1, 1, 2, 2), 2, 2);
        if (!ReferenceEquals(ScreenRecorder.ScalePixels(source, 4, new(1, 1, 2, 2), 2, 2, stale), stale) || !stale.SequenceEqual(fresh)) _failures.Add("scaling into a reused recording frame left old pixels");
    }

    private void VerifyProviderRegistration()
    {
        var registry = ProviderRegistry.CreateDefault();
        if (registry.Find("capture") is not { Title: "Capture", Icon: "camera" })
        {
            _failures.Add("provider registry: capture is missing or has unexpected metadata");
        }

        var existingIds = registry.ProviderIds
            .Where(id => !string.Equals(id, "capture", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var existingSettings = UserSettingsStore.CreateDefault(existingIds);
        var normalized = UserSettingsStore.Normalize(existingSettings, registry.ProviderIds);
        var captureIndex = normalized.ProviderOrder.FindIndex(
            id => string.Equals(id, "capture", StringComparison.OrdinalIgnoreCase));
        var lastExistingIndex = existingIds.Count > 0
            ? existingIds.Max(id => normalized.ProviderOrder.FindIndex(
                item => string.Equals(item, id, StringComparison.OrdinalIgnoreCase)))
            : -1;
        if (captureIndex < 0
            || captureIndex <= lastExistingIndex
            || !normalized.ProviderVisibility.TryGetValue("capture", out var visible)
            || !visible)
        {
            _failures.Add("settings normalize: capture was not appended after existing providers as visible");
        }
    }

    private void VerifyLegacyAndPersistence(string root)
    {
        var legacy = JsonSerializer.Deserialize<CapturePreferences>("{\"SystemAudio\":false}");
        if (legacy is null
            || legacy.SystemAudio
            || legacy.Destination != CaptureDestination.ModeLibrary
            || legacy.ScreenshotFolder is not null
            || legacy.RecordingFolder is not null
            || !legacy.OpenEditorAfterScreenshot
            || legacy.ScreenshotToastSeconds != 5)
        {
            _failures.Add("legacy JSON: unexpected defaults when destination fields are omitted");
        }

        var customScreenshots = Path.Combine(root, "custom-shots");
        var customRecordings = Path.Combine(root, "custom-videos");
        var original = new CapturePreferences(
            ScreenshotKey: "Ctrl+Alt+S",
            RecordingKey: "Ctrl+Alt+R",
            SystemAudio: false,
            Microphone: true,
            FolderId: "lib-folder-1",
            OpenEditorAfterScreenshot: false,
            ScreenshotToastSeconds: 8,
            Destination: CaptureDestination.ModeFolder,
            ScreenshotFolder: customScreenshots,
            RecordingFolder: customRecordings);

        var settingsPath = Path.Combine(root, "capture-settings.json");
        File.WriteAllText(settingsPath, JsonSerializer.Serialize(original));
        var reloaded = CaptureDestination.NormalizePreferences(
            JsonSerializer.Deserialize<CapturePreferences>(File.ReadAllText(settingsPath)) ?? new());

        if (reloaded.Destination != CaptureDestination.ModeFolder
            || reloaded.ScreenshotFolder != customScreenshots
            || reloaded.RecordingFolder != customRecordings
            || reloaded.OpenEditorAfterScreenshot
            || reloaded.ScreenshotToastSeconds != 8)
        {
            _failures.Add("persistence: destination fields did not round-trip");
        }

        var merged = CaptureWindow.ApplyWindowFields(
            reloaded,
            "Ctrl+Alt+F21",
            "Ctrl+Alt+F22",
            systemAudio: true,
            microphone: false,
            folderId: "lib-folder-2",
            screenshotToastSeconds: 12);

        if (merged.Destination != CaptureDestination.ModeFolder
            || merged.ScreenshotFolder != customScreenshots
            || merged.RecordingFolder != customRecordings
            || merged.OpenEditorAfterScreenshot
            || merged.ScreenshotKey != "Ctrl+Alt+F21"
            || merged.RecordingKey != "Ctrl+Alt+F22"
            || !merged.SystemAudio
            || merged.Microphone
            || merged.FolderId != "lib-folder-2"
            || merged.ScreenshotToastSeconds != 12)
        {
            _failures.Add("window merge: CaptureWindow.ApplyWindowFields did not preserve destination or editor fields");
        }
    }

    private void VerifyDefaultFolderResolution()
    {
        var defaultShots = CaptureDestination.DefaultScreenshotFolder();
        var defaultRecs = CaptureDestination.DefaultRecordingFolder();
        if (!string.Equals(Path.GetFileName(defaultShots), "Screenshots", StringComparison.OrdinalIgnoreCase))
        {
            _failures.Add($"default screenshot folder did not end with Screenshots: {defaultShots}");
        }

        if (!string.Equals(Path.GetFileName(defaultRecs), "Captures", StringComparison.OrdinalIgnoreCase))
        {
            _failures.Add($"default recording folder did not end with Captures: {defaultRecs}");
        }

        var defaults = new CapturePreferences(Destination: CaptureDestination.ModeFolder);
        var resolvedShot = CaptureDestination.ResolveFolder(defaults, CaptureDestination.KindScreenshot);
        var resolvedRec = CaptureDestination.ResolveFolder(defaults, CaptureDestination.KindRecording);
        if (!resolvedShot.IsDefault || resolvedShot.Folder != defaultShots
            || !resolvedRec.IsDefault || resolvedRec.Folder != defaultRecs)
        {
            _failures.Add("default folder resolution returned unexpected path or flag");
        }

        var customPrefs = defaults with { ScreenshotFolder = @"C:\CustomShots", RecordingFolder = @"C:\CustomRecs" };
        var customShot = CaptureDestination.ResolveFolder(customPrefs, CaptureDestination.KindScreenshot);
        var customRec = CaptureDestination.ResolveFolder(customPrefs, CaptureDestination.KindRecording);
        if (customShot.IsDefault || customShot.Folder != @"C:\CustomShots"
            || customRec.IsDefault || customRec.Folder != @"C:\CustomRecs")
        {
            _failures.Add("custom folder resolution returned unexpected path or flag");
        }
    }

    private async Task VerifyControllerScreenshotPendingAndRetryAsync(string root)
    {
        var settingsRoot = Path.Combine(root, "controller-settings");
        Directory.CreateDirectory(settingsRoot);
        var missingShotDir = Path.Combine(root, "controller-missing-shots");
        var prefs = new CapturePreferences(
            ScreenshotKey: "Ctrl+Alt+F21",
            RecordingKey: "Ctrl+Alt+F22",
            ScreenshotToastSeconds: 0,
            Destination: CaptureDestination.ModeFolder,
            ScreenshotFolder: missingShotDir);
        File.WriteAllText(Path.Combine(settingsRoot, "capture-settings.json"), JsonSerializer.Serialize(prefs));

        using var store = new AssetStore(Path.Combine(root, "controller-lib"), AssetRecycle.MoveAsync);
        await store.Ready;
        using var controller = new CaptureController(
            store,
            settingsRoot,
            () => Task.CompletedTask,
            () => { },
            () => { });

        var screenshotErrors = new List<string>();
        controller.ScreenshotError += screenshotErrors.Add;

        var pixels = new byte[16 * 16 * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 200;
            pixels[i + 1] = 180;
            pixels[i + 2] = 160;
            pixels[i + 3] = 255;
        }
        var bitmap = BitmapSource.Create(16, 16, 96, 96, PixelFormats.Bgra32, null, pixels, 16 * 4);
        bitmap.Freeze();

        await controller.ScreenshotAsync(() => Task.FromResult<BitmapSource?>(bitmap));
        if (controller.PendingCount != 1
            || !controller.Status.StartsWith("スクリーンショットを保存待ちに残しました。", StringComparison.Ordinal)
            || screenshotErrors.Count != 1
            || !screenshotErrors[0].StartsWith("スクリーンショットを保存待ちに残しました。", StringComparison.Ordinal)
            || Directory.Exists(missingShotDir))
        {
            _failures.Add($"controller screenshot pending: pending={controller.PendingCount}, errors={screenshotErrors.Count}, status={controller.Status}");
        }

        Directory.CreateDirectory(missingShotDir);
        await controller.RetryAsync();
        var movedFiles = Directory.GetFiles(missingShotDir, "*.png");
        if (movedFiles.Length != 1 || controller.PendingCount != 0)
        {
            _failures.Add($"controller screenshot retry: moved={movedFiles.Length}, pending={controller.PendingCount}, status={controller.Status}");
            return;
        }

        var gallery = new CaptureGallery(store, () => controller.Preferences);
        var bridge = new BridgeDispatcher();
        gallery.Attach(bridge, () => { });
        async Task<JsonElement> Call(string method, object parameters)
        {
            var raw = JsonSerializer.Serialize(new { id = "probe", method, @params = parameters });
            return JsonSerializer.Deserialize<JsonElement>((await bridge.ProcessRawMessageAsync(raw))!);
        }
        File.WriteAllText(Path.Combine(missingShotDir, "スクリーンショット unrelated.png"), "ignore");
        var cards = (await Call("capture.recent", new { kind = "screenshot" })).GetProperty("result");
        if (cards.GetArrayLength() != 1 || cards.GetRawText().Contains("controller-missing-shots"))
            throw new InvalidOperationException("Unexpected files or full paths in recent captures");
        var id = cards[0].GetProperty("id").GetString();
        if ((await Call("capture.preview", new { id = movedFiles[0] })).GetProperty("error").ValueKind != JsonValueKind.Object)
            _failures.Add("gallery: arbitrary path accepted");
        await Call("capture.preview", new { id });
        if (gallery.Selection?.ResolvePath() != movedFiles[0]) _failures.Add("gallery: retried capture cannot be opened");
        await Call("capture.closeRecent", new { });
        if (gallery.Selection is not null || (await Call("capture.preview", new { id })).GetProperty("error").ValueKind != JsonValueKind.Object)
            _failures.Add("gallery: old ID still active after close");
    }

    private async Task VerifyPartialPendingCleanupAsync(string root)
    {
        using var store = new AssetStore(Path.Combine(root, "lib-partial"), DeleteStageDirectoryAsync);
        await store.Ready;
        var files = new CaptureFiles(store, DeleteStageDirectoryAsync);
        var targetDir = Path.Combine(root, "dest-partial");
        Directory.CreateDirectory(targetDir);

        var target = new CaptureTarget(
            CaptureDestination.ModeFolder,
            null,
            targetDir,
            IsDefaultFolder: false,
            CaptureDestination.KindScreenshot);

        // (a) complete.json lists 2 files, but only 1 remains in staging (first already moved).
        var stagePartial = files.CreateStage();
        var secondBytes = new byte[] { 11, 22, 33, 44 };
        var existingFile = Path.Combine(stagePartial, "shot 元画像.png");
        await File.WriteAllBytesAsync(existingFile, secondBytes);
        CaptureFiles.MarkCompleteForTarget(
            stagePartial,
            [Path.Combine(stagePartial, "shot.png"), existingFile],
            target);

        var partialOutcome = await files.CompleteStageAsync(stagePartial);
        var movedSecond = Path.Combine(targetDir, "shot 元画像.png");
        if (partialOutcome.Items.Length != 1
            || !File.Exists(movedSecond)
            || !(await File.ReadAllBytesAsync(movedSecond)).SequenceEqual(secondBytes)
            || Directory.Exists(stagePartial)
            || files.CountPending() != 0)
        {
            _failures.Add("partial pending cleanup (1 of 2): remaining file did not move or stage was not cleaned");
        }

        // (b) complete.json lists 2 files, and neither remains in staging.
        var stageEmpty = files.CreateStage();
        CaptureFiles.MarkCompleteForTarget(
            stageEmpty,
            [Path.Combine(stageEmpty, "done1.png"), Path.Combine(stageEmpty, "done2.png")],
            target);

        var emptyOutcome = await files.CompleteStageAsync(stageEmpty);
        if (emptyOutcome.Items.Length != 0
            || Directory.Exists(stageEmpty)
            || files.CountPending() != 0)
        {
            _failures.Add("partial pending cleanup (0 of 2): empty stage threw or was not cleaned");
        }
    }

    private async Task VerifyFolderPendingImportAndDuplicatesAsync(string root)
    {
        using var store = new AssetStore(Path.Combine(root, "lib-dup"), DeleteStageDirectoryAsync);
        await store.Ready;
        var files = new CaptureFiles(store, DeleteStageDirectoryAsync);
        var targetDir = Path.Combine(root, "dest-shots");
        Directory.CreateDirectory(targetDir);

        var target = new CaptureTarget(
            CaptureDestination.ModeFolder,
            null,
            targetDir,
            IsDefaultFolder: false,
            CaptureDestination.KindScreenshot);

        var firstBytes = new byte[] { 10, 20, 30, 40 };
        var stage1 = files.CreateStage();
        var file1 = Path.Combine(stage1, "shot.png");
        await File.WriteAllBytesAsync(file1, firstBytes);
        CaptureFiles.MarkCompleteForTarget(stage1, [file1], target);
        if (files.CountPending() != 1)
        {
            _failures.Add("pending count did not report 1 before folder import");
        }

        var outcome1 = await files.CompleteStageAsync(stage1);
        var dest1 = Path.Combine(targetDir, "shot.png");
        if (outcome1.Destination != CaptureDestination.ModeFolder
            || !File.Exists(dest1)
            || !(await File.ReadAllBytesAsync(dest1)).SequenceEqual(firstBytes)
            || Directory.Exists(stage1)
            || files.CountPending() != 0)
        {
            _failures.Add("folder import did not move file or clean stage");
        }

        var secondBytes = new byte[] { 50, 60, 70, 80 };
        var stage2 = files.CreateStage();
        var file2 = Path.Combine(stage2, "shot.png");
        await File.WriteAllBytesAsync(file2, secondBytes);
        CaptureFiles.MarkCompleteForTarget(stage2, [file2], target);
        _ = await files.CompleteStageAsync(stage2);

        var dest2 = Path.Combine(targetDir, "shot (2).png");
        if (!File.Exists(dest2)
            || !(await File.ReadAllBytesAsync(dest1)).SequenceEqual(firstBytes)
            || !(await File.ReadAllBytesAsync(dest2)).SequenceEqual(secondBytes)
            || Directory.Exists(stage2))
        {
            _failures.Add("duplicate filename overwrote original or failed to append (2)");
        }

        var thirdBytes = new byte[] { 90, 91, 92 };
        var stage3 = files.CreateStage();
        var file3 = Path.Combine(stage3, "shot.png");
        await File.WriteAllBytesAsync(file3, thirdBytes);
        CaptureFiles.MarkCompleteForTarget(stage3, [file3], target);
        _ = await files.CompleteStageAsync(stage3);

        var dest3 = Path.Combine(targetDir, "shot (3).png");
        if (!File.Exists(dest3) || !(await File.ReadAllBytesAsync(dest3)).SequenceEqual(thirdBytes))
        {
            _failures.Add("duplicate filename failed to append (3)");
        }

        var libraryPage = await store.QueryAsync(new());
        if (libraryPage.Total != 0)
        {
            _failures.Add("folder-destined captures leaked into the asset library");
        }
    }

    private async Task VerifyMissingFolderPendingAndRetryAsync(string root)
    {
        using var store = new AssetStore(Path.Combine(root, "lib-missing"), DeleteStageDirectoryAsync);
        await store.Ready;
        var files = new CaptureFiles(store, DeleteStageDirectoryAsync);
        var missingDir = Path.Combine(root, "does-not-exist");
        var fallbackDir = Path.Combine(root, "fallback-dest");
        Directory.CreateDirectory(fallbackDir);

        var missingTarget = new CaptureTarget(
            CaptureDestination.ModeFolder,
            null,
            missingDir,
            IsDefaultFolder: false,
            CaptureDestination.KindScreenshot);

        var bytes = new byte[] { 1, 2, 3, 4, 5 };
        var stage = files.CreateStage();
        var stagedFile = Path.Combine(stage, "pending.png");
        await File.WriteAllBytesAsync(stagedFile, bytes);
        CaptureFiles.MarkCompleteForTarget(stage, [stagedFile], missingTarget);

        var threw = false;
        try
        {
            _ = await files.CompleteStageAsync(stage);
        }
        catch (IOException)
        {
            threw = true;
        }

        if (!threw
            || Directory.Exists(missingDir)
            || !Directory.Exists(stage)
            || !File.Exists(stagedFile)
            || files.CountPending() != 1)
        {
            _failures.Add("missing destination folder did not fail safely or lost staged file");
        }

        var stillMissingPrefs = new CapturePreferences(
            Destination: CaptureDestination.ModeFolder,
            ScreenshotFolder: missingDir);
        var failedRetry = await files.RetryPendingAsync(kind => CaptureTarget.FromPreferences(stillMissingPrefs, kind));
        if (failedRetry.Saved != 0 || failedRetry.Failed != 1 || !File.Exists(stagedFile))
        {
            _failures.Add("retry with still-missing folder did not preserve pending capture");
        }

        var fallbackPrefs = new CapturePreferences(
            Destination: CaptureDestination.ModeFolder,
            ScreenshotFolder: fallbackDir);
        var succeededRetry = await files.RetryPendingAsync(kind => CaptureTarget.FromPreferences(fallbackPrefs, kind));
        var movedPath = Path.Combine(fallbackDir, "pending.png");
        if (succeededRetry.Saved != 1
            || succeededRetry.Failed != 0
            || !File.Exists(movedPath)
            || !(await File.ReadAllBytesAsync(movedPath)).SequenceEqual(bytes)
            || Directory.Exists(stage)
            || files.CountPending() != 0)
        {
            _failures.Add("retry with updated existing folder did not move staged file or clean stage");
        }

        var libraryPage = await store.QueryAsync(new());
        if (libraryPage.Total != 0)
        {
            _failures.Add("missing-folder retry silently fell back to the asset library");
        }
    }

    private async Task VerifyUnwritableFolderPendingAndRetryAsync(string root)
    {
        using var store = new AssetStore(Path.Combine(root, "lib-unwritable"), DeleteStageDirectoryAsync);
        await store.Ready;
        var files = new CaptureFiles(store, DeleteStageDirectoryAsync);
        var lockedDir = Path.Combine(root, "locked-dest");
        var newDir = Path.Combine(root, "new-dest");
        Directory.CreateDirectory(lockedDir);
        Directory.CreateDirectory(newDir);

        FileSystemAccessRule? denyRule = null;
        var lockedInfo = new DirectoryInfo(lockedDir);
        try
        {
            var user = WindowsIdentity.GetCurrent().User
                ?? throw new InvalidOperationException("current user SID is unavailable");
            denyRule = new FileSystemAccessRule(
                user,
                FileSystemRights.CreateFiles,
                InheritanceFlags.None,
                PropagationFlags.None,
                AccessControlType.Deny);
            var security = lockedInfo.GetAccessControl();
            security.AddAccessRule(denyRule);
            lockedInfo.SetAccessControl(security);
        }
        catch (Exception ex)
        {
            _failures.Add($"unwritable folder: failed to apply deny ACL ({ex.GetType().Name}: {ex.Message})");
            return;
        }

        try
        {
            var lockedTarget = new CaptureTarget(
                CaptureDestination.ModeFolder,
                null,
                lockedDir,
                IsDefaultFolder: false,
                CaptureDestination.KindScreenshot);

            var bytes = new byte[] { 21, 22, 23, 24, 25 };
            var stage = files.CreateStage();
            var stagedFile = Path.Combine(stage, "locked.png");
            await File.WriteAllBytesAsync(stagedFile, bytes);
            CaptureFiles.MarkCompleteForTarget(stage, [stagedFile], lockedTarget);

            IOException? writeError = null;
            try
            {
                _ = await files.CompleteStageAsync(stage);
            }
            catch (IOException ex)
            {
                writeError = ex;
            }

            if (writeError is null
                || !writeError.Message.Contains("書き込めません", StringComparison.Ordinal)
                || !Directory.Exists(stage)
                || !File.Exists(stagedFile)
                || Directory.GetFiles(lockedDir).Length != 0
                || files.CountPending() != 1)
            {
                _failures.Add($"unwritable folder: initial folder move did not fail safely ({writeError?.Message ?? "no exception"})");
            }

            var lockedPrefs = new CapturePreferences(
                Destination: CaptureDestination.ModeFolder,
                ScreenshotFolder: lockedDir);
            var lockedRetry = await files.RetryPendingAsync(kind => CaptureTarget.FromPreferences(lockedPrefs, kind));
            if (lockedRetry.Saved != 0 || lockedRetry.Failed != 1 || !File.Exists(stagedFile))
            {
                _failures.Add($"unwritable folder: retry with same unwritable folder did not preserve pending capture (saved={lockedRetry.Saved}, failed={lockedRetry.Failed})");
            }

            var newPrefs = new CapturePreferences(
                Destination: CaptureDestination.ModeFolder,
                ScreenshotFolder: newDir);
            var fallbackRetry = await files.RetryPendingAsync(kind => CaptureTarget.FromPreferences(newPrefs, kind));
            var movedPath = Path.Combine(newDir, "locked.png");
            var libraryPage = await store.QueryAsync(new());
            if (fallbackRetry.Saved != 1
                || fallbackRetry.Failed != 0
                || !File.Exists(movedPath)
                || !(await File.ReadAllBytesAsync(movedPath)).SequenceEqual(bytes)
                || Directory.Exists(stage)
                || files.CountPending() != 0
                || libraryPage.Total != 0)
            {
                _failures.Add($"unwritable folder: retry with new folder did not move file cleanly (saved={fallbackRetry.Saved}, failed={fallbackRetry.Failed}, library={libraryPage.Total})");
            }
        }
        finally
        {
            if (denyRule is not null)
            {
                try
                {
                    var security = lockedInfo.GetAccessControl();
                    security.RemoveAccessRule(denyRule);
                    lockedInfo.SetAccessControl(security);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PrivilegeNotHeldException)
                {
                }
            }
        }
    }

    private static Task<bool> DeleteStageDirectoryAsync(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }

            return Task.FromResult(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Task.FromResult(false);
        }
    }
}
