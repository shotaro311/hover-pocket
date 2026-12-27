using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace HoverPocket.Shell.Providers.PcMonitor;

internal sealed class NvmlGpuReader : IDisposable
{
    private const uint LoadLibrarySearchSystem32 = 0x00000800;
    private static readonly long ConnectionRetryDelayTicks = (long)(30d * Stopwatch.Frequency);

    private NvmlNativeApi? _api;
    private bool _initialized;
    private bool _reconnect;
    private long _reconnectAt;
    private List<DeviceState> _devices = [];
    private DeviceState? _mainDisplayGpu;
    private long _nextDisplayCheck;
    private bool _disposed;

    /// <summary>Null when NVML could not be asked, so "unknown" is never taken for "no NVIDIA GPU".</summary>
    internal uint? DetectedCount { get; private set; }

    public (IReadOnlyList<PcMonitorGpuSample> Gpus, bool GpuAvailable) Read()
    {
        if (_disposed)
        {
            return ([], false);
        }

        var now = Stopwatch.GetTimestamp();
        if (!_initialized || (_reconnect && now >= _reconnectAt))
        {
            Detect(now);
        }

        if (!_initialized || _devices.Count == 0)
        {
            return ([], false);
        }

        if (now >= _nextDisplayCheck)
        {
            _mainDisplayGpu = _devices.Any(device => device.Pci is not null) && MainDisplayReader.Read() is { } display
                ? _devices.Find(device => device.Pci?.Matches(display.Bus, display.Device) == true)
                : null;
            _nextDisplayCheck = now + 5 * Stopwatch.Frequency;
        }

        var results = new List<PcMonitorGpuSample>(_devices.Count);
        foreach (var device in _devices)
        {
            if (device.Disconnected)
            {
                results.Add(new PcMonitorGpuSample(
                    device.Name,
                    null,
                    null,
                    device.PowerLimitWatts,
                    null,
                    null,
                    false));
                continue;
            }

            var usage = ReadUtilization(device, now);
            var power = ReadPower(device, now);
            var (memoryUsed, memoryTotal) = ReadMemory(device, now);
            results.Add(new PcMonitorGpuSample(
                device.Name,
                usage,
                power,
                device.PowerLimitWatts,
                memoryUsed,
                memoryTotal,
                !device.Disconnected && device == _mainDisplayGpu));
        }

        return (results, results.Count > 0);
    }

    public void Release()
    {
        ShutdownAndUnload();
        DetectedCount = null;
        _devices = [];
        _reconnect = false;
        _reconnectAt = 0;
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

    internal static bool IsValidMemoryReading(ulong totalBytes, ulong usedBytes, ulong freeBytes, ulong? reservedBytes = null)
    {
        if (totalBytes == 0 || usedBytes > totalBytes || freeBytes > totalBytes)
        {
            return false;
        }

        if (reservedBytes is { } reserved && reserved > totalBytes)
        {
            return false;
        }

        return true;
    }

    private void Detect(long now)
    {
        if (_reconnect && now < _reconnectAt)
        {
            return;
        }

        try
        {
            if (_reconnect && _initialized)
            {
                ShutdownAndUnload();
            }

            _api ??= new NvmlNativeApi();
            if (!_initialized)
            {
                var initRc = _api.Init();
                if (initRc is not (0 or 5))
                {
                    DetectedCount = null;
                    ScheduleReconnect(now, unload: true);
                    return;
                }

                _initialized = true;
            }

            var countRc = _api.Count(out var count);
            DetectedCount = countRc == 0 ? count : null;

            if (countRc != 0 || count == 0)
            {
                ScheduleReconnect(now, unload: true);
                return;
            }

            var found = new List<DeviceState>((int)count);
            for (uint index = 0; index < count; index++)
            {
                var handleRc = _api.Handle(index, out var handle);
                if (handleRc != 0 || handle == 0)
                {
                    continue;
                }

                var nameBuilder = new StringBuilder(128);
                var name = _api.Name(handle, nameBuilder, (uint)nameBuilder.Capacity) == 0 && nameBuilder.Length > 0
                    ? nameBuilder.ToString()
                    : "NVIDIA GPU";
                double? powerLimitWatts = null;
                if (_api.PowerLimit is { } powerLimitCall
                    && powerLimitCall(handle, out var limitMw) == 0
                    && limitMw > 0)
                {
                    powerLimitWatts = limitMw / 1000d;
                }

                PciAddress? pci = null;
                if (_api.PciInfo is { } readPci && readPci(handle, out var info) == 0)
                {
                    pci = new PciAddress(info.Domain, info.Bus, info.Device);
                }

                found.Add(new DeviceState(handle, name, powerLimitWatts, pci));
            }

            if (found.Count == 0)
            {
                ScheduleReconnect(now, unload: true);
                return;
            }

            _devices = found;
            _nextDisplayCheck = 0;
            _reconnect = false;
            _reconnectAt = 0;
            if (found.Count < count)
            {
                ScheduleReconnect(now, unload: false);
            }
        }
        catch (Exception ex) when (ex is Win32Exception
            or DllNotFoundException
            or EntryPointNotFoundException
            or BadImageFormatException
            or PlatformNotSupportedException)
        {
            // nvml.dll comes with the NVIDIA driver; a PC without it has no NVIDIA GPU in use.
            DetectedCount = ex is Win32Exception { NativeErrorCode: 126 } ? 0 : null;
            ScheduleReconnect(now, unload: true);
        }
    }

    private double? ReadUtilization(DeviceState device, long now)
    {
        var state = device.Utilization;
        if (state.Unsupported || now < state.RetryAt)
        {
            return null;
        }

        NvmlUtilization util = default;
        var rc = _api!.Util?.Invoke(device.Handle, out util) ?? 3;
        if (rc == 0 && util.Gpu <= 100)
        {
            state.Reset();
            return util.Gpu;
        }

        HandleMetricFailure(device, state, rc == 0 ? 999 : rc, now);
        return null;
    }

    private double? ReadPower(DeviceState device, long now)
    {
        var state = device.Power;
        if (state.Unsupported || now < state.RetryAt)
        {
            return null;
        }

        uint milliwatts = 0;
        var rc = _api!.Power?.Invoke(device.Handle, out milliwatts) ?? 3;
        if (rc == 0)
        {
            state.Reset();
            return milliwatts / 1000d;
        }

        HandleMetricFailure(device, state, rc, now);
        return null;
    }

    private (ulong? UsedBytes, ulong? TotalBytes) ReadMemory(DeviceState device, long now)
    {
        var state = device.Memory;
        if (state.Unsupported || now < state.RetryAt)
        {
            return (null, null);
        }

        var v2 = NvmlMemoryV2.Create();
        var rc = device.LegacyMemory ? 3 : _api!.Memory2?.Invoke(device.Handle, ref v2) ?? 3;
        if (rc == 0)
        {
            if (IsValidMemoryReading(v2.Total, v2.Used, v2.Free, v2.Reserved))
            {
                state.Reset();
                return (v2.Used, v2.Total);
            }

            HandleMetricFailure(device, state, 999, now);
            return (null, null);
        }

        if (rc is 3 or 13 or 25)
        {
            device.LegacyMemory = true;
            NvmlMemoryV1 v1 = default;
            rc = _api!.Memory1?.Invoke(device.Handle, out v1) ?? 3;
            if (rc == 0)
            {
                if (IsValidMemoryReading(v1.Total, v1.Used, v1.Free))
                {
                    state.Reset();
                    return (v1.Used, v1.Total);
                }

                HandleMetricFailure(device, state, 999, now);
                return (null, null);
            }
        }

        HandleMetricFailure(device, state, rc, now);
        return (null, null);
    }

    private void HandleMetricFailure(DeviceState device, MetricRetryState state, int rc, long now)
    {
        if (rc is 3 or 13)
        {
            state.Unsupported = true;
            return;
        }

        if (rc is 1 or 9 or 15 or 18)
        {
            device.Disconnected = true;
            ScheduleReconnect(now, unload: false);
            return;
        }

        state.Failures++;
        var delaySeconds = Math.Min(60d, Math.Pow(2d, Math.Min(state.Failures, 6)));
        state.RetryAt = now + (long)(delaySeconds * Stopwatch.Frequency);
    }

    private void ScheduleReconnect(long now, bool unload)
    {
        if (unload)
        {
            ShutdownAndUnload();
            _devices = [];
        }

        if (!_reconnect || now >= _reconnectAt)
        {
            _reconnectAt = now + ConnectionRetryDelayTicks;
        }

        _reconnect = true;
    }

    private void ShutdownAndUnload()
    {
        if (_initialized && _api is not null)
        {
            try
            {
                _ = _api.Shutdown();
            }
            catch
            {
            }
        }

        _mainDisplayGpu = null;
        _initialized = false;
        _api?.Dispose();
        _api = null;
    }

    private sealed class DeviceState(nint handle, string name, double? powerLimitWatts, PciAddress? pci)
    {
        public PciAddress? Pci { get; } = pci;
        public nint Handle { get; } = handle;
        public string Name { get; } = name;
        public double? PowerLimitWatts { get; } = powerLimitWatts;
        public bool LegacyMemory { get; set; }
        public bool Disconnected { get; set; }
        public MetricRetryState Utilization { get; } = new();
        public MetricRetryState Power { get; } = new();
        public MetricRetryState Memory { get; } = new();
    }

    private sealed class MetricRetryState
    {
        public bool Unsupported { get; set; }
        public int Failures { get; set; }
        public long RetryAt { get; set; }

        public void Reset()
        {
            Failures = 0;
            RetryAt = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemoryV2
    {
        public uint Version;
        public ulong Total;
        public ulong Reserved;
        public ulong Free;
        public ulong Used;

        public static NvmlMemoryV2 Create() => new() { Version = (uint)Marshal.SizeOf<NvmlMemoryV2>() | (2u << 24) };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemoryV1
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    // nvmlPciInfo_t includes a 16-byte legacy bus ID and a trailing 32-byte bus ID.
    [StructLayout(LayoutKind.Explicit, Size = 68)]
    private struct NvmlPciInfo
    {
        [FieldOffset(16)] internal uint Domain;
        [FieldOffset(20)] internal uint Bus;
        [FieldOffset(24)] internal uint Device;
    }

    private sealed class NvmlNativeApi : IDisposable
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int SimpleCall();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int CountCall(out uint count);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int HandleCall(uint index, out nint device);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        internal delegate int TextCall(nint device, StringBuilder text, uint length);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int UIntCall(nint device, out uint value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int UtilCall(nint device, out NvmlUtilization value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Memory2Call(nint device, ref NvmlMemoryV2 value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int Memory1Call(nint device, out NvmlMemoryV1 value);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        internal delegate int PciInfoCall(nint device, out NvmlPciInfo value);

        private nint _library;

        public readonly SimpleCall Init;
        public readonly SimpleCall Shutdown;
        public readonly CountCall Count;
        public readonly HandleCall Handle;
        public readonly TextCall Name;
        public readonly UtilCall? Util;
        public readonly UIntCall? Power;
        public readonly UIntCall? PowerLimit;
        public readonly Memory2Call? Memory2;
        public readonly Memory1Call? Memory1;
        public readonly PciInfoCall? PciInfo;

        public NvmlNativeApi()
        {
            if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            {
                throw new PlatformNotSupportedException("Windows x64 is required for NVML.");
            }

            var libraryPath = Path.Combine(Environment.SystemDirectory, "nvml.dll");
            _library = LoadLibraryExW(libraryPath, 0, LoadLibrarySearchSystem32);
            if (_library == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to load System32 nvml.dll.");
            }

            try
            {
                Init = Required<SimpleCall>("nvmlInit_v2");
                Shutdown = Required<SimpleCall>("nvmlShutdown");
                Count = Required<CountCall>("nvmlDeviceGetCount_v2");
                Handle = Required<HandleCall>("nvmlDeviceGetHandleByIndex_v2");
                Name = Required<TextCall>("nvmlDeviceGetName");
                Util = Optional<UtilCall>("nvmlDeviceGetUtilizationRates");
                Power = Optional<UIntCall>("nvmlDeviceGetPowerUsage");
                PowerLimit = Optional<UIntCall>("nvmlDeviceGetPowerManagementLimit");
                Memory2 = Optional<Memory2Call>("nvmlDeviceGetMemoryInfo_v2");
                Memory1 = Optional<Memory1Call>("nvmlDeviceGetMemoryInfo");
                PciInfo = Optional<PciInfoCall>("nvmlDeviceGetPciInfo_v3");
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private T Required<T>(string name) where T : Delegate =>
            Optional<T>(name) ?? throw new EntryPointNotFoundException(name);

        private T? Optional<T>(string name) where T : Delegate =>
            NativeLibrary.TryGetExport(_library, name, out var pointer)
                ? Marshal.GetDelegateForFunctionPointer<T>(pointer)
                : null;

        public void Dispose()
        {
            if (_library != 0)
            {
                NativeLibrary.Free(_library);
                _library = 0;
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern nint LoadLibraryExW(string fileName, nint file, uint flags);
    }
}
