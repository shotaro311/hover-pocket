namespace HoverPocket.Shell.Capture;

internal sealed record CaptureTarget(
    string Mode,
    string? FolderId,
    string? TargetFolder,
    bool IsDefaultFolder,
    string MediaKind)
{
    public bool IsFolder => CaptureDestination.IsFolderMode(Mode);

    public static CaptureTarget ForLibrary(string? folderId, string mediaKind) =>
        new(CaptureDestination.ModeLibrary, folderId, null, false, mediaKind);

    public static CaptureTarget FromPreferences(CapturePreferences preferences, string mediaKind)
    {
        if (CaptureDestination.IsFolderMode(preferences.Destination))
        {
            var (folder, isDefault) = CaptureDestination.ResolveFolder(preferences, mediaKind);
            return new(CaptureDestination.ModeFolder, null, folder, isDefault, mediaKind);
        }

        return ForLibrary(preferences.FolderId, mediaKind);
    }
}

internal sealed record CaptureSavedSummary(
    string Kind,
    string Name,
    string Destination,
    string? Path,
    string? AssetId,
    DateTimeOffset SavedAt);

internal static class CaptureDestination
{
    public const string ModeLibrary = "library";
    public const string ModeFolder = "folder";
    public const string KindScreenshot = "screenshot";
    public const string KindRecording = "recording";
    public const long MinimumFreeBytes = 512L * 1024 * 1024;

    public static string NormalizeMode(string? mode) =>
        string.Equals(mode, ModeFolder, StringComparison.OrdinalIgnoreCase) ? ModeFolder : ModeLibrary;

    public static bool IsFolderMode(string? mode) =>
        string.Equals(mode, ModeFolder, StringComparison.OrdinalIgnoreCase);

    public static string? NormalizeFolderPath(string? folder) =>
        string.IsNullOrWhiteSpace(folder) ? null : folder.Trim();

    public static CapturePreferences NormalizePreferences(CapturePreferences preferences)
    {
        var toastSeconds = preferences.ScreenshotToastSeconds is < 0 or > 30 ? 5 : preferences.ScreenshotToastSeconds;
        return preferences with
        {
            ScreenshotToastSeconds = toastSeconds,
            Destination = NormalizeMode(preferences.Destination),
            ScreenshotFolder = NormalizeFolderPath(preferences.ScreenshotFolder),
            RecordingFolder = NormalizeFolderPath(preferences.RecordingFolder)
        };
    }

    public static string DefaultScreenshotFolder()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (string.IsNullOrWhiteSpace(pictures))
        {
            pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
        }

        return Path.Combine(pictures, "Screenshots");
    }

    public static string DefaultRecordingFolder()
    {
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        if (string.IsNullOrWhiteSpace(videos))
        {
            videos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos");
        }

        return Path.Combine(videos, "Captures");
    }

    public static (string Folder, bool IsDefault) ResolveFolder(CapturePreferences preferences, string mediaKind)
    {
        if (string.Equals(mediaKind, KindScreenshot, StringComparison.OrdinalIgnoreCase))
        {
            var custom = NormalizeFolderPath(preferences.ScreenshotFolder);
            return custom is not null ? (custom, false) : (DefaultScreenshotFolder(), true);
        }

        if (string.Equals(mediaKind, KindRecording, StringComparison.OrdinalIgnoreCase))
        {
            var custom = NormalizeFolderPath(preferences.RecordingFolder);
            return custom is not null ? (custom, false) : (DefaultRecordingFolder(), true);
        }

        throw new ArgumentException("Unknown capture media kind.", nameof(mediaKind));
    }

    public static bool TryEnsureFolderAvailable(string? folder, bool isDefault)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return false;
        }

        try
        {
            if (isDefault)
            {
                Directory.CreateDirectory(folder);
            }

            return Directory.Exists(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    public static void EnsureFolderWritable(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            throw new IOException($"フォルダーが見つかりません（{folder}）。");
        }

        var probe = Path.Combine(folder, $".hoverpocket-write-test-{Guid.NewGuid():N}.tmp");
        try
        {
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new IOException($"フォルダーに書き込めません（{folder}）。別のフォルダーを選んでください。", ex);
        }
        finally
        {
            try
            {
                if (File.Exists(probe))
                {
                    File.Delete(probe);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    public static void EnsureFolderReadyForRecording(string folder, bool isDefault)
    {
        if (!TryEnsureFolderAvailable(folder, isDefault))
        {
            throw new IOException($"保存先のフォルダーが見つかりません（{folder}）。設定の［撮影］で保存先を確かめてください。");
        }

        if (!HasSufficientFreeSpace(folder))
        {
            throw new IOException($"保存先の空き容量が不足しています（{folder}）。");
        }

        try
        {
            EnsureFolderWritable(folder);
        }
        catch (IOException ex)
        {
            throw new IOException($"保存先のフォルダーに書き込めません（{folder}）。設定の［撮影］で保存先を確かめてください。", ex);
        }
    }

    public static bool HasSufficientFreeSpace(string folder)
    {
        var root = Path.GetPathRoot(folder);
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return true;
        }

        try
        {
            var drive = new DriveInfo(root);
            return drive.AvailableFreeSpace >= MinimumFreeBytes;
        }
        catch (Exception ex) when (ex is ArgumentException or DriveNotFoundException or UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }

    public static string FormatStatusFolderLabel(string folder)
    {
        var normalized = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.IsNullOrEmpty(pictures))
        {
            if (string.Equals(normalized, pictures, StringComparison.OrdinalIgnoreCase))
            {
                return "ピクチャ";
            }

            if (normalized.StartsWith(pictures + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return "ピクチャ" + normalized[pictures.Length..];
            }
        }

        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.IsNullOrEmpty(videos))
        {
            if (string.Equals(normalized, videos, StringComparison.OrdinalIgnoreCase))
            {
                return "ビデオ";
            }

            if (normalized.StartsWith(videos + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return "ビデオ" + normalized[videos.Length..];
            }
        }

        return normalized;
    }
}
