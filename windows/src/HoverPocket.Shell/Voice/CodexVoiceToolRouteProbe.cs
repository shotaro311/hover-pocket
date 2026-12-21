using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace HoverPocket.Shell.Voice;

internal static class CodexVoiceToolRouteProbe
{
    // A probe gives up after 25 seconds, so a home this old belongs to no running probe, even of a build without leases.
    internal static readonly TimeSpan AbandonedHomeAge = TimeSpan.FromHours(1);

    public static Task VerifyAsync(CodexExecutableIdentity identity, JsonElement tools, string probeRoot,
        CancellationToken cancellationToken) =>
        RunAsync(probeRoot, home => ProbeAsync(identity, tools, home, cancellationToken));

    // Sweeps, in the background, the homes that earlier probes left behind, then runs the probe in a home of its own.
    internal static async Task RunAsync(string probeRoot, Func<string, Task> probe)
    {
        _ = Task.Run(() => RemoveAbandonedHomes(probeRoot, DateTime.UtcNow, AbandonedHomeAge));
        await InThrowawayHomeAsync(probeRoot, probe).ConfigureAwait(false);
    }

    // Each probe gets a fresh Codex home, so probes running at the same time never share state.
    // The home is removed after codex.exe has exited, whether or not the probe passed, off the caller's thread.
    internal static async Task InThrowawayHomeAsync(string probeRoot, Func<string, Task> probe)
    {
        var name = Guid.NewGuid().ToString("N");
        var home = Path.Combine(probeRoot, name);
        // While this handle is open, sweeps in every HoverPocket process skip the home, whatever the clock says.
        // The mutex is never acquired, so no thread owns it across the awaits.
        using var lease = new Mutex(false, LeaseName(name));
        try
        {
            await probe(home).ConfigureAwait(false);
        }
        finally
        {
            await Task.Run(() => DeleteHomeAsync(home)).ConfigureAwait(false);
        }
    }

    // Removes homes left by builds without this cleanup or by a crash; a failed delete is retried by a later probe.
    internal static void RemoveAbandonedHomes(string probeRoot, DateTime nowUtc, TimeSpan minimumAge)
    {
        try
        {
            if (!Directory.Exists(probeRoot)) return;
            CodexVoiceProfile.ValidatePath(probeRoot);
            foreach (var home in new DirectoryInfo(probeRoot).EnumerateDirectories())
            {
                if (!Guid.TryParseExact(home.Name, "N", out _)
                    || (home.Attributes & FileAttributes.ReparsePoint) != 0
                    || nowUtc - home.CreationTimeUtc < minimumAge
                    || IsLeased(home.Name)) continue;
                try { home.Delete(recursive: true); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or CodexAppServerProtocolException) { }
    }

    private static string LeaseName(string homeName) => @"Local\HoverPocket.CodexRouteCheck." + homeName.ToLowerInvariant();

    private static bool IsLeased(string homeName)
    {
        try
        {
            if (!Mutex.TryOpenExisting(LeaseName(homeName), out var lease)) return false;
            lease.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static async Task DeleteHomeAsync(string home)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!Directory.Exists(home)) return;
                CodexVoiceProfile.ValidatePath(home);
                Directory.Delete(home, recursive: true);
                return;
            }
            catch (CodexAppServerProtocolException) { return; }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A process of the killed tree can hold a file for a moment; the sweep removes what is left.
                if (attempt == 5) return;
            }
            await Task.Delay(100 * attempt);
        }
    }

    private static async Task ProbeAsync(CodexExecutableIdentity identity, JsonElement tools, string home,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        var token = timeout.Token;
        var profile = CodexVoiceProfile.Prepare(home);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(1);
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var executableLease = identity.OpenValidated();
        await using var client = await CodexAppServerClient.StartProcessAsync(identity.Path,
            ["-c", "model=\"hoverpocket-route-probe\"", "-c", "model_provider=\"hoverpocket_probe\"",
             "-c", "model_providers.hoverpocket_probe.name=\"HoverPocket local verification\"",
             "-c", $"model_providers.hoverpocket_probe.base_url=\"http://127.0.0.1:{port}/v1\"",
             "-c", "model_providers.hoverpocket_probe.wire_api=\"responses\"",
             "-c", "model_providers.hoverpocket_probe.request_max_retries=0",
             "-c", "model_providers.hoverpocket_probe.stream_max_retries=0",
             "-c", "model_providers.hoverpocket_probe.requires_openai_auth=false",
             "app-server", "--stdio"], TimeSpan.FromSeconds(12), token, profile.Environment, profile.Root);
        client.StartReading();
        await client.InitializeAsync(JsonSerializer.SerializeToElement(new
        {
            clientInfo = new { name = "hoverpocket_voice_probe", version = "1" },
            capabilities = new { experimentalApi = true }
        }), token);
        var thread = await client.SendRequestAsync("thread/start", CodexVoiceProfile.ThreadParameters(tools, profile.Root), token);
        if (thread.GetProperty("modelProvider").GetString() != "hoverpocket_probe")
            throw new CodexAppServerProtocolException("voice_tool_route_mismatch");
        var capture = CaptureAsync(listener, token);
        try
        {
            await client.SendRequestAsync("turn/start", JsonSerializer.SerializeToElement(new
            {
                threadId = thread.GetProperty("thread").GetProperty("id").GetString(),
                input = new[] { new { type = "text", text = "Reply with ok.", textElements = Array.Empty<object>() } }
            }), token);
            var request = await capture;
            if (!MatchesTools(request, tools)) throw new CodexAppServerProtocolException("voice_tool_route_mismatch");
        }
        finally
        {
            timeout.Cancel();
            listener.Stop();
            try { await capture; } catch (Exception) { }
        }
    }

    internal static bool MatchesTools(JsonElement request, JsonElement expected)
    {
        if (!request.TryGetProperty("tools", out var actual) || actual.ValueKind != JsonValueKind.Array
            || expected.ValueKind != JsonValueKind.Array || actual.GetArrayLength() != expected.GetArrayLength()) return false;
        var actualNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tool in actual.EnumerateArray())
        {
            if (!tool.TryGetProperty("type", out var type)
                || !tool.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                || !actualNames.Add(name.GetString()!)) return false;
            var definition = expected.EnumerateArray().FirstOrDefault(item => item.GetProperty("name").GetString() == name.GetString());
            if (definition.ValueKind == JsonValueKind.Undefined || type.GetString() != definition.GetProperty("type").GetString()) return false;
            if (type.GetString() == "namespace")
            {
                if (!MatchesTools(tool, definition.GetProperty("tools"))) return false;
            }
            else if (type.GetString() != "function" || !tool.TryGetProperty("parameters", out var parameters)
                || !JsonElement.DeepEquals(parameters, definition.GetProperty("inputSchema"))) return false;
        }
        return expected.EnumerateArray().All(item => actualNames.Contains(item.GetProperty("name").GetString()!));
    }

    private static async Task<JsonElement> CaptureAsync(TcpListener listener, CancellationToken token)
    {
        using var connection = await listener.AcceptTcpClientAsync(token);
        await using var stream = connection.GetStream();
        var header = new List<byte>();
        var single = new byte[1];
        while (true)
        {
            await stream.ReadExactlyAsync(single, token);
            header.Add(single[0]);
            if (header.Count > 32768) throw new CodexAppServerProtocolException("voice_probe_request_invalid");
            if (header.Count >= 4 && header[^4] == 13 && header[^3] == 10 && header[^2] == 13 && header[^1] == 10) break;
        }
        var lines = Encoding.ASCII.GetString(header.ToArray()).Split("\r\n");
        if (lines[0] != "POST /v1/responses HTTP/1.1") throw new CodexAppServerProtocolException("voice_probe_request_invalid");
        var length = 0;
        foreach (var line in lines.Skip(1))
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                _ = int.TryParse(line[15..].Trim(), out length);
        if (length <= 0 || length > 2 * 1024 * 1024) throw new CodexAppServerProtocolException("voice_probe_request_invalid");
        var body = new byte[length];
        await stream.ReadExactlyAsync(body, token);
        using var document = JsonDocument.Parse(body);
        const string response = "event: response.completed\ndata: {\"type\":\"response.completed\",\"response\":{\"id\":\"hp-local-probe\",\"object\":\"response\",\"status\":\"completed\",\"output\":[],\"usage\":{\"input_tokens\":0,\"output_tokens\":0,\"total_tokens\":0}}}\n\n";
        var payload = Encoding.UTF8.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/event-stream\r\nContent-Length: {Encoding.UTF8.GetByteCount(response)}\r\nConnection: close\r\n\r\n{response}");
        await stream.WriteAsync(payload, token);
        return document.RootElement.Clone();
    }
}
