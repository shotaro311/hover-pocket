using System.Globalization;
using HoverPocket.Shell.Configuration;
using HoverPocket.Shell.Verification;

namespace HoverPocket.Shell.Providers.PcMonitor;

internal sealed class PcMonitorVerifier
{
    private const double BytesPerGiB = 1024d * 1024d * 1024d;
    private readonly List<string> _failures = [];

    public int Run()
    {
        VerifyProviderRegistration();
        VerifyCpuUsageMath();
        VerifyEnergyMeterMath();
        VerifyVramValidity();
        VerifyDriveTargets();
        VerifyPciMatching();
        VerifyMemoryModules();
        VerifySystemPower();
        var liveSummary = VerifyLiveSampler();

        if (_failures.Count == 0)
        {
            VerifyConsole.WriteLine($"PASS pc-monitor: {liveSummary}");
            return 0;
        }

        VerifyConsole.WriteLine($"FAIL pc-monitor: {string.Join("; ", _failures)}");
        return 1;
    }

    private void VerifyProviderRegistration()
    {
        var registry = ProviderRegistry.CreateDefault();
        if (registry.Find("pc-monitor") is not { Icon: "activity" })
        {
            _failures.Add("provider registry: pc-monitor is missing from default providers");
        }

        var existingIds = registry.ProviderIds
            .Where(id => !string.Equals(id, "pc-monitor", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var existingSettings = UserSettingsStore.CreateDefault(existingIds);
        var normalized = UserSettingsStore.Normalize(existingSettings, registry.ProviderIds);
        var pcMonitorIndex = normalized.ProviderOrder.FindIndex(
            id => string.Equals(id, "pc-monitor", StringComparison.OrdinalIgnoreCase));
        var lastExistingIndex = existingIds.Count > 0
            ? existingIds.Max(id => normalized.ProviderOrder.FindIndex(
                item => string.Equals(item, id, StringComparison.OrdinalIgnoreCase)))
            : -1;
        if (pcMonitorIndex < 0
            || pcMonitorIndex <= lastExistingIndex
            || !normalized.ProviderVisibility.TryGetValue("pc-monitor", out var visible)
            || !visible)
        {
            _failures.Add("settings normalize: pc-monitor was not appended after existing providers as visible");
        }
    }

    private void VerifyCpuUsageMath()
    {
        // Kernel includes idle: idleDelta=50, kernelDelta=100, userDelta=100 -> total=200, busy=150 -> 75%.
        var case1 = SystemMetricsReader.CalculateCpuUsagePercent(100, 200, 100, 150, 300, 200);
        if (case1 is null || Math.Abs(case1.Value - 75d) > 0.001)
        {
            _failures.Add($"cpu math 75% case returned {case1?.ToString(CultureInfo.InvariantCulture) ?? "null"}");
        }

        // All idle: idleDelta=100, kernelDelta=100, userDelta=0 -> total=100, busy=0 -> 0%.
        var case2 = SystemMetricsReader.CalculateCpuUsagePercent(100, 100, 50, 200, 200, 50);
        if (case2 is null || Math.Abs(case2.Value - 0d) > 0.001)
        {
            _failures.Add($"cpu math 0% case returned {case2?.ToString(CultureInfo.InvariantCulture) ?? "null"}");
        }

        // Fully busy: idleDelta=0, kernelDelta=150, userDelta=150 -> total=300, busy=300 -> 100%.
        var case3 = SystemMetricsReader.CalculateCpuUsagePercent(100, 200, 100, 100, 350, 250);
        if (case3 is null || Math.Abs(case3.Value - 100d) > 0.001)
        {
            _failures.Add($"cpu math 100% case returned {case3?.ToString(CultureInfo.InvariantCulture) ?? "null"}");
        }

        // Idle delta larger than total delta clamps to 0%.
        var clamped = SystemMetricsReader.CalculateCpuUsagePercent(100, 200, 100, 300, 250, 100);
        if (clamped is null || Math.Abs(clamped.Value - 0d) > 0.001)
        {
            _failures.Add($"cpu math clamp case returned {clamped?.ToString(CultureInfo.InvariantCulture) ?? "null"}");
        }

        // Counter rollback returns null instead of underflowing.
        var rollback = SystemMetricsReader.CalculateCpuUsagePercent(200, 300, 100, 150, 300, 100);
        if (rollback is not null)
        {
            _failures.Add($"cpu math rollback case returned {rollback.Value.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    private void VerifyEnergyMeterMath()
    {
        if (!CpuPowerReader.IsPackagePowerInstance("RAPL_Package0_PKG")
            || !CpuPowerReader.IsPackagePowerInstance("RAPL_Package1_PKG"))
        {
            _failures.Add("energy meter filter rejected valid RAPL_Package<N>_PKG instance");
        }

        foreach (var excluded in new[]
        {
            "RAPL_Package0_PP0",
            "RAPL_Package0_PP1",
            "_Total",
            "RAPL_Package0_DRAM",
            "RAPL_Package_PKG",
            string.Empty,
            null
        })
        {
            if (CpuPowerReader.IsPackagePowerInstance(excluded))
            {
                _failures.Add($"energy meter filter accepted excluded instance '{excluded ?? "null"}'");
            }
        }

        var summed = CpuPowerReader.ComputePackagePowerWatts(
        [
            ("RAPL_Package0_PKG", 80_000d),
            ("RAPL_Package1_PKG", 45_500d),
            ("RAPL_Package0_PP0", 50_000d),
            ("_Total", 999_000d),
            ("RAPL_Package0_DRAM", 12_000d)
        ]);
        if (summed is null || Math.Abs(summed.Value - 125.5d) > 0.001)
        {
            _failures.Add($"energy meter mW->W sum returned {summed?.ToString(CultureInfo.InvariantCulture) ?? "null"}");
        }

        if (CpuPowerReader.ComputePackagePowerWatts([("RAPL_Package0_PKG", 0d)]) is not null)
        {
            _failures.Add("energy meter did not return null for 0 mW");
        }

        if (CpuPowerReader.ComputePackagePowerWatts([("RAPL_Package0_PKG", -100d)]) is not null)
        {
            _failures.Add("energy meter did not return null for negative mW");
        }

        if (CpuPowerReader.ComputePackagePowerWatts([("_Total", 120_000d)]) is not null)
        {
            _failures.Add("energy meter included _Total");
        }
    }

    private void VerifyVramValidity()
    {
        if (!NvmlGpuReader.IsValidMemoryReading(17_100_000_000UL, 12_670_000_000UL, 4_430_000_000UL, 0UL))
        {
            _failures.Add("vram validity rejected normal reading");
        }

        if (NvmlGpuReader.IsValidMemoryReading(17_100_000_000UL, 18_000_000_000UL, 0UL))
        {
            _failures.Add("vram validity accepted used > total");
        }

        if (NvmlGpuReader.IsValidMemoryReading(0UL, 0UL, 0UL))
        {
            _failures.Add("vram validity accepted total == 0");
        }

        if (NvmlGpuReader.IsValidMemoryReading(1_000UL, 500UL, 1_200UL))
        {
            _failures.Add("vram validity accepted free > total");
        }
    }

    private void VerifyDriveTargets()
    {
        if (!StorageReader.IsLocalVolumeTarget(@"\Device\HarddiskVolume2")
            || !StorageReader.IsLocalVolumeTarget(@"\Device\Harddisk1\DP(1)0-0+5")
            || StorageReader.IsLocalVolumeTarget(@"\Device\Volume{1234}")
            || StorageReader.IsLocalVolumeTarget(@"\??\C:\x")
            || StorageReader.IsLocalVolumeTarget(null)
            || StorageReader.IsLocalVolumeTarget(string.Empty))
        {
            _failures.Add("storage: incorrect local volume filter");
        }
    }

    private void VerifyPciMatching()
    {
        var pci = new PciAddress(0, 2, 3);
        var segmented = new PciAddress(4, 2, 3);
        if (!pci.Matches(2, 3) || pci.Matches(0x84, 3) || pci.Matches(2, 4)
            || !segmented.Matches(0x402, 3) || segmented.Matches(2, 3) || pci.Matches(0x402, 3))
        {
            _failures.Add("display: incorrect PCI segment/bus/device matching");
        }
    }

    private void VerifyMemoryModules()
    {
        var table = new List<byte>();
        foreach (var size in new ushort[] { 0x7FFF, 0, 0xFFFF, 0 })
        {
            var slot = new byte[0x28];
            slot[0] = 17;
            slot[1] = (byte)slot.Length;
            BitConverter.TryWriteBytes(slot.AsSpan(0x0C), size);
            slot[0x0E] = 0x09;
            slot[0x12] = 0x22;
            BitConverter.TryWriteBytes(slot.AsSpan(0x26), (ushort)1400);
            table.AddRange(slot);
            table.AddRange([65, 0, 0]);
        }

        var modules = MemoryModuleReader.Parse(table.ToArray());
        if (modules.Count != 2 || modules.Any(module => module != new MemoryModule(ModuleKind.Ddr5Dimm, 1400)))
        {
            _failures.Add("SMBIOS: wrong populated slot count, type or voltage");
        }

        if (MemoryModuleReader.Parse([]).Count != 0
            || MemoryModuleReader.Parse([17, 4, 0, 0, 0, 0]).Count != 0
            || MemoryModuleReader.Parse([17, 0x28, 0, 0]).Count != 0
            || MemoryModuleReader.Parse(table.GetRange(0, 42).ToArray()).Count != 0)
        {
            _failures.Add("SMBIOS: accepted an empty, short or unterminated record");
        }
    }

    private void VerifySystemPower()
    {
        var cpu = new PcMonitorCpuSample(10, 58.5);
        var first = new PcMonitorGpuSample("GPU 1", null, 20.2, null, null, null, true);
        var second = first with { Name = "GPU 2", PowerWatts = 9.6, DrivesMainDisplay = false };
        var module = new MemoryModule(ModuleKind.Ddr5Dimm, 1400);
        DiskKind[] disks = [DiskKind.Nvme, DiskKind.Nvme, DiskKind.Nvme, DiskKind.SataSsd, DiskKind.UsbSsd];
        var estimate = SystemPowerEstimator.Estimate(cpu, [first, second], true, [module, module], disks);
        // DC = 64.35 + 29.8 + 4.5 + 6.5 + 20 = 125.15 W. AC = 138.126 W.
        if (estimate is null || Math.Abs(estimate.TotalWatts - 138.126) > 0.001 || Math.Abs(estimate.MeasuredWatts - 88.3) > 0.001)
        {
            _failures.Add($"power: unexpected wall/measured estimate {estimate}");
        }

        if (SystemPowerEstimator.Estimate(cpu with { PowerWatts = null }, [], true, [], null) is not null
            || SystemPowerEstimator.Estimate(cpu, [], false, [], null) is not null
            || SystemPowerEstimator.Estimate(cpu, [first, second with { PowerWatts = null }], true, [], disks) is not null)
        {
            _failures.Add("power: estimated with missing power or a battery");
        }

        var fallback = SystemPowerEstimator.Estimate(cpu, [], true, [], null);
        var known = SystemPowerEstimator.Estimate(cpu, [], true, [default, default], [DiskKind.Nvme]);
        if (fallback is null || fallback.MeasuredWatts != cpu.PowerWatts || fallback != known)
        {
            _failures.Add("power: no GPU, unknown memory or pending storage fallback failed");
        }
    }

    private string VerifyLiveSampler()
    {
        try
        {
            using var sampler = new PcMonitorSampler();
            _ = sampler.Sample();
            Thread.Sleep(1100);
            var second = sampler.Sample();
            for (var retry = 0; second.Drives.Count == 0 && retry < 4; retry++)
            {
                Thread.Sleep(1000);
                second = sampler.Sample();
            }

            var systemDrive = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\');
            if (!second.Drives.Any(drive => string.Equals(drive.Name, systemDrive, StringComparison.OrdinalIgnoreCase)))
            {
                _failures.Add("live sample: system drive missing");
            }

            foreach (var drive in second.Drives)
            {
                if (drive.Name.Length != 2 || !char.IsAsciiLetterUpper(drive.Name[0]) || drive.Name[1] != ':'
                    || drive.TotalBytes <= 0 || drive.FreeBytes < 0 || drive.FreeBytes > drive.TotalBytes)
                {
                    _failures.Add($"live sample: invalid drive {drive.Name} {drive.FreeBytes}/{drive.TotalBytes}");
                }
            }

            if (second.Gpus.Count(gpu => gpu.DrivesMainDisplay) > 1)
            {
                _failures.Add("live sample: multiple GPUs driving the main display");
            }

            if (second.SystemPower is { } estimate && !(estimate.TotalWatts > estimate.MeasuredWatts && estimate.MeasuredWatts > 0))
            {
                _failures.Add($"live sample: invalid system power {estimate}");
            }

            if (second.Memory is null || second.Memory.TotalBytes == 0 || second.Memory.UsedBytes > second.Memory.TotalBytes)
            {
                _failures.Add("live sample: invalid memory reading");
            }

            if (second.Cpu.UsagePercent is null || second.Cpu.UsagePercent is < 0d or > 100d)
            {
                _failures.Add($"live sample: invalid cpu usage {second.Cpu.UsagePercent?.ToString(CultureInfo.InvariantCulture) ?? "null"}");
            }

            if (second.Cpu.PowerWatts is { } cpuPower && (cpuPower <= 0d || cpuPower >= 1500d))
            {
                _failures.Add($"live sample: out-of-range cpu power {cpuPower.ToString(CultureInfo.InvariantCulture)}W");
            }

            foreach (var gpu in second.Gpus)
            {
                if (string.IsNullOrWhiteSpace(gpu.Name))
                {
                    _failures.Add("live sample: gpu name was empty");
                }

                if (gpu.UsagePercent is { } gpuUsage && gpuUsage is < 0d or > 100d)
                {
                    _failures.Add($"live sample: out-of-range gpu usage {gpuUsage.ToString(CultureInfo.InvariantCulture)}%");
                }

                if (gpu.PowerWatts is { } gpuPower && (gpuPower < 0d || gpuPower >= 1500d))
                {
                    _failures.Add($"live sample: out-of-range gpu power {gpuPower.ToString(CultureInfo.InvariantCulture)}W");
                }

                if (gpu.MemoryUsedBytes is { } used && gpu.MemoryTotalBytes is { } total
                    && (total == 0 || used > total))
                {
                    _failures.Add($"live sample: invalid gpu vram {used}/{total}");
                }
            }

            sampler.ReleaseResources();
            var afterRelease = sampler.Sample();
            if (afterRelease.Memory is null || afterRelease.Memory.TotalBytes == 0 || afterRelease.Memory.UsedBytes > afterRelease.Memory.TotalBytes)
            {
                _failures.Add("live sample after release: invalid memory reading");
            }

            var cpuText = second.Cpu.UsagePercent is { } cpu
                ? $"{Math.Round(cpu).ToString("0", CultureInfo.InvariantCulture)}%"
                : "n/a";
            var memText = second.Memory is { } mem
                ? $"{(mem.UsedBytes / BytesPerGiB).ToString("0.0", CultureInfo.InvariantCulture)}/{(mem.TotalBytes / BytesPerGiB).ToString("0.0", CultureInfo.InvariantCulture)}GiB"
                : "n/a";
            var powerText = second.Cpu.PowerWatts is { } power
                ? $"{Math.Round(power).ToString("0", CultureInfo.InvariantCulture)}W"
                : "n/a";
            var gpuDetails = second.Gpus.Select((gpu, index) =>
            {
                var usage = gpu.UsagePercent is { } u
                    ? $"{Math.Round(u).ToString("0", CultureInfo.InvariantCulture)}%"
                    : "n/a";
                var gpuPower = gpu.PowerWatts is { } p
                    ? gpu.PowerLimitWatts is { } lim
                        ? $"{Math.Round(p).ToString("0", CultureInfo.InvariantCulture)}/{Math.Round(lim).ToString("0", CultureInfo.InvariantCulture)}W"
                        : $"{Math.Round(p).ToString("0", CultureInfo.InvariantCulture)}W"
                    : "n/a";
                var vram = gpu.MemoryUsedBytes is { } usedBytes && gpu.MemoryTotalBytes is { } totalBytes
                    ? $"{(usedBytes / BytesPerGiB).ToString("0.0", CultureInfo.InvariantCulture)}/{(totalBytes / BytesPerGiB).ToString("0.0", CultureInfo.InvariantCulture)}GiB"
                    : "n/a";
                return $"gpu{index}=[{gpu.Name} util={usage} power={gpuPower} vram={vram}]";
            });
            var gpuSummary = second.Gpus.Count > 0 ? " " + string.Join(" ", gpuDetails) : string.Empty;
            var drives = string.Join(",", second.Drives.Select(drive => drive.Name));
            var main = second.Gpus.FirstOrDefault(gpu => gpu.DrivesMainDisplay)?.Name ?? "n/a";
            var modules = MemoryModuleReader.Modules;
            var moduleText = modules.Count == 0 ? "n/a" : string.Join(",", modules.Select(module =>
                $"{module.Kind}@{(module.VoltageMv is { } mv ? $"{mv}mV" : "n/a")}"));
            var wall = second.SystemPower is { } system
                ? FormattableString.Invariant($"{system.TotalWatts:F1}W measured={system.MeasuredWatts:F1}W")
                : "n/a";
            return $"cpu={cpuText} mem={memText} cpuPower={powerText} gpus={second.Gpus.Count}{gpuSummary}"
                + $" drives=[{drives}] main=[{main}] modules=[{moduleText}] estimated={wall}";
        }
        catch (Exception ex)
        {
            _failures.Add($"live sample threw {ex.GetType().Name}: {ex.Message}");
            return "error";
        }
    }
}
