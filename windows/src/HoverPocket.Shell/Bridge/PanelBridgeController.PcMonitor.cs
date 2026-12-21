using System.Text.Json;
using HoverPocket.Shell.Providers.PcMonitor;

namespace HoverPocket.Shell.Bridge;

internal sealed partial class PanelBridgeController
{
    private readonly PcMonitorSampler _pcMonitorSampler = new();

    internal long PcMonitorSampleCountForVerify => _pcMonitorSampler.SampleCount;

    private void RegisterPcMonitor(
        Action<string, Func<JsonElement?, CancellationToken, Task<object?>>> register,
        BridgeSurface surface)
    {
        if (surface != BridgeSurface.Panel)
        {
            return;
        }

        register("pcMonitor.sample", async (_, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(PanelBridgeController));
            }

            var sample = await Task.Run(() => _pcMonitorSampler.Sample(), cancellationToken);
            return sample with { PanelOpen = _panelOpen };
        });
    }
}
