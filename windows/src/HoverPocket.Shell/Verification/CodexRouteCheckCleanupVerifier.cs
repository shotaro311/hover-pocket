using HoverPocket.Shell.Voice;

namespace HoverPocket.Shell.Verification;

// --verify voice: the tool-route check must not leave a Codex home behind on every launch.
internal static class CodexRouteCheckCleanupVerifier
{
    public static int Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "HoverPocket-RouteChecks-" + Guid.NewGuid().ToString("N"));
        try
        {
            var installed = Task.Run(() => VerifyAsync(root)).GetAwaiter().GetResult();
            VerifyConsole.WriteLine("PASS route-check cleanup: own home removed after passed, failed and still-locked probes; "
                + "abandoned homes swept, recent homes and other entries kept; " + installed);
            return 0;
        }
        catch (Exception exception)
        {
            VerifyConsole.WriteLine("FAIL route-check cleanup: " + exception.Message);
            return 1;
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }
    }

    private static async Task<string> VerifyAsync(string root)
    {
        var ownRoot = Path.Combine(root, "own");
        var homes = new List<string>();
        for (var run = 0; run < 3; run++)
            await CodexVoiceToolRouteProbe.InThrowawayHomeAsync(ownRoot, home =>
            {
                homes.Add(home);
                WriteCodexHome(home);
                return Task.CompletedTask;
            });
        var failureKept = false;
        try
        {
            await CodexVoiceToolRouteProbe.InThrowawayHomeAsync(ownRoot, home =>
            {
                homes.Add(home);
                WriteCodexHome(home);
                throw new CodexAppServerProtocolException("voice_tool_route_mismatch");
            });
        }
        catch (CodexAppServerProtocolException exception) when (exception.Code == "voice_tool_route_mismatch")
        {
            failureKept = true;
        }
        Require(failureKept, "a failed probe keeps its own error");
        Require(homes.Distinct().Count() == 4 && Entries(ownRoot) == 0, "own homes removed after each probe");

        // A file still open at cleanup neither changes the probe result nor survives a later sweep.
        FileStream? held = null;
        try
        {
            await CodexVoiceToolRouteProbe.InThrowawayHomeAsync(ownRoot, home =>
            {
                homes.Add(home);
                WriteCodexHome(home);
                held = new FileStream(Path.Combine(home, "state_5.sqlite"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return Task.CompletedTask;
            });
            Require(Directory.Exists(homes[^1]), "a locked home is left for the sweep");
        }
        finally
        {
            held?.Dispose();
        }
        CodexVoiceToolRouteProbe.RemoveAbandonedHomes(ownRoot, DateTime.UtcNow.AddHours(2), CodexVoiceToolRouteProbe.AbandonedHomeAge);
        Require(Entries(ownRoot) == 0, "the released home is swept later");

        // Builds before this cleanup left one home per launch: old ones go, recent ones may belong to a running probe.
        var sweepRoot = Path.Combine(root, "sweep");
        var now = DateTime.UtcNow;
        var abandoned = Enumerable.Range(0, 3).Select(_ => Path.Combine(sweepRoot, Guid.NewGuid().ToString("N"))).ToList();
        foreach (var home in abandoned)
        {
            WriteCodexHome(home);
            Directory.SetCreationTimeUtc(home, now.AddDays(-2));
        }
        var recent = Path.Combine(sweepRoot, Guid.NewGuid().ToString("N"));
        WriteCodexHome(recent);
        Directory.SetCreationTimeUtc(recent, now.AddMinutes(-5));
        var other = Path.Combine(sweepRoot, "keep");
        Directory.CreateDirectory(other);
        Directory.SetCreationTimeUtc(other, now.AddDays(-2));
        File.WriteAllText(Path.Combine(sweepRoot, "keep.txt"), "keep");
        CodexVoiceToolRouteProbe.RemoveAbandonedHomes(sweepRoot, now, CodexVoiceToolRouteProbe.AbandonedHomeAge);
        Require(abandoned.All(home => !Directory.Exists(home)), "abandoned homes swept");
        Require(Directory.Exists(recent) && Directory.Exists(other) && File.Exists(Path.Combine(sweepRoot, "keep.txt")),
            "recent homes and other entries kept");
        CodexVoiceToolRouteProbe.RemoveAbandonedHomes(Path.Combine(root, "missing"), now, CodexVoiceToolRouteProbe.AbandonedHomeAge);

        // CI has no installed codex.exe; on a PC that has one, the real probe must leave nothing behind either.
        var identity = CodexExecutableResolver.Resolve();
        if (identity is null) return "installed Codex: skipped (codex.exe not found)";
        var installedRoot = Path.Combine(root, "installed");
        var outcomes = new List<string>();
        for (var run = 0; run < 2; run++)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try
            {
                await CodexVoiceToolRouteProbe.VerifyAsync(identity, new CodexChatVerifier.TestTools().Definitions,
                    installedRoot, timeout.Token);
                outcomes.Add("passed");
            }
            catch (Exception exception)
            {
                outcomes.Add(exception is CodexAppServerProtocolException protocol ? protocol.Code : exception.GetType().Name);
            }
        }
        Require(Entries(installedRoot) == 0, "the installed Codex probe left a home (" + string.Join(", ", outcomes) + ")");
        return "installed Codex probe x2 (" + string.Join(", ", outcomes) + ") left 0 homes";
    }

    // What a Codex app-server run leaves in its home: SQLite with WAL, bundled skills, arg0 helpers, sandbox log.
    private static void WriteCodexHome(string home)
    {
        CodexVoiceProfile.Prepare(home);
        foreach (var file in new[]
        {
            "state_5.sqlite", "state_5.sqlite-wal", "logs_2.sqlite", "installation_id",
            Path.Combine("skills", ".system", "imagegen", "SKILL.md"),
            Path.Combine("tmp", "arg0-windows", "codex-arg0verify", ".lock"),
            Path.Combine(".sandbox", "sandbox.log")
        })
        {
            var path = Path.Combine(home, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "fixture");
        }
    }

    private static int Entries(string directory) =>
        Directory.Exists(directory) ? Directory.EnumerateFileSystemEntries(directory).Count() : 0;

    private static void Require(bool valid, string name)
    {
        if (!valid) throw new InvalidOperationException(name);
    }
}
