namespace HoverPocket.Shell.Providers.PcMonitor;

internal sealed record PcMonitorSample(
    string SampledAt,
    int IntervalMs,
    PcMonitorCpuSample Cpu,
    PcMonitorMemorySample? Memory,
    IReadOnlyList<PcMonitorGpuSample> Gpus,
    bool GpuAvailable,
    IReadOnlyList<PcMonitorDriveSample> Drives,
    PcMonitorSystemPowerSample? SystemPower)
{
    public bool PanelOpen { get; init; } = true;
}

internal sealed record PcMonitorCpuSample(
    double? UsagePercent,
    double? PowerWatts);

internal sealed record PcMonitorMemorySample(
    ulong UsedBytes,
    ulong TotalBytes);

internal sealed record PcMonitorGpuSample(
    string Name,
    double? UsagePercent,
    double? PowerWatts,
    double? PowerLimitWatts,
    ulong? MemoryUsedBytes,
    ulong? MemoryTotalBytes,
    bool DrivesMainDisplay);

internal sealed record PcMonitorDriveSample(
    string Name,
    string? Label,
    long TotalBytes,
    long FreeBytes);

internal sealed record PcMonitorSystemPowerSample(
    double TotalWatts,
    double MeasuredWatts);
