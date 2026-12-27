using System.Runtime.InteropServices;

namespace HoverPocket.Shell.Providers.PcMonitor;

internal sealed class SystemMetricsReader
{
    private bool _hasPreviousTimes;
    private ulong _previousIdle;
    private ulong _previousKernel;
    private ulong _previousUser;

    public (double? CpuUsagePercent, PcMonitorMemorySample? Memory) Read()
    {
        double? cpuUsage = null;
        if (Native.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            var idleValue = idle.Value;
            var kernelValue = kernel.Value;
            var userValue = user.Value;
            if (_hasPreviousTimes)
            {
                cpuUsage = CalculateCpuUsagePercent(
                    _previousIdle,
                    _previousKernel,
                    _previousUser,
                    idleValue,
                    kernelValue,
                    userValue);
            }

            _previousIdle = idleValue;
            _previousKernel = kernelValue;
            _previousUser = userValue;
            _hasPreviousTimes = true;
        }

        PcMonitorMemorySample? memory = null;
        var status = new Native.MemoryStatus { Length = (uint)Marshal.SizeOf<Native.MemoryStatus>() };
        if (Native.GlobalMemoryStatusEx(ref status) && status.TotalPhysical > 0)
        {
            var used = status.TotalPhysical >= status.AvailablePhysical
                ? status.TotalPhysical - status.AvailablePhysical
                : 0UL;
            memory = new PcMonitorMemorySample(used, status.TotalPhysical);
        }

        return (cpuUsage, memory);
    }

    internal static bool BatteryAbsent() =>
        Native.GetSystemPowerStatus(out var status)
        && status.BatteryFlag != 255 && (status.BatteryFlag & 128) != 0;

    public void Reset()
    {
        _hasPreviousTimes = false;
        _previousIdle = 0;
        _previousKernel = 0;
        _previousUser = 0;
    }

    internal static double? CalculateCpuUsagePercent(
        ulong previousIdle,
        ulong previousKernel,
        ulong previousUser,
        ulong currentIdle,
        ulong currentKernel,
        ulong currentUser)
    {
        if (currentIdle < previousIdle
            || currentKernel < previousKernel
            || currentUser < previousUser)
        {
            return null;
        }

        var idleDelta = currentIdle - previousIdle;
        var kernelDelta = currentKernel - previousKernel;
        var userDelta = currentUser - previousUser;
        // GetSystemTimes reports kernel time inclusive of idle time.
        var totalDelta = kernelDelta + userDelta;
        if (totalDelta == 0)
        {
            return 0d;
        }

        var busyDelta = totalDelta - Math.Min(idleDelta, totalDelta);
        return Math.Clamp(100d * busyDelta / totalDelta, 0d, 100d);
    }

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct PowerStatus
        {
            internal byte AcLineStatus;
            internal byte BatteryFlag;
            internal byte BatteryLifePercent;
            internal byte SystemStatusFlag;
            internal uint BatteryLifeTime;
            internal uint BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetSystemPowerStatus(out PowerStatus status);

        [StructLayout(LayoutKind.Sequential)]
        internal struct FileTime
        {
            internal uint Low;
            internal uint High;
            internal readonly ulong Value => ((ulong)High << 32) | Low;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MemoryStatus
        {
            internal uint Length;
            internal uint MemoryLoad;
            internal ulong TotalPhysical;
            internal ulong AvailablePhysical;
            internal ulong TotalPageFile;
            internal ulong AvailablePageFile;
            internal ulong TotalVirtual;
            internal ulong AvailableVirtual;
            internal ulong AvailableExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    }
}
