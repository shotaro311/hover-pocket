namespace HoverPocket.Shell.Providers.PcMonitor;

internal static class SystemPowerEstimator
{
    private const double CpuSupplyFactor = 1.10; // CPU voltage regulator losses.
    private const double BoardAndCoolingWatts = 12 + 8; // Windows cannot enumerate all fans and coolers.
    // Approximate AC losses from Cybenetics' NZXT C850 (80 PLUS Gold, 115 V) measurements.
    private const double FixedLossWatts = 8.5;
    private const double LinearLoss = 0.022;
    private const double QuadraticLoss = 0.00011;

    private const int AssumedModuleCount = 2;
    private const int StandardDdr5VoltageMv = 1200;
    private static readonly (double Idle, double Active) HighVoltageDdr5 = (2.0, 4.5);
    private static readonly (double Idle, double Active) Ddr5 = (1.5, 2.5);
    private static readonly (double Idle, double Active) Ddr4OrUnknown = (1.0, 3.0);
    private static readonly (double Idle, double Active) SoDimm = (0.7, 2.3);

    // Typical per-disk watts. Transient activity is below the model's precision.
    private const double NvmeWatts = 1.5;
    private const double SataSsdWatts = 0.5;
    private const double SataHddWatts = 5.0;
    private const double UsbSsdWatts = 1.5;
    private const double UsbHddOrUnknownWatts = 2.0;

    internal static PcMonitorSystemPowerSample? Estimate(
        PcMonitorCpuSample cpu,
        IReadOnlyList<PcMonitorGpuSample> gpus,
        bool batteryAbsent,
        IReadOnlyList<MemoryModule> modules,
        IReadOnlyList<DiskKind>? disks)
    {
        if (!batteryAbsent || cpu.PowerWatts is not { } package || !double.IsFinite(package) || package <= 0)
        {
            return null;
        }

        var gpuWatts = 0d;
        foreach (var gpu in gpus)
        {
            if (gpu.PowerWatts is not { } watts || !double.IsFinite(watts) || watts < 0)
            {
                return null;
            }

            gpuWatts += watts;
        }

        var load = Math.Clamp((cpu.UsagePercent ?? 0) / 100, 0, 1);
        // A running PC must have memory even when firmware reports no modules.
        var memoryWatts = modules.Count == 0
            ? AssumedModuleCount * ModuleWatts(default, load)
            : modules.Sum(module => ModuleWatts(module, load));
        var diskWatts = disks is null ? NvmeWatts : disks.Sum(DiskWatts);
        var dc = package * CpuSupplyFactor + gpuWatts + memoryWatts + diskWatts + BoardAndCoolingWatts;
        var wall = dc + FixedLossWatts + LinearLoss * dc + QuadraticLoss * dc * dc;
        return new PcMonitorSystemPowerSample(wall, package + gpuWatts);
    }

    private static double ModuleWatts(MemoryModule module, double load)
    {
        var (idle, active) = module.Kind switch
        {
            ModuleKind.Ddr5Dimm when module.VoltageMv > StandardDdr5VoltageMv => HighVoltageDdr5,
            ModuleKind.Ddr5Dimm => Ddr5,
            ModuleKind.SoDimm => SoDimm,
            _ => Ddr4OrUnknown
        };
        return idle + (active - idle) * load;
    }

    private static double DiskWatts(DiskKind kind) => kind switch
    {
        DiskKind.Nvme => NvmeWatts,
        DiskKind.SataSsd => SataSsdWatts,
        DiskKind.SataHdd => SataHddWatts,
        DiskKind.UsbSsd => UsbSsdWatts,
        _ => UsbHddOrUnknownWatts
    };
}
