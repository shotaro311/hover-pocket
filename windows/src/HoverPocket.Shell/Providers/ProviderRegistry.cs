namespace HoverPocket.Shell.Providers;

internal sealed class ProviderRegistry
{
    private readonly IReadOnlyList<ProviderDescriptor> _providers;

    private ProviderRegistry(IReadOnlyList<ProviderDescriptor> providers)
    {
        _providers = providers;
    }

    public IReadOnlyList<ProviderDescriptor> Providers => _providers;

    public IReadOnlyList<string> ProviderIds => _providers.Select(provider => provider.Id).ToArray();

    public static ProviderRegistry CreateDefault()
    {
        return new ProviderRegistry(
        [
            new ProviderDescriptor(
                "controls",
                "Controls",
                "controls",
                "Display, volume, and media",
                "Adjust supported display brightness, system volume, mute, and the active Windows media session."),
            new ProviderDescriptor(
                "calculator",
                "Calculator",
                "calculator",
                "Decimal calculator",
                "Four operations, decimal input, percent, sign toggle, backspace, AC, and copy."),
            new ProviderDescriptor(
                "calendar",
                "Calendar",
                "calendar",
                "Google Calendar",
                "Connect with loopback OAuth, view a 42-day month grid, and add, edit, or delete events."),
            new ProviderDescriptor(
                "today-focus",
                "Today Focus",
                "target",
                "Focus on today's calendar",
                "Select an event, start a Timer, and save the purpose to Sticky Notes through one approved workflow.",
                DefaultVisible: false),
            new ProviderDescriptor(
                "clipboard",
                "Clipboard",
                "clipboard",
                "Clipboard history",
                "Capture text and PNG-normalized images, preview, favorite, copy, and delete history items."),
            new ProviderDescriptor(
                "sticky",
                "Sticky Notes",
                "note",
                "Board grid provider",
                "Create, edit, color, reorder, archive, delete, undo, and drag notes."),
            new ProviderDescriptor("assets", "Assets", "assets", "Local asset library", "Save, classify, search, and preview images, videos, PDFs, and other files offline."),
            new ProviderDescriptor(
                "timer",
                "Timer",
                "timer",
                "Timer and Pomodoro",
                $"Run up to {Timer.TimerStore.MaxConcurrentTimers} timers and pin up to {Timer.TimerStore.MaxPinnedPresets} presets."),
            new ProviderDescriptor(
                "ai-usage",
                "AI Usage",
                "gauge",
                "AI usage and balances",
                "Check available limits and balances for connected services."),
            new ProviderDescriptor(
                "pc-monitor",
                "PC Monitor",
                "activity",
                "CPU, memory, and GPU monitor",
                "Monitor CPU usage, CPU and NVIDIA GPU power, memory, and VRAM every second."),
            new ProviderDescriptor(
                "capture",
                "Capture",
                "camera",
                "Screenshots and screen recording",
                "Take screenshots, record a region or screen, and choose where captures are saved.")
        ]);
    }

    public ProviderDescriptor? Find(string id)
    {
        return _providers.FirstOrDefault(provider => string.Equals(provider.Id, id, StringComparison.OrdinalIgnoreCase));
    }
}
