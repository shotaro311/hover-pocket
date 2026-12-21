using System.Diagnostics;
using System.Globalization;

namespace HoverPocket.Shell.Providers.PcMonitor;

internal sealed class PcMonitorSampler : IDisposable
{
    internal const int DefaultIntervalMs = 1000;
    private static readonly TimeSpan IdleReleaseTimeout = TimeSpan.FromSeconds(60);

    private readonly object _sync = new();
    private readonly SystemMetricsReader _systemMetrics = new();
    private readonly CpuPowerReader _cpuPower = new();
    private readonly NvmlGpuReader _nvmlGpu = new();
    private readonly System.Threading.Timer _idleTimer;
    private long _lastSampleTimestamp;
    private long _sampleCount;
    private bool _disposed;

    internal long SampleCount => Interlocked.Read(ref _sampleCount);

    public PcMonitorSampler()
    {
        _idleTimer = new System.Threading.Timer(OnIdleTimeout, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public PcMonitorSample Sample()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            var (cpuUsage, memory) = _systemMetrics.Read();
            var cpuPowerWatts = _cpuPower.ReadWatts();
            var (gpus, gpuAvailable) = _nvmlGpu.Read();

            _lastSampleTimestamp = Stopwatch.GetTimestamp();
            _idleTimer.Change(IdleReleaseTimeout, Timeout.InfiniteTimeSpan);
            Interlocked.Increment(ref _sampleCount);

            return new PcMonitorSample(
                DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
                DefaultIntervalMs,
                new PcMonitorCpuSample(cpuUsage, cpuPowerWatts),
                memory,
                gpus,
                gpuAvailable);
        }
    }

    internal void ReleaseResources()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _idleTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            ReleaseResourcesLocked();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _idleTimer.Dispose();
            ReleaseResourcesLocked();
            _cpuPower.Dispose();
            _nvmlGpu.Dispose();
        }
    }

    private void OnIdleTimeout(object? state)
    {
        _ = state;
        lock (_sync)
        {
            if (_disposed || _lastSampleTimestamp == 0)
            {
                return;
            }

            if (Stopwatch.GetElapsedTime(_lastSampleTimestamp) < IdleReleaseTimeout)
            {
                return;
            }

            ReleaseResourcesLocked();
        }
    }

    private void ReleaseResourcesLocked()
    {
        _lastSampleTimestamp = 0;
        _systemMetrics.Reset();
        _cpuPower.Release();
        _nvmlGpu.Release();
    }
}
