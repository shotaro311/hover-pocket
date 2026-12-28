using System.Text.RegularExpressions;
using HoverPocket.Assets;
using HoverPocket.Shell.Bridge;
using HoverPocket.Shell.Providers.Assets;
using StorageFile = Windows.Storage.StorageFile;
using Windows.Storage.FileProperties;

namespace HoverPocket.Shell.Capture;

// Each panel has its own short-lived set of IDs. The WebView never supplies a file path.
internal sealed class CaptureGallery(AssetStore store, Func<CapturePreferences?> preferences)
{
    private const int Limit = 12;
    private sealed record Item(string Name, DateTimeOffset SavedAt, long Size, string? Path, Asset? Asset);
    private readonly Dictionary<string, Item> _items = [];
    private int _generation;
    private CapturePreferences? _source;
    private AssetMediaLease? _selection;
    internal AssetMediaLease? Selection => HasCurrentDestination() ? _selection : null;

    private bool HasCurrentDestination() =>
        _source is { } source && preferences() is { } current &&
        source.Destination == current.Destination &&
        source.RecordingFolder == current.RecordingFolder && source.ScreenshotFolder == current.ScreenshotFolder;

    public void Attach(BridgeDispatcher bridge, Action closeStreams)
    {
        void EndPreview()
        {
            if (_selection is null) return;
            _selection = null;
            closeStreams();
        }

        bridge.Register("capture.recent", async (p, token) =>
        {
            EndPreview();
            var generation = ++_generation;
            _items.Clear();
            var prefs = preferences() ?? throw new InvalidOperationException("Capture unavailable");
            _source = prefs;
            var kind = p!.Value.GetProperty("kind").GetString();
            var video = kind == CaptureDestination.KindRecording;
            if (!video && kind != CaptureDestination.KindScreenshot) throw new ArgumentException("Unknown media kind");
            var items = await Task.Run(() => ReadAsync(prefs, video, token), token);
            if (generation != _generation || !HasCurrentDestination()) return null;
            foreach (var item in items) _items.Add(Guid.NewGuid().ToString("N"), item);
            return _items.Select(pair => new { id = pair.Key, pair.Value.Name, pair.Value.SavedAt }).ToArray();
        });
        bridge.Register("capture.thumbnail", async (p, token) =>
        {
            var item = Find(p!.Value.GetProperty("id").GetString());
            if (item.Asset is { } asset)
                return (await AssetMedia.For(store).FrameAsync(asset, 1, true, token)).DataUrl;
            return await Task.Run(async () =>
            {
                var file = await StorageFile.GetFileFromPathAsync(ResolvePath(item));
                var mode = item.Name.EndsWith(".mp4") ? ThumbnailMode.VideosView : ThumbnailMode.PicturesView;
                using var thumbnail = await file.GetThumbnailAsync(mode, 240, ThumbnailOptions.None);
                if (thumbnail is null || thumbnail.Type != ThumbnailType.Image || thumbnail.Size > 262144) return null;
                using var stream = thumbnail.AsStreamForRead();
                var bytes = new byte[thumbnail.Size];
                await stream.ReadExactlyAsync(bytes, token);
                return $"data:{thumbnail.ContentType};base64,{Convert.ToBase64String(bytes)}";
            }, token);
        });
        bridge.Register("capture.preview", (p, _) =>
        {
            var item = Find(p!.Value.GetProperty("id").GetString());
            EndPreview();
            var route = $"/capture/{Guid.NewGuid():N}";
            _selection = new(route, item.Name.EndsWith(".mp4") ? "video/mp4" : "image/png", () => ResolvePath(item));
            return Task.FromResult<object?>($"https://asset-media.hoverpocket.local{route}");
        });
        bridge.Register("capture.endPreview", (_, _) =>
        {
            EndPreview();
            return Task.FromResult<object?>(null);
        });
        bridge.Register("capture.closeRecent", (_, _) =>
        {
            ++_generation;
            _items.Clear();
            _source = null;
            EndPreview();
            return Task.FromResult<object?>(null);
        });
    }

    private Item Find(string? id) =>
        HasCurrentDestination() && id is not null && _items.TryGetValue(id, out var item)
            ? item : throw new InvalidOperationException("Capture expired");

    private string ResolvePath(Item item)
    {
        if (item.Asset is { } asset) return store.ReadOriginalPath(asset);
        var file = new FileInfo(item.Path!);
        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
            file.Length != item.Size || file.LastWriteTimeUtc != item.SavedAt.UtcDateTime)
            throw new IOException("Capture changed");
        return file.FullName;
    }

    private async Task<Item[]> ReadAsync(CapturePreferences prefs, bool video, CancellationToken token)
    {
        // Older captures have no origin field. Match the recorder's timestamp and the folder collision suffix.
        var prefix = video ? "画面収録" : "スクリーンショット";
        var extension = video ? "mp4" : "png";
        const string timestamp = @"[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{2}-[0-9]{2}-[0-9]{2}";
        var pattern = new Regex($@"^{prefix} {timestamp}( \([0-9]+\))?\.{extension}\z");
        if (!CaptureDestination.IsFolderMode(prefs.Destination))
        {
            var page = await store.QueryAsync(new(Text: prefix, Version: 2, Extension: extension, Limit: 80), token);
            if (store.RecoveryWarning is not null) throw new IOException("Library unavailable");
            return page.Items.Where(asset => pattern.IsMatch(asset.Name)).Take(Limit)
                .Select(asset => new Item(asset.Name, DateTimeOffset.Parse(asset.CreatedAt), asset.SizeBytes, null, asset)).ToArray();
        }

        var (path, isDefault) = CaptureDestination.ResolveFolder(prefs, video ? CaptureDestination.KindRecording : CaptureDestination.KindScreenshot);
        var directory = new DirectoryInfo(path);
        if (isDefault && !directory.Exists) return [];
        return directory.EnumerateFiles($"{prefix} *.{extension}")
            .Where(file => pattern.IsMatch(file.Name) && !file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(file => file.LastWriteTimeUtc).Take(Limit)
            .Select(file => new Item(file.Name, file.LastWriteTimeUtc, file.Length, file.FullName, null)).ToArray();
    }
}
