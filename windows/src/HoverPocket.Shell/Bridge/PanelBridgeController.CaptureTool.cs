using System.Diagnostics;
using System.Text.Json;
using HoverPocket.Shell.Capture;
using HoverPocket.Shell.Configuration;

namespace HoverPocket.Shell.Bridge;

internal sealed partial class PanelBridgeController
{
    private void RegisterCaptureTool(
        Action<string, Func<JsonElement?, CancellationToken, Task<object?>>> register,
        BridgeSurface surface,
        Func<System.Windows.Window?>? owner)
    {
        if (surface == BridgeSurface.Panel)
        {
            register("capture.getState", (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<object?>(BuildCaptureToolState());
            });

            register("capture.start", (parameters, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var capture = RequireCaptureController();
                var kind = ReadRequiredString(parameters, "kind");
                if (kind is not ("screenshot" or "regionRecording" or "recording"))
                {
                    throw new ArgumentException("Unknown capture action.");
                }

                if (capture.Busy || capture.Recording)
                {
                    return Task.FromResult<object?>(new { started = false });
                }

                _ = kind switch
                {
                    "screenshot" => capture.ScreenshotAsync(),
                    "regionRecording" => capture.ToggleRegionRecordingAsync(),
                    _ => capture.ToggleRecordingAsync()
                };
                return Task.FromResult<object?>(new { started = true });
            });

            register("capture.openLastSaved", async (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var capture = RequireCaptureController();
                var last = capture.LastSaved ?? throw new InvalidOperationException("最後に保存した項目がありません。");
                if (!string.IsNullOrWhiteSpace(last.Path))
                {
                    if (!File.Exists(last.Path))
                    {
                        throw new InvalidOperationException("保存したファイルが見つかりません。");
                    }

                    using var process = Process.Start(new ProcessStartInfo(last.Path) { UseShellExecute = true });
                    return new { opened = true };
                }

                if (!string.IsNullOrWhiteSpace(last.AssetId))
                {
                    var copyPath = await AssetLibrary.CopyOutAsync(last.AssetId);
                    using var process = Process.Start(new ProcessStartInfo(copyPath) { UseShellExecute = true });
                    return new { opened = true };
                }

                throw new InvalidOperationException("最後に保存した項目を開けませんでした。");
            });

            register("capture.revealLastSaved", (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var capture = RequireCaptureController();
                var path = capture.LastSaved?.Path;
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    throw new InvalidOperationException("保存したファイルが見つかりません。");
                }

                using var process = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
                {
                    UseShellExecute = false
                });
                return Task.FromResult<object?>(new { opened = true });
            });

            register("capture.openFolder", (parameters, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                OpenCaptureFolder(ReadRequiredString(parameters, "kind"));
                return Task.FromResult<object?>(new { opened = true });
            });

            register("capture.retryPending", async (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var capture = RequireCaptureController();
                await capture.RetryAsync();
                return BuildCaptureToolState();
            });

            register("capture.openSettings", async (_, cancellationToken) =>
            {
                RequireCaptureController();
                var loaded = _readySettingsDispatchers.ToArray();
                if (loaded.Length == 0)
                {
                    _pendingSettingsCategory = "capture";
                }

                SettingsOpenRequested?.Invoke(this, EventArgs.Empty);
                foreach (var settings in loaded)
                {
                    await settings.PostEventAsync("settings.focusCategory", new { category = "capture" });
                }

                cancellationToken.ThrowIfCancellationRequested();
                return new { opened = true };
            });

            return;
        }

        if (surface == BridgeSurface.Settings)
        {
            register("capture.getSettings", (_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<object?>(BuildCaptureToolState());
            });

            register("capture.setDestination", (parameters, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var capture = RequireCaptureController();
                var mode = ReadRequiredString(parameters, "mode");
                if (mode is not (CaptureDestination.ModeLibrary or CaptureDestination.ModeFolder))
                {
                    throw new ArgumentException("保存先の指定が不正です。");
                }

                capture.SaveDestinationPreferences(prefs => prefs with { Destination = mode });
                return Task.FromResult<object?>(BuildCaptureToolState());
            });

            register("capture.chooseFolder", (parameters, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var capture = RequireCaptureController();
                var kind = ReadCaptureFolderKind(parameters);
                var english = CurrentSettings.Language == AppLanguage.English;
                var (currentFolder, _) = CaptureDestination.ResolveFolder(capture.Preferences, kind);
                var picker = new Microsoft.Win32.OpenFolderDialog
                {
                    Title = kind == CaptureDestination.KindScreenshot
                        ? (english ? "Choose screenshot folder" : "スクリーンショットの保存先フォルダー")
                        : (english ? "Choose recording folder" : "動画の保存先フォルダー"),
                    Multiselect = false
                };
                if (Directory.Exists(currentFolder))
                {
                    picker.InitialDirectory = currentFolder;
                }

                var ownerWindow = owner?.Invoke();
                var accepted = ownerWindow is not null ? picker.ShowDialog(ownerWindow) : picker.ShowDialog();
                if (accepted != true || string.IsNullOrWhiteSpace(picker.FolderName))
                {
                    return Task.FromResult<object?>(new { cancelled = true, state = BuildCaptureToolState() });
                }

                var selected = picker.FolderName.Trim();
                CaptureDestination.EnsureFolderWritable(selected);
                capture.SaveDestinationPreferences(prefs => kind == CaptureDestination.KindScreenshot
                    ? prefs with { ScreenshotFolder = selected }
                    : prefs with { RecordingFolder = selected });
                return Task.FromResult<object?>(new { cancelled = false, state = BuildCaptureToolState() });
            });

            register("capture.resetFolder", (parameters, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var capture = RequireCaptureController();
                var kind = ReadCaptureFolderKind(parameters);
                capture.SaveDestinationPreferences(prefs => kind == CaptureDestination.KindScreenshot
                    ? prefs with { ScreenshotFolder = null }
                    : prefs with { RecordingFolder = null });
                return Task.FromResult<object?>(BuildCaptureToolState());
            });

            register("capture.openFolder", (parameters, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                OpenCaptureFolder(ReadRequiredString(parameters, "kind"));
                return Task.FromResult<object?>(new { opened = true });
            });
        }
    }

    private CaptureController RequireCaptureController() =>
        _capture ?? throw new InvalidOperationException("撮影を利用できません。");

    private static string ReadCaptureFolderKind(JsonElement? parameters)
    {
        var kind = ReadRequiredString(parameters, "kind");
        if (kind is not (CaptureDestination.KindScreenshot or CaptureDestination.KindRecording))
        {
            throw new ArgumentException("保存先の種類が不正です。");
        }

        return kind;
    }

    private void OpenCaptureFolder(string kind)
    {
        var capture = RequireCaptureController();
        if (kind is not (CaptureDestination.KindScreenshot or CaptureDestination.KindRecording))
        {
            throw new ArgumentException("保存先の種類が不正です。");
        }

        var (folder, isDefault) = CaptureDestination.ResolveFolder(capture.Preferences, kind);
        if (!CaptureDestination.TryEnsureFolderAvailable(folder, isDefault))
        {
            throw new InvalidOperationException($"フォルダーが見つかりません（{folder}）。");
        }

        using var process = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
    }

    private object BuildCaptureToolState()
    {
        if (_capture is not { } capture)
        {
            return new
            {
                available = false,
                busy = false,
                recording = false,
                stopping = false,
                recordingSeconds = 0,
                status = CurrentSettings.Language == AppLanguage.English
                    ? "Capture is unavailable."
                    : "撮影を利用できません。",
                shortcuts = new
                {
                    screenshot = string.Empty,
                    recording = string.Empty,
                    regionRecording = (string?)null
                },
                destination = new
                {
                    mode = CaptureDestination.ModeLibrary,
                    screenshotFolder = CaptureDestination.DefaultScreenshotFolder(),
                    recordingFolder = CaptureDestination.DefaultRecordingFolder(),
                    screenshotIsDefault = true,
                    recordingIsDefault = true
                },
                lastSaved = (object?)null,
                pendingCount = 0
            };
        }

        var prefs = capture.Preferences;
        var (screenshotFolder, screenshotIsDefault) = CaptureDestination.ResolveFolder(prefs, CaptureDestination.KindScreenshot);
        var (recordingFolder, recordingIsDefault) = CaptureDestination.ResolveFolder(prefs, CaptureDestination.KindRecording);
        var last = capture.LastSaved;
        return new
        {
            available = true,
            busy = capture.Busy,
            recording = capture.Recording,
            stopping = capture.StoppingRecording,
            recordingSeconds = (int)Math.Floor(capture.RecordingDuration.TotalSeconds),
            status = capture.Status,
            shortcuts = new
            {
                screenshot = prefs.ScreenshotKey,
                recording = prefs.RecordingKey,
                regionRecording = capture.GetAdditionalShortcut("regionRecording")
            },
            destination = new
            {
                mode = CaptureDestination.NormalizeMode(prefs.Destination),
                screenshotFolder,
                recordingFolder,
                screenshotIsDefault,
                recordingIsDefault
            },
            lastSaved = last is null
                ? null
                : new
                {
                    kind = last.Kind,
                    name = last.Name,
                    destination = last.Destination,
                    path = last.Path,
                    assetId = last.AssetId,
                    savedAt = last.SavedAt.ToString("O")
                },
            pendingCount = capture.PendingCount
        };
    }
}
