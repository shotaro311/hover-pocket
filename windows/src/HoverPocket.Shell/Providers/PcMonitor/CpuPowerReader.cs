using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HoverPocket.Shell.Providers.PcMonitor;

internal sealed class CpuPowerReader : IDisposable
{
    private const string CounterPath = @"\Energy Meter(*)\Power";
    private const uint ErrorSuccess = 0;
    private const uint PdhCStatusValidData = 0x00000000;
    private const uint PdhCStatusNewData = 0x00000001;
    private const uint PdhMoreData = 0x800007D2;
    private const uint PdhFmtDouble = 0x00000200;
    private static readonly long RetryDelayTicks = (long)(30d * Stopwatch.Frequency);

    private nint _query;
    private nint _counter;
    private long _retryAt;
    private bool _disposed;

    public double? ReadWatts()
    {
        if (_disposed)
        {
            return null;
        }

        if (_query == 0)
        {
            var now = Stopwatch.GetTimestamp();
            if (_retryAt != 0 && now < _retryAt)
            {
                return null;
            }

            if (!TryOpen())
            {
                _retryAt = now + RetryDelayTicks;
                return null;
            }

            _retryAt = 0;
        }

        if (Native.PdhCollectQueryData(_query) != ErrorSuccess)
        {
            ReleaseHandle();
            _retryAt = Stopwatch.GetTimestamp() + RetryDelayTicks;
            return null;
        }

        uint bufferSize = 0;
        uint itemCount = 0;
        var status = Native.PdhGetFormattedCounterArrayW(
            _counter,
            PdhFmtDouble,
            ref bufferSize,
            ref itemCount,
            0);
        if (status != PdhMoreData || bufferSize == 0 || itemCount == 0)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal((int)bufferSize);
        try
        {
            status = Native.PdhGetFormattedCounterArrayW(
                _counter,
                PdhFmtDouble,
                ref bufferSize,
                ref itemCount,
                buffer);
            if (status != ErrorSuccess || itemCount == 0)
            {
                return null;
            }

            var itemSize = Marshal.SizeOf<Native.PdhFmtCounterValueItemW>();
            var readings = new List<(string? InstanceName, double ValueMilliwatts)>((int)itemCount);
            for (var index = 0; index < itemCount; index++)
            {
                var item = Marshal.PtrToStructure<Native.PdhFmtCounterValueItemW>(buffer + (index * itemSize));
                if (item.FmtValue.CStatus is not (PdhCStatusValidData or PdhCStatusNewData))
                {
                    continue;
                }

                var name = item.SzName != 0 ? Marshal.PtrToStringUni(item.SzName) : null;
                readings.Add((name, item.FmtValue.DoubleValue));
            }

            return ComputePackagePowerWatts(readings);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Release()
    {
        ReleaseHandle();
        _retryAt = 0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Release();
    }

    internal static bool IsPackagePowerInstance(string? instanceName)
    {
        if (string.IsNullOrEmpty(instanceName))
        {
            return false;
        }

        const string prefix = "RAPL_Package";
        const string suffix = "_PKG";
        if (instanceName.Length <= prefix.Length + suffix.Length
            || !instanceName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || !instanceName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var digits = instanceName.AsSpan(prefix.Length, instanceName.Length - prefix.Length - suffix.Length);
        if (digits.IsEmpty)
        {
            return false;
        }

        foreach (var ch in digits)
        {
            if (ch is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    internal static double? ComputePackagePowerWatts(
        IEnumerable<(string? InstanceName, double ValueMilliwatts)> items)
    {
        var found = false;
        var totalMilliwatts = 0d;
        foreach (var (instanceName, valueMilliwatts) in items)
        {
            if (!IsPackagePowerInstance(instanceName)
                || !double.IsFinite(valueMilliwatts)
                || valueMilliwatts <= 0)
            {
                continue;
            }

            totalMilliwatts += valueMilliwatts;
            found = true;
        }

        if (!found || !double.IsFinite(totalMilliwatts) || totalMilliwatts <= 0)
        {
            return null;
        }

        return totalMilliwatts / 1000d;
    }

    private bool TryOpen()
    {
        try
        {
            if (Native.PdhOpenQueryW(null, 0, out var query) != ErrorSuccess || query == 0)
            {
                return false;
            }

            if (Native.PdhAddEnglishCounterW(query, CounterPath, 0, out var counter) != ErrorSuccess || counter == 0)
            {
                _ = Native.PdhCloseQuery(query);
                return false;
            }

            _query = query;
            _counter = counter;
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return false;
        }
    }

    private void ReleaseHandle()
    {
        if (_query != 0)
        {
            try
            {
                _ = Native.PdhCloseQuery(_query);
            }
            catch
            {
            }

            _query = 0;
            _counter = 0;
        }
    }

    private static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct PdhFmtCounterValueDouble
        {
            internal uint CStatus;
            internal double DoubleValue;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct PdhFmtCounterValueItemW
        {
            internal nint SzName;
            internal PdhFmtCounterValueDouble FmtValue;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        internal static extern uint PdhOpenQueryW(string? szDataSource, nuint dwUserData, out nint phQuery);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        internal static extern uint PdhAddEnglishCounterW(
            nint hQuery,
            string szFullCounterPath,
            nuint dwUserData,
            out nint phCounter);

        [DllImport("pdh.dll")]
        internal static extern uint PdhCollectQueryData(nint hQuery);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        internal static extern uint PdhGetFormattedCounterArrayW(
            nint hCounter,
            uint dwFormat,
            ref uint lpdwBufferSize,
            ref uint lpdwItemCount,
            nint itemBuffer);

        [DllImport("pdh.dll")]
        internal static extern uint PdhCloseQuery(nint hQuery);
    }
}
