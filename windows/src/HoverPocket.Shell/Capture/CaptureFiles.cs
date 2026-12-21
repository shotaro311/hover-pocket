using System.Text.Json;
using System.Windows.Media.Imaging;
using HoverPocket.Assets;
using HoverPocket.Shell.Providers.Assets;

namespace HoverPocket.Shell.Capture;

internal sealed record CapturePending(
    string[] Files,
    string? FolderId,
    string? Destination = null,
    string? TargetFolder = null,
    string? MediaKind = null,
    bool IsDefaultFolder = false);
internal sealed record CaptureCompletedFile(string Name, string? AssetId, string? FilePath);
internal sealed record CaptureImportOutcome(string Destination, string? TargetFolder, CaptureCompletedFile[] Items);
internal sealed record CaptureRetryResult(int Saved, int Failed, string? Error);
internal sealed class CaptureFiles(AssetStore store, Func<string, Task<bool>>? recycleStage = null)
{
    private readonly Func<string, Task<bool>> _recycleStage = recycleStage ?? AssetRecycle.MoveAsync;

    public string CreateStage()
    {
        var directory = Path.Combine(store.Root, "staging", "capture-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        if (new DriveInfo(Path.GetPathRoot(directory)!).AvailableFreeSpace < CaptureDestination.MinimumFreeBytes) throw new IOException("保存先の空き容量が不足しています。");
        return directory;
    }
    public static async Task WritePngAsync(string path, BitmapSource bitmap)
    { await Task.Run(() => { var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap)); using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); encoder.Save(file); file.Flush(true); }); }
    public static void MarkComplete(string stage, string[] files, string? folder) =>
        MarkComplete(stage, files, folder, destination: null, targetFolder: null, mediaKind: null, isDefaultFolder: false);
    public static void MarkCompleteForTarget(string stage, string[] files, CaptureTarget target) =>
        MarkComplete(stage, files, target.IsFolder ? null : target.FolderId, target.Mode, target.TargetFolder, target.MediaKind, target.IsDefaultFolder);
    public static void MarkComplete(
        string stage,
        string[] files,
        string? folder,
        string? destination,
        string? targetFolder,
        string? mediaKind,
        bool isDefaultFolder = false)
    {
        using var stream = new FileStream(Path.Combine(stage, "complete.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(stream, new CapturePending(
            files.Select(Path.GetFileName).Cast<string>().ToArray(),
            folder,
            destination,
            targetFolder,
            mediaKind,
            isDefaultFolder));
        stream.Flush(true);
    }
    public async Task<string[]> ImportCompletedAsync(string stage)
    {
        var outcome = await CompleteStageAsync(stage);
        return outcome.Items
            .Select(item => item.AssetId)
            .Where(id => id is not null)
            .Cast<string>()
            .Distinct()
            .ToArray();
    }
    public async Task<CaptureImportOutcome> CompleteStageAsync(string stage, Func<string, CaptureTarget>? fallbackTargetResolver = null)
    {
        var pending = JsonSerializer.Deserialize<CapturePending>(await File.ReadAllTextAsync(Path.Combine(stage, "complete.json"))) ?? throw new InvalidDataException("保存待ちの記録が不正です。");
        if (pending.Files is not { Length: >= 1 and <= 2 } || pending.Files.Any(name => string.IsNullOrEmpty(name) || Path.GetFileName(name) != name || Path.GetExtension(name) is not (".png" or ".mp4" or ".m4a"))) throw new InvalidDataException("保存待ちファイルが不正です。");
        if (CaptureDestination.IsFolderMode(pending.Destination))
        {
            return await MoveCompletedToFolderAsync(stage, pending, fallbackTargetResolver);
        }

        var folder = pending.FolderId;
        if (folder is not null && !(await store.QueryAsync(new(Limit: 1))).Folders.Any(item => item.Id == folder)) folder = null;
        var items = new List<CaptureCompletedFile>();
        foreach (var name in pending.Files)
        {
            var result = await store.ImportAsync(Path.Combine(stage, name), folder);
            if (result.Status == "restoreAvailable") throw new IOException("同じ素材がアプリのゴミ箱にあります。ライブラリで復元してから再試行してください。");
            if (result.Status is not ("saved" or "duplicate")) throw new IOException(result.Error ?? "ライブラリへの保存に失敗しました。保存待ちファイルは保持されています。");
            if (result.AssetId is not null) items.Add(new(name, result.AssetId, null));
        }
        await _recycleStage(stage);
        return new(CaptureDestination.ModeLibrary, null, items.ToArray());
    }
    private async Task<CaptureImportOutcome> MoveCompletedToFolderAsync(
        string stage,
        CapturePending pending,
        Func<string, CaptureTarget>? fallbackTargetResolver)
    {
        var (destinationFolder, moved) = await Task.Run(() =>
        {
            var remaining = pending.Files
                .Where(name => File.Exists(Path.Combine(stage, name)))
                .ToArray();
            if (remaining.Length == 0)
            {
                return (pending.TargetFolder, Array.Empty<CaptureCompletedFile>());
            }

            var candidates = new List<string>(2);
            if (CaptureDestination.TryEnsureFolderAvailable(pending.TargetFolder, pending.IsDefaultFolder))
            {
                candidates.Add(pending.TargetFolder!);
            }

            if (fallbackTargetResolver is not null)
            {
                var mediaKind = pending.MediaKind is CaptureDestination.KindScreenshot or CaptureDestination.KindRecording
                    ? pending.MediaKind
                    : InferMediaKind(pending.Files);
                var fallback = fallbackTargetResolver(mediaKind);
                if (fallback.IsFolder
                    && !string.IsNullOrWhiteSpace(fallback.TargetFolder)
                    && !IsSameFolderPath(pending.TargetFolder, fallback.TargetFolder)
                    && CaptureDestination.TryEnsureFolderAvailable(fallback.TargetFolder, fallback.IsDefaultFolder))
                {
                    candidates.Add(fallback.TargetFolder);
                }
            }

            if (candidates.Count == 0)
            {
                var displayPath = string.IsNullOrWhiteSpace(pending.TargetFolder) ? "未設定" : pending.TargetFolder;
                throw new IOException($"保存先のフォルダーが見つかりません（{displayPath}）。設定の［撮影］で保存先を確かめてから、再試行してください。");
            }

            var movedItems = new List<CaptureCompletedFile>();
            string? lastSucceededFolder = null;
            string? lastFailedFolder = null;
            Exception? lastWriteError = null;
            var pendingNames = new List<string>(remaining);

            foreach (var candidateFolder in candidates)
            {
                var stillRemaining = new List<string>();
                var candidateFailed = false;
                foreach (var name in pendingNames)
                {
                    var source = Path.Combine(stage, name);
                    if (!File.Exists(source))
                    {
                        continue;
                    }

                    if (candidateFailed)
                    {
                        stillRemaining.Add(name);
                        continue;
                    }

                    try
                    {
                        var movedPath = MoveFileWithoutOverwrite(source, candidateFolder, name);
                        movedItems.Add(new(Path.GetFileName(movedPath), null, movedPath));
                        lastSucceededFolder = candidateFolder;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        candidateFailed = true;
                        lastFailedFolder = candidateFolder;
                        lastWriteError = ex;
                        stillRemaining.Add(name);
                    }
                }

                pendingNames = stillRemaining;
                if (pendingNames.Count == 0)
                {
                    break;
                }
            }

            if (pendingNames.Count > 0)
            {
                var failedFolder = lastFailedFolder ?? candidates[^1];
                throw new IOException(
                    $"保存先のフォルダーに書き込めません（{failedFolder}）。設定の［撮影］で保存先を確かめてから、再試行してください。",
                    lastWriteError);
            }

            return (lastSucceededFolder ?? candidates[^1], movedItems.ToArray());
        });

        await _recycleStage(stage);
        return new(CaptureDestination.ModeFolder, destinationFolder, moved);
    }
    private static string MoveFileWithoutOverwrite(string sourcePath, string targetDirectory, string fileName)
    {
        var baseName = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var index = 1; index <= 10000; index++)
        {
            var candidateName = index == 1 ? fileName : $"{baseName} ({index}){extension}";
            var destinationPath = Path.Combine(targetDirectory, candidateName);
            if (File.Exists(destinationPath))
            {
                continue;
            }

            try
            {
                File.Move(sourcePath, destinationPath, overwrite: false);
                return destinationPath;
            }
            catch (IOException ex) when (IsFileExistsError(ex) || File.Exists(destinationPath))
            {
                continue;
            }
        }

        throw new IOException("同じ名前のファイルが多すぎるため保存できませんでした。");
    }
    private static bool IsSameFolderPath(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second))
        {
            return false;
        }

        try
        {
            var normalizedFirst = Path.GetFullPath(first).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var normalizedSecond = Path.GetFullPath(second).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(normalizedFirst, normalizedSecond, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or System.Security.SecurityException)
        {
            return false;
        }
    }
    private static bool IsFileExistsError(IOException exception)
    {
        var win32Code = exception.HResult & 0xFFFF;
        return win32Code is 80 or 183;
    }
    private static string InferMediaKind(string[] files) =>
        files.Any(name => string.Equals(Path.GetExtension(name), ".mp4", StringComparison.OrdinalIgnoreCase))
            ? CaptureDestination.KindRecording
            : CaptureDestination.KindScreenshot;
    public int CountPending()
    {
        var staging = Path.Combine(store.Root, "staging");
        if (!Directory.Exists(staging)) return 0;
        try
        {
            return Directory.EnumerateDirectories(staging, "capture-*")
                .Count(directory => File.Exists(Path.Combine(directory, "complete.json")));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
    public async Task<CaptureRetryResult> RetryPendingAsync(Func<string, CaptureTarget>? fallbackTargetResolver = null)
    {
        await store.Ready; var count = 0; var failed = 0; string? error = null;
        var staging = Path.Combine(store.Root, "staging");
        if (!Directory.Exists(staging)) return new(0, 0, null);
        foreach (var directory in Directory.EnumerateDirectories(staging, "capture-*"))
        {
            if (!File.Exists(Path.Combine(directory, "complete.json"))) continue;
            try { count += (await CompleteStageAsync(directory, fallbackTargetResolver)).Items.Length; }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                failed++;
                error ??= ex is JsonException ? "保存待ちの記録が壊れています。保存待ちフォルダの画像・動画を確認してください。" : ex.Message;
            }
        }
        return new(count, failed, error);
    }
}
