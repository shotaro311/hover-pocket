using System.Windows.Interop;
using HoverPocket.Assets;
using HoverPocket.Shell.Bridge;
using HoverPocket.Shell.Providers.Assets;
using HoverPocket.Shell.Verification;
using Microsoft.Web.WebView2.Core;

namespace HoverPocket.Shell.Capture;

// Play a supplied synthetic H.264 fixture in an isolated, non-activating WebView. No desktop capture.
internal static class CaptureGalleryVerifier
{
    public static async Task RunAsync(string root, string fixture)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "recordings")).FullName;
        var path = Path.Combine(folder, "画面収録 2026-12-28 12-34-56.mp4");
        File.Copy(fixture, path);
        var shot = Path.Combine(folder, "スクリーンショット 2026-12-28 12-35-12.png");
        var bitmap = System.Windows.Media.Imaging.BitmapSource.Create(320, 180, 96, 96,
            System.Windows.Media.PixelFormats.Bgr32, null, new byte[320 * 180 * 4], 320 * 4);
        bitmap.Freeze();
        await CaptureFiles.WritePngAsync(shot, bitmap);
        File.WriteAllText(Path.Combine(folder, "unrelated.mp4"), "ignore");
        using var store = new AssetStore(Path.Combine(root, "gallery-library"), AssetRecycle.MoveAsync);
        if ((await store.ImportAsync(path)).AssetId is null) throw new IOException("Gallery fixture import");
        if ((await store.ImportAsync(shot)).AssetId is null) throw new IOException("Gallery screenshot import");
        File.Copy(path, Path.Combine(folder, "画面収録 2026-12-28 12-34-56 (2).mp4"));
        var prefs = new CapturePreferences(RecordingFolder: folder, ScreenshotFolder: folder);
        var gallery = new CaptureGallery(store, () => prefs);

        var ui = Directory.CreateDirectory(Path.Combine(root, "ui")).FullName;
        foreach (var name in new[] { "styles.css", "js/bridge.js", "providers/capture/capture.js", "providers/capture/capture.css" })
        {
            var target = Path.Combine(ui, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(AppContext.BaseDirectory, "ui", name), target);
        }
        File.WriteAllText(Path.Combine(ui, "test.html"), """
            <!doctype html><html lang="ja" data-panel-size="small"><meta charset="utf-8">
            <link rel="stylesheet" href="styles.css"><link rel="stylesheet" href="providers/capture/capture.css">
            <body class="hp-shell"><main class="hp-panel"><header class="hp-header">Capture</header><section class="hp-provider"></section></main>
            <script type="module">
            import {request} from "./js/bridge.js";
            import {renderCaptureProvider} from "./providers/capture/capture.js";
            window.$ = s => document.querySelector(s);
            window.view = renderCaptureProvider({ container: $(".hp-provider"), state: {}, request });
            </script></body></html>
            """);
        using var host = new HwndSource(new HwndSourceParameters("Capture gallery verification")
        {
            Width = 520, Height = 372, PositionX = -32000, PositionY = -32000,
            WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000080
        });
        var environment = await CoreWebView2Environment.CreateAsync(null, Path.Combine(root, "gallery-browser"));
        var controller = await environment.CreateCoreWebView2ControllerAsync(host.Handle);
        try
        {
            controller.ShouldDetectMonitorScaleChanges = false;
            controller.RasterizationScale = 1;
            controller.Bounds = new System.Drawing.Rectangle(0, 0, 520, 372);
            controller.IsVisible = true;
            var web = controller.CoreWebView2;
            web.IsMuted = true;
            web.SetVirtualHostNameToFolderMapping("app.hoverpocket.local", ui, CoreWebView2HostResourceAccessKind.DenyCors);
            var bridge = new BridgeDispatcher(json => { web.PostWebMessageAsJson(json); return Task.CompletedTask; });
            using var server = new AssetMediaServer(web, () => gallery.Selection);
            gallery.Attach(bridge, server.CloseStreams);
            object State() => new
            {
                available = true, destination = new { mode = prefs.Destination, recordingFolder = folder, screenshotFolder = folder },
                shortcuts = new { screenshot = "Ctrl+Alt+S", recording = "Ctrl+Alt+R", regionRecording = "Ctrl+Alt+Shift+R" },
                lastSaved = new { name = Path.GetFileName(path), destination = prefs.Destination, kind = "recording", savedAt = DateTimeOffset.UtcNow }
            };
            bridge.Register("capture.getState", (_, _) => Task.FromResult<object?>(State()));
            web.WebMessageReceived += async (_, args) => await bridge.HandleRawMessageAsync(args.TryGetWebMessageAsString());
            web.Navigate("https://app.hoverpocket.local/test.html");
            async Task Check(string test, string label)
            {
                var deadline = DateTime.UtcNow.AddSeconds(12);
                while (await web.ExecuteScriptAsync("Boolean(" + test + ")") != "true")
                {
                    if (DateTime.UtcNow >= deadline)
                        throw new InvalidOperationException($"Gallery {prefs.Destination}: {label}");
                    await Task.Delay(80);
                }
            }
            foreach (var mode in new[] { "library", "folder" })
            {
                if (mode == "folder")
                {
                    prefs = prefs with { Destination = mode };
                    await web.ExecuteScriptAsync("view.refresh()");
                }
                var expected = mode == "library" ? 1 : 2;
                await Check($"window.$ && $('.hp-capture-thumb img')?.naturalWidth && document.querySelectorAll('.hp-capture-tile').length === {expected}", "thumbnail");
                await Check("$('.hp-capture-body').scrollWidth <= $('.hp-capture-body').clientWidth", "horizontal overflow");
                await Check("$('.hp-capture-thumb').getBoundingClientRect().bottom <= $('.hp-capture-body').getBoundingClientRect().bottom", "first row visibility");
                await web.ExecuteScriptAsync("$('.hp-capture-tile').click()");
                await Check("$('video')?.currentTime > 0.1 && !$('video').paused", "play");
                await web.ExecuteScriptAsync("window.clip = $('video'); clip.pause(); clip.currentTime = 1.5");
                await Check("clip.paused && !clip.seeking && Math.abs(clip.currentTime - 1.5) < 0.1", "seek");
                await web.ExecuteScriptAsync("""
                    window.rangeOk = false;
                    fetch(clip.src, { headers: { Range: 'bytes=10-29' } }).then(async r => {
                      window.rangeOk = r.status === 206 && (await r.arrayBuffer()).byteLength === 20;
                    });
                    """);
                await Check("window.rangeOk", "byte range");
                await web.ExecuteScriptAsync("$('.hp-capture-gallery .hp-capture-link-btn').click(); $('[data-kind=screenshot]').click()");
                await Check("!$('video') && $('.hp-capture-thumb img')?.naturalWidth && !$('.hp-capture-play')", "screenshot thumbnail");
                await web.ExecuteScriptAsync("$('.hp-capture-tile').click()");
                await Check("$('.hp-capture-preview img')?.naturalWidth === 320", "image preview");
                await web.ExecuteScriptAsync("$('.hp-capture-gallery .hp-capture-link-btn').click(); $('[data-kind=recording]').click()");
                await Check("$('.hp-capture-play')", "back to videos");
                await web.ExecuteScriptAsync("$('.hp-capture-tile').click()");
                await Check("$('video')?.currentTime > 0.1 && !$('video').paused", "replay");
                await web.ExecuteScriptAsync("window.clip = $('video'); window.previousUrl = clip.src");
                await bridge.PostEventAsync("panel.closed", new { });
                await Check("!$('video') && clip.paused && !clip.hasAttribute('src')", "release");
                await web.ExecuteScriptAsync("fetch(previousUrl).then(r => window.revoked = r.status)");
                await Check("window.revoked === 403", "expired preview URL");
                await web.ExecuteScriptAsync("window.revoked = null");
                VerifyConsole.WriteLine($"PASS capture gallery {mode}: thumbnail, play, pause, seek, range, image, replay, close, revocation");
            }
            await web.ExecuteScriptAsync("view.dispose()");
        }
        finally { controller.Close(); }
    }
}
