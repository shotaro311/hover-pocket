using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace HoverPocket.Shell.Providers.AiUsage;

internal static class AiUsageLinks
{
    internal const string OpenAiBilling = "https://platform.openai.com/settings/organization/billing/overview";
    internal sealed record Destination(string Url, string? AppId = null, bool Antigravity = false);

    internal static Destination Resolve(string service, string section)
    {
        if (section is not ("plan" or "balance")) throw new ArgumentException("ai_usage_section_invalid");
        return service switch
        {
            AiUsageServiceIds.Codex when section == "balance" => new("https://chatgpt.com/codex/settings/usage"),
            AiUsageServiceIds.Codex => new("https://chatgpt.com/codex", "OpenAI.Codex_2p2nqsd0c76g0!App"),
            AiUsageServiceIds.Claude => new("https://claude.ai/", "Claude_pzs8sxrjxfjjc!Claude"),
            AiUsageServiceIds.ClaudeApi => new("https://platform.claude.com/spending/billing"),
            AiUsageServiceIds.OpenAiApi => new(OpenAiBilling),
            AiUsageServiceIds.Gemini => new("https://gemini.google.com/app"),
            AiUsageServiceIds.Antigravity => new("https://antigravity.google/", Antigravity: true),
            AiUsageServiceIds.Colab => new("https://colab.research.google.com/signup"),
            AiUsageServiceIds.Muse => new("https://muse.ai/", "Facebook.Muse_8xx8rvfyw5nnt!App"),
            _ => throw new ArgumentException("ai_usage_service_invalid")
        };
    }

    internal static bool Open(Destination target, Func<string, int> activate, Func<bool> startIde, Action<string> browse)
    {
        try
        {
            if (target.AppId is { } app && activate(app) >= 0) return true;
            if (target.Antigravity && startIde()) return true;
        }
        catch (Exception) { /* A broken or missing installation still has a web destination. */ }
        try
        {
            browse(target.Url);
            return true;
        }
        catch (Exception) { return false; }
    }

    internal static bool Launch(Destination target) => Open(target, Activate, StartIde,
        url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose());

    private static bool StartIde()
    {
        const string uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{AA73B3E3-C6C8-45C8-B1DC-4AE56C751432}_is1";
        using var key = Registry.CurrentUser.OpenSubKey(uninstall);
        var folder = key?.GetValue("InstallLocation") as string;
        if (string.IsNullOrWhiteSpace(folder))
            folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Antigravity IDE");
        if (!Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal)) return false;
        var path = Path.Combine(folder, "Antigravity IDE.exe");
        if (!File.Exists(path)) return false;
        // Without this option a running IDE opens one more empty window on every click.
        using var process = Process.Start(new ProcessStartInfo(path, "--reuse-window") { UseShellExecute = false, WorkingDirectory = folder });
        return process is not null;
    }

    private static int Activate(string appId)
    {
        var type = Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"), throwOnError: true)!;
        var manager = (IApplicationActivationManager)Activator.CreateInstance(type)!;
        try
        {
            const uint AsfwAny = uint.MaxValue, AoNoErrorUi = 2;
            AllowSetForegroundWindow(AsfwAny);
            return manager.ActivateApplication(appId, null, AoNoErrorUi, out _);
        }
        finally { Marshal.ReleaseComObject(manager); }
    }

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig]
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId,
            [MarshalAs(UnmanagedType.LPWStr)] string? arguments, uint options, out uint processId);
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
