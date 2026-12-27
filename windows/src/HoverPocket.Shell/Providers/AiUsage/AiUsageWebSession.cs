using System.Diagnostics;
using System.Text.Json;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

namespace HoverPocket.Shell.Providers.AiUsage;

internal sealed record AiUsageFetchResponse(int Status, string Type, string Url, string Body, bool Truncated);

/// <summary>
/// A hidden, non-activating WebView2 that runs <c>fetch()</c> inside one service's own origin. Each
/// sign-in has its own WebView2 profile, so signing out of one never touches another; Colab reads with
/// Gemini's Google profile, so those two are signed in and out together. The view has no
/// bridge, no host objects and no popups; top-level navigation is limited to the one origin it was sent
/// to, except during Gemini's passive login. FetchAsync stays same-origin. The OpenAI billing script
/// makes its own fixed CORS requests and returns only projected numbers, flags and errors.
/// </summary>
internal sealed class AiUsageWebSession : IAsyncDisposable
{
    private const int WsPopup = unchecked((int)0x80000000);
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;

    internal static readonly TimeSpan CreationTimeout = TimeSpan.FromSeconds(30);
    private static readonly Dictionary<string, Task<CoreWebView2Environment>> Environments = new(StringComparer.OrdinalIgnoreCase);

    private readonly HwndSource _host;
    private readonly CoreWebView2Controller _controller;
    private string? _allowedOrigin;
    private string? _transitOrigin;
    private bool _disposed;

    private AiUsageWebSession(HwndSource host, CoreWebView2Controller controller)
    {
        _host = host;
        _controller = controller;
        controller.CoreWebView2.NavigationStarting += (_, args) =>
        {
            var origin = OriginOf(args.Uri);
            if (origin is null || (origin != _allowedOrigin && origin != _transitOrigin)) args.Cancel = true;
        };
        controller.CoreWebView2.NewWindowRequested += (_, args) => args.Handled = true;
    }

    public CoreWebView2 CoreWebView2 => _controller.CoreWebView2;

    /// <summary>Shared by the hidden fetcher and the visible sign-in window so both see the same profiles.</summary>
    public static Task<CoreWebView2Environment> GetEnvironmentAsync(string userDataFolder) =>
        GetEnvironmentAsync(userDataFolder, folder => CoreWebView2Environment.CreateAsync(null, folder), CreationTimeout);

    internal static Task<CoreWebView2Environment> GetEnvironmentAsync(string userDataFolder,
        Func<string, Task<CoreWebView2Environment>> create, TimeSpan timeout)
    {
        var folder = Path.GetFullPath(userDataFolder);
        lock (Environments)
        {
            if (!Environments.TryGetValue(folder, out var environment) || environment.IsFaulted || environment.IsCanceled)
            {
                Directory.CreateDirectory(folder);
                // Cache the bounded task so a hung creation becomes retryable for every caller.
                environment = create(folder).WaitAsync(timeout);
                Environments[folder] = environment;
            }
            return environment;
        }
    }

    public static CoreWebView2ControllerOptions ProfileOptions(CoreWebView2Environment environment, string service)
    {
        var options = environment.CreateCoreWebView2ControllerOptions();
        options.ProfileName = "ai-usage-" + service;
        options.IsInPrivateModeEnabled = false;
        return options;
    }

    /// <summary>Must be called on a WPF dispatcher thread.</summary>
    public static async Task<AiUsageWebSession> CreateAsync(string userDataFolder, string service)
    {
        var started = Stopwatch.GetTimestamp();
        var environment = await GetEnvironmentAsync(userDataFolder);
        var host = new HwndSource(new HwndSourceParameters("HoverPocketAiUsage")
        {
            Width = 1,
            Height = 1,
            PositionX = -32000,
            PositionY = -32000,
            WindowStyle = WsPopup,
            ExtendedWindowStyle = WsExToolWindow | WsExNoActivate
        });
        CoreWebView2Controller? controller = null;
        try
        {
            var remaining = CreationTimeout - Stopwatch.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero) throw new TimeoutException();
            var pending = environment.CreateCoreWebView2ControllerAsync(host.Handle, ProfileOptions(environment, service));
            controller = await WaitForControllerAsync(pending, remaining, value => value.Close());
            controller.IsVisible = false;
            var settings = controller.CoreWebView2.Settings;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            settings.AreHostObjectsAllowed = false;
            settings.IsWebMessageEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.AreDefaultScriptDialogsEnabled = false;
            settings.IsGeneralAutofillEnabled = false;
            settings.IsPasswordAutosaveEnabled = false;
            controller.CoreWebView2.IsMuted = true;
            return new AiUsageWebSession(host, controller);
        }
        catch
        {
            try { controller?.Close(); }
            finally { host.Dispose(); }
            throw;
        }
    }

    internal static async Task<T> WaitForControllerAsync<T>(Task<T> pending, TimeSpan timeout, Action<T> close)
    {
        try { return await pending.WaitAsync(timeout); }
        catch (TimeoutException)
        {
            // The WebView2 factory cannot be cancelled. Close a late result on the creating dispatcher.
            _ = CloseLateAsync();
            throw;
        }

        async Task CloseLateAsync()
        {
            try { close(await pending); }
            catch (Exception) { /* The parent HWND may already have been disposed. */ }
        }
    }

    internal (bool Visible, System.Drawing.Rectangle Bounds) RenderingForVerify => (_controller.IsVisible, _controller.Bounds);

    /// <summary>Allow a page to render without showing or activating its off-screen host.</summary>
    internal async Task<string> WithOffscreenRenderingAsync(Func<Task<string>> read)
    {
        var visible = _controller.IsVisible;
        var bounds = _controller.Bounds;
        try
        {
            _controller.Bounds = new System.Drawing.Rectangle(0, 0, 1300, 1600);
            _controller.IsVisible = true;
            return await read();
        }
        finally
        {
            try { _controller.IsVisible = visible; }
            finally { _controller.Bounds = bounds; }
        }
    }

    /// <summary>Returns the final origin. A passive sign-in may transit one extra HTTPS origin only during this call.</summary>
    public async Task<string> NavigateAsync(Uri uri, TimeSpan timeout, CancellationToken cancellationToken, Uri? transit = null)
    {
        _allowedOrigin = OriginOf(uri.AbsoluteUri) ?? throw new ArgumentException("HTTPS required", nameof(uri));
        var completed = new TaskCompletionSource<(bool Loaded, int Status)>(TaskCreationOptions.RunContinuationsAsynchronously);
        ulong? current = null;
        // A page may start another navigation while it loads. A refused one must not end this wait, and an
        // allowed one replaces it. Redirects keep the id, so a redirect to a third origin still fails.
        void OnStarting(object? sender, CoreWebView2NavigationStartingEventArgs args)
        {
            if (!args.Cancel) current = args.NavigationId;
        }
        // Even an HTTP error such as a missing robots.txt can provide the required same-origin document.
        void OnCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            if (args.NavigationId == current)
                completed.TrySetResult((args.IsSuccess || (args.HttpStatusCode != 0
                    && args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled), args.HttpStatusCode));
        }
        CoreWebView2.NavigationStarting += OnStarting;
        CoreWebView2.NavigationCompleted += OnCompleted;
        try
        {
            _transitOrigin = transit is null ? null : OriginOf(transit.AbsoluteUri);
            CoreWebView2.Navigate(uri.AbsoluteUri);
            var (loaded, status) = await completed.Task.WaitAsync(timeout, cancellationToken);
            var final = OriginOf(CoreWebView2.Source);
            // An error page of the sign-in site does not mean the user is signed out.
            if (!loaded || final is null || (final != _allowedOrigin && (final != _transitOrigin || status >= 400)))
                throw new AiUsageFetchException(AiUsageErrorCodes.Network);
            return final;
        }
        finally
        {
            _transitOrigin = null;
            CoreWebView2.NavigationStarting -= OnStarting;
            CoreWebView2.NavigationCompleted -= OnCompleted;
        }
    }

    /// <summary>
    /// Runs one same-origin fetch in the current page. The body is streamed and cut at
    /// <paramref name="maxChars"/>; <see cref="AiUsageFetchResponse.Truncated"/> reports the cut.
    /// </summary>
    public async Task<AiUsageFetchResponse> FetchAsync(
        string path,
        string method,
        IReadOnlyDictionary<string, string>? headers,
        string? body,
        string redirect,
        int maxChars,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (!path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException("path must be origin-relative", nameof(path));
        var arguments = JsonSerializer.Serialize(new
        {
            origin = _allowedOrigin,
            path,
            method,
            headers = headers ?? new Dictionary<string, string>(),
            body,
            redirect,
            maxChars
        });
        // Every helper is declared inside the function: a top-level `const` would survive in the page and
        // make the next evaluation in the same document fail with a redeclaration error.
        var expression = """
            (async (a) => {
            """ + ReadCappedScript + """
              if (location.origin !== a.origin) throw new Error("origin");
              const options = { method: a.method, credentials: "include", mode: "same-origin", headers: a.headers, redirect: a.redirect, cache: "no-store" };
              if (a.body !== null) options.body = a.body;
              const r = await fetch(a.path, options);
              const read = r.type === "opaqueredirect" ? { text: "", truncated: false } : await readCapped(r, a.maxChars);
              return JSON.stringify({ status: r.status, type: r.type, url: r.url, body: read.text, truncated: read.truncated });
            })
            """ + "(" + arguments + ")";
        var json = await EvaluateAsync(expression, timeout, cancellationToken);
        try
        {
            var response = JsonSerializer.Deserialize<AiUsageFetchResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return response ?? throw new AiUsageFetchException(AiUsageErrorCodes.Network);
        }
        catch (JsonException)
        {
            throw new AiUsageFetchException(AiUsageErrorCodes.Network);
        }
    }

    /// <summary>
    /// Declares <c>readCapped(response, maxChars)</c>, which reads a body as text and stops once it
    /// exceeds the cap (counted in UTF-16 characters). Insert it inside a function body, never at the top
    /// level of an evaluated script.
    /// </summary>
    internal const string ReadCappedScript = """
        const readCapped = async (r, max) => {
          if (!r.body) return { text: "", truncated: false };
          const reader = r.body.getReader();
          const decoder = new TextDecoder();
          let text = "";
          for (;;) {
            const { done, value } = await reader.read();
            if (done) break;
            text += decoder.decode(value, { stream: true });
            if (text.length > max) { await reader.cancel(); return { text: text.slice(0, max), truncated: true }; }
          }
          return { text: text + decoder.decode(), truncated: false };
        };
        """;

    /// <summary>
    /// Evaluates a script that resolves to a string. DevTools <c>Runtime.evaluate</c> is used because
    /// <c>ExecuteScriptAsync</c> does not await promises. Only fixed scripts and JSON-encoded arguments
    /// are evaluated; response text from the sites is never part of the expression.
    /// </summary>
    public async Task<string> EvaluateAsync(string expression, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var parameters = JsonSerializer.Serialize(new { expression, awaitPromise = true, returnByValue = true, userGesture = false });
        var raw = await CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", parameters).WaitAsync(timeout, cancellationToken);
        using var document = JsonDocument.Parse(raw);
        var root = document.RootElement;
        if (root.TryGetProperty("exceptionDetails", out _))
            throw new AiUsageFetchException(AiUsageErrorCodes.Network);
        if (root.TryGetProperty("result", out var result) && result.TryGetProperty("value", out var value)
            && value.ValueKind == JsonValueKind.String)
            return value.GetString() ?? string.Empty;
        throw new AiUsageFetchException(AiUsageErrorCodes.Network);
    }

    /// <summary>Removes cookies, storage and cache of this service's profile only.</summary>
    public Task ClearProfileAsync() => CoreWebView2.Profile.ClearBrowsingDataAsync();

    internal static string? OriginOf(string? uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps
            ? parsed.GetLeftPart(UriPartial.Authority).ToLowerInvariant()
            : null;

    public ValueTask DisposeAsync()
    {
        if (_disposed) return ValueTask.CompletedTask;
        _disposed = true;
        try { _controller.Close(); }
        catch (Exception exception) when (exception is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
        _host.Dispose();
        return ValueTask.CompletedTask;
    }
}

internal sealed class AiUsageFetchException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
