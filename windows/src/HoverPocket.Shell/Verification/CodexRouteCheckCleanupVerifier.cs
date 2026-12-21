using System.Diagnostics;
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
                + "the probe entry sweeps abandoned homes; a home in use survives a clock jump; "
                + "recent homes, other entries and junctions kept; " + installed);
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
        Require(await SweptAsync(ownRoot, DateTime.UtcNow.AddHours(2), () => Entries(ownRoot) == 0),
            "the released home is swept later");

        // The entry every probe goes through sweeps what earlier builds left, and removes the probe's own home.
        var entryRoot = Path.Combine(root, "entry");
        var legacy = PlantAbandonedHome(entryRoot);
        string? entryHome = null;
        await CodexVoiceToolRouteProbe.RunAsync(entryRoot, home =>
        {
            entryHome = home;
            WriteCodexHome(home);
            return Task.CompletedTask;
        });
        Require(entryHome is not null && !Directory.Exists(entryHome), "the probe entry removes its own home");
        Require(await GoneAsync(legacy), "the probe entry sweeps abandoned homes");

        // A probe still running is skipped by sweeps in any process, even after the clock jumps forward.
        var leaseRoot = Path.Combine(root, "lease");
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        string? leased = null;
        var running = CodexVoiceToolRouteProbe.InThrowawayHomeAsync(leaseRoot, async home =>
        {
            leased = home;
            WriteCodexHome(home);
            await release.Task;
        });
        try
        {
            CodexVoiceToolRouteProbe.RemoveAbandonedHomes(leaseRoot, DateTime.UtcNow.AddHours(2), CodexVoiceToolRouteProbe.AbandonedHomeAge);
            Require(leased is not null && Directory.Exists(leased), "a home in use survives a sweep after a clock jump");
        }
        finally
        {
            release.TrySetResult();
            await running;
        }
        Require(Entries(leaseRoot) == 0, "a home in use is removed when its probe ends");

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
        Require(await SweptAsync(sweepRoot, now, () => abandoned.All(home => !Directory.Exists(home))), "abandoned homes swept");
        Require(Directory.Exists(recent) && Directory.Exists(other) && File.Exists(Path.Combine(sweepRoot, "keep.txt")),
            "recent homes and other entries kept");
        CodexVoiceToolRouteProbe.RemoveAbandonedHomes(Path.Combine(root, "missing"), now, CodexVoiceToolRouteProbe.AbandonedHomeAge);

        // Junctions are never followed: a linked home stays, and a linked root is not swept at all.
        var target = Path.Combine(root, "link-target");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "keep.txt"), "keep");
        var behindLink = Path.Combine(target, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(behindLink);
        var junctionRoot = Path.Combine(root, "junctions");
        Directory.CreateDirectory(junctionRoot);
        var linkedHome = Path.Combine(junctionRoot, Guid.NewGuid().ToString("N"));
        var linkedRoot = Path.Combine(root, "linked-root");
        try
        {
            await CreateJunctionAsync(linkedHome, target);
            await CreateJunctionAsync(linkedRoot, target);
            var later = DateTime.UtcNow.AddHours(2);
            CodexVoiceToolRouteProbe.RemoveAbandonedHomes(junctionRoot, later, CodexVoiceToolRouteProbe.AbandonedHomeAge);
            Require(Directory.Exists(linkedHome) && File.Exists(Path.Combine(target, "keep.txt")), "a linked home is left alone");
            CodexVoiceToolRouteProbe.RemoveAbandonedHomes(linkedRoot, later, CodexVoiceToolRouteProbe.AbandonedHomeAge);
            Require(Directory.Exists(behindLink), "a linked root is not swept");
        }
        finally
        {
            // Remove the links themselves first: the final recursive delete left the folder holding a junction behind.
            foreach (var link in new[] { linkedHome, linkedRoot })
                try { if (Directory.Exists(link)) Directory.Delete(link); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
        }

        // CI has no installed codex.exe; on a PC that has one, the real probe must leave nothing behind either.
        var identity = CodexExecutableResolver.Resolve();
        if (identity is null) return "installed Codex: skipped (codex.exe not found)";
        var installedRoot = Path.Combine(root, "installed");
        var installedLegacy = PlantAbandonedHome(installedRoot);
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
        Require(await GoneAsync(installedLegacy) && Entries(installedRoot) == 0,
            "the installed Codex probe left a home (" + string.Join(", ", outcomes) + ")");
        return "installed Codex probe x2 (" + string.Join(", ", outcomes) + ") swept the old home and left 0 homes";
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

    // An empty home from an earlier build, two days old; empty, so no virus scanner can hold it.
    private static string PlantAbandonedHome(string probeRoot)
    {
        var home = Path.Combine(probeRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(home);
        Directory.SetCreationTimeUtc(home, DateTime.UtcNow.AddDays(-2));
        return home;
    }

    // The probe entry sweeps in the background.
    private static async Task<bool> GoneAsync(string path)
    {
        for (var waited = 0; Directory.Exists(path); waited += 50)
        {
            if (waited >= 10_000) return false;
            await Task.Delay(50);
        }
        return true;
    }

    // A virus scanner can hold a file it has just seen; a home skipped then waits for a later sweep, so the check retries.
    private static async Task<bool> SweptAsync(string probeRoot, DateTime nowUtc, Func<bool> swept)
    {
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            if (attempt > 1) await Task.Delay(100 * (attempt - 1));
            CodexVoiceToolRouteProbe.RemoveAbandonedHomes(probeRoot, nowUtc, CodexVoiceToolRouteProbe.AbandonedHomeAge);
            if (swept()) return true;
        }
        return false;
    }

    // Junctions need no privilege, so CI can make them too.
    private static async Task CreateJunctionAsync(string link, string target)
    {
        var start = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("junction fixture did not start");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var messages = await Task.WhenAll(output, error);
        var created = process.ExitCode == 0 && Directory.Exists(link)
            && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0;
        Require(created, $"junction fixture created (exit {process.ExitCode}: {string.Join(" ", messages).Trim()})");
    }

    private static int Entries(string directory) =>
        Directory.Exists(directory) ? Directory.EnumerateFileSystemEntries(directory).Count() : 0;

    private static void Require(bool valid, string name)
    {
        if (!valid) throw new InvalidOperationException(name);
    }
}
