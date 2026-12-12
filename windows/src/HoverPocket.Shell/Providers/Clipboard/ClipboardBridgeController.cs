using System.Text.Json;
using System.Windows;
using HoverPocket.Shell.Bridge;
using HoverPocket.Shell.Configuration;
using WpfDragDrop = System.Windows.DragDrop;
using WpfDragDropEffects = System.Windows.DragDropEffects;

namespace HoverPocket.Shell.Providers.Clipboard;

internal sealed class ClipboardBridgeController : IDisposable
{
    private readonly ClipboardHistoryStore _store;
    private readonly IClipboardMonitor _monitor;
    private readonly Func<string, bool, Func<bool>, Task> _captureClipboard;
    private long _captureRevision;
    private readonly Func<UserSettings> _settingsProvider;
    private readonly Func<bool, CancellationToken, Task<object?>> _setPrivateModeAsync;
    private readonly Func<bool> _providerVisibleProvider;
    private bool _disposed;
    private bool _providerVisible;
    private bool _privateMode;
    private readonly HoverPocket.Assets.AssetStore? _library;
    private readonly SemaphoreSlim _autoImports = new(1);
    private readonly SemaphoreSlim _imageReads = new(2);

    public ClipboardBridgeController(
        ClipboardHistoryStore store,
        IClipboardMonitor monitor,
        Func<UserSettings> settingsProvider,
        Func<bool, CancellationToken, Task<object?>> setPrivateModeAsync,
        Func<bool> providerVisibleProvider, HoverPocket.Assets.AssetStore? library = null,
        Func<string, bool, Func<bool>, Task>? captureClipboard = null)
    {
        _store = store; _library = library;
        _store.ImageCopied += OnImageCopied;
        _monitor = monitor;
        _captureClipboard = captureClipboard ?? store.CaptureCurrentClipboardAsync;
        _settingsProvider = settingsProvider;
        _setPrivateModeAsync = setPrivateModeAsync;
        _providerVisibleProvider = providerVisibleProvider;
        _monitor.ClipboardUpdated += OnClipboardUpdated;
    }

    public event EventHandler? ExternalDragStarted;
    internal ClipboardHistoryStore StoreForVerify => _store;
    public async Task<object?> SaveImageToLibraryAsync(HoverPocket.Assets.AssetStore library, string id, CancellationToken token)
    {
        if (!Guid.TryParse(id, out var parsed)) throw new ArgumentException("画像が見つかりません。");
        var item = _store.ImageItems.FirstOrDefault(image => image.Id == parsed) ?? throw new ArgumentException("画像が見つかりません。");
        var path = _store.ImagePath(item);
        if (!_store.IsManagedImage(path)) throw new FileNotFoundException("画像が見つかりません。");
        var result = await library.ImportAsync(path, internet: true, token: token);
        if (result.Status == "saved" && result.AssetId is not null) await library.UpdateAsync([result.AssetId], "rename", $"クリップボード画像 {item.CreatedAt.LocalDateTime:yyyy-MM-dd HH-mm-ss}.png");
        return result;
    }

    public void Attach(BridgeDispatcher dispatcher)
    {
        dispatcher.Register("clipboard.getState", (_, _) => Task.FromResult<object?>(BuildState()));
        dispatcher.Register("clipboard.getImage", ReadImageAsync);
        dispatcher.Register("clipboard.copyText", CopyTextAsync);
        dispatcher.Register("clipboard.copyImage", CopyImageAsync);
        dispatcher.Register("clipboard.clear", ClearAsync);
        dispatcher.Register("clipboard.toggleFavorite", ToggleFavoriteAsync);
        dispatcher.Register("clipboard.deleteItem", DeleteItemAsync);
        dispatcher.Register("clipboard.setPrivateMode", SetPrivateModeAsync);
        dispatcher.Register("clipboard.startExternalDrag", StartExternalDragAsync);
    }

    public void ApplySettings(UserSettings settings, bool providerVisible)
    {
        if (_privateMode != settings.ClipboardPrivateMode || _providerVisible != providerVisible
            || (!providerVisible && !settings.LibraryAutoImportClipboardImages)) _captureRevision++;
        _providerVisible = providerVisible;
        _privateMode = settings.ClipboardPrivateMode;
        if ((_providerVisible || settings.LibraryAutoImportClipboardImages) && !_privateMode)
        {
            try
            {
                if (!_monitor.IsListening)
                {
                    _monitor.Start();
                }
            }
            catch (InvalidOperationException)
            {
                _store.SetLastError("Clipboard listener could not be started.");
                _monitor.Stop();
            }

            return;
        }

        _monitor.Stop();
    }

    public object BuildState()
    {
        return _store.BuildState(
            _monitor.IsListening,
            _settingsProvider().ClipboardPrivateMode,
            _providerVisibleProvider());
    }

    private async Task<object?> ReadImageAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        var id = ReadRequiredGuid(parameters, "id");
        var thumbnail = parameters is { } value && value.TryGetProperty("thumbnail", out var small) && small.GetBoolean();
        await _imageReads.WaitAsync(cancellationToken);
        try
        {
            if (_disposed) return new { dataUrl = (string?)null };
            return new { dataUrl = await Task.Run(() => _store.ReadImageDataUrl(id, thumbnail), cancellationToken) };
        }
        finally { _imageReads.Release(); }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _monitor.ClipboardUpdated -= OnClipboardUpdated;
        _store.ImageCopied -= OnImageCopied;
        _monitor.Dispose();
    }

    private async Task<object?> CopyTextAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var copied = await _store.CopyTextAsync(ReadRequiredGuid(parameters, "id"));
        return new { copied, state = BuildState() };
    }

    private async Task<object?> CopyImageAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var copied = await _store.CopyImageAsync(ReadRequiredGuid(parameters, "id"));
        return new { copied, state = BuildState() };
    }

    private Task<object?> ClearAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        _ = parameters;
        cancellationToken.ThrowIfCancellationRequested();
        _store.Clear();
        return Task.FromResult<object?>(BuildState());
    }

    private Task<object?> ToggleFavoriteAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<object?>(new
        {
            updated = _store.ToggleFavorite(
                ParseKind(ReadRequiredString(parameters, "kind")),
                ReadRequiredGuid(parameters, "id")),
            state = BuildState()
        });
    }

    private Task<object?> DeleteItemAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<object?>(new
        {
            deleted = _store.DeleteItem(
                ParseKind(ReadRequiredString(parameters, "kind")),
                ReadRequiredGuid(parameters, "id")),
            state = BuildState()
        });
    }

    private Task<object?> SetPrivateModeAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        return SetPrivateModeAndReturnClipboardStateAsync(ReadRequiredBool(parameters, "enabled"), cancellationToken);
    }

    private async Task<object?> SetPrivateModeAndReturnClipboardStateAsync(bool enabled, CancellationToken cancellationToken)
    {
        await _setPrivateModeAsync(enabled, cancellationToken);
        return BuildState();
    }

    private Task<object?> StartExternalDragAsync(JsonElement? parameters, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var kind = ParseKind(ReadRequiredString(parameters, "kind"));
        var id = ReadRequiredGuid(parameters, "id");
        var data = _store.BuildDragDataObject(kind, id);
        if (data is null)
        {
            return Task.FromResult<object?>(new { started = false, reason = "missing-item" });
        }

        var effect = StartDrag(data);
        return Task.FromResult<object?>(new
        {
            started = effect != WpfDragDropEffects.None,
            effect = effect.ToString()
        });
    }

    private WpfDragDropEffects StartDrag(System.Windows.DataObject data)
    {
        var app = System.Windows.Application.Current;
        if (app is null)
        {
            return WpfDragDropEffects.None;
        }

        if (!app.Dispatcher.CheckAccess())
        {
            return app.Dispatcher.Invoke(() => StartDrag(data));
        }

        var source = ResolveDragSource(app);
        if (source is null)
        {
            return WpfDragDropEffects.None;
        }

        ExternalDragStarted?.Invoke(this, EventArgs.Empty);
        return WpfDragDrop.DoDragDrop(source, data, WpfDragDropEffects.Copy);
    }

    private static DependencyObject? ResolveDragSource(System.Windows.Application app)
    {
        return app.Windows
            .OfType<Window>()
            .FirstOrDefault(window => window.IsVisible)
            ?? app.MainWindow;
    }

    private async void OnImageCopied(byte[] png, DateTimeOffset copiedAt)
    {
        if (_disposed || _privateMode || !_settingsProvider().LibraryAutoImportClipboardImages || _library is null) return;
        var retryMessage = _providerVisible
            ? "画像をライブラリへ保存できませんでした。クリップボード履歴から保存を再試行できます。"
            : "画像をライブラリへ保存できませんでした。画像をもう一度コピーしてください。";
        await _autoImports.WaitAsync();
        string? directory = null;
        try
        {
            if (_disposed || _privateMode || !_settingsProvider().LibraryAutoImportClipboardImages) return;
            directory = Path.Combine(Path.GetTempPath(), "HoverPocket-LibraryClipboard-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"クリップボード画像 {copiedAt.LocalDateTime:yyyy-MM-dd HH-mm-ss}.png");
            await File.WriteAllBytesAsync(path, png);
            if (_disposed || _privateMode || !_settingsProvider().LibraryAutoImportClipboardImages) return;
            var result = await _library.ImportAsync(path, internet: true);
            if (result.Status == "failed") _store.SetLastError(retryMessage);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        { _store.SetLastError(retryMessage); }
        catch (ObjectDisposedException) when (_disposed) { }
        finally
        {
            // This temporary encoded copy is owned by this capture; managed originals are independent.
            if (directory is not null) { try { Directory.Delete(directory, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            _autoImports.Release();
        }
    }

    private void OnClipboardUpdated(object? sender, EventArgs e)
    {
        _ = sender;
        _ = e;
        if (_disposed || (!_providerVisible && !_settingsProvider().LibraryAutoImportClipboardImages) || _privateMode)
        {
            return;
        }

        var revision = ++_captureRevision;
        _ = _captureClipboard("WM_CLIPBOARDUPDATE", !_providerVisible,
            () => !_disposed && !_privateMode && revision == _captureRevision);
    }

    private static ClipboardHistoryItemKind ParseKind(string value)
    {
        return value.Equals("image", StringComparison.OrdinalIgnoreCase)
            ? ClipboardHistoryItemKind.Image
            : ClipboardHistoryItemKind.Text;
    }

    private static Guid ReadRequiredGuid(JsonElement? parameters, string propertyName)
    {
        var value = ReadRequiredString(parameters, propertyName);
        if (Guid.TryParse(value, out var parsed))
        {
            return parsed;
        }

        throw new InvalidOperationException($"Missing guid parameter: {propertyName}");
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
}
