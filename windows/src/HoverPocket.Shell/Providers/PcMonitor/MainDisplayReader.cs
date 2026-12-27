using System.Runtime.InteropServices;

namespace HoverPocket.Shell.Providers.PcMonitor;

internal readonly record struct PciAddress(uint Domain, uint Bus, uint Device)
{
    internal bool Matches(uint busNumber, uint deviceNumber) =>
        Domain <= 0xFFFF && Bus <= 0xFF && ((Domain << 8) | Bus) == busNumber && Device == deviceNumber;
}

internal static class MainDisplayReader
{
    private const uint OnlyActivePaths = 2;
    private const uint SourceMode = 1;
    private const uint GetAdapterName = 4;
    private static readonly Guid DeviceProperties = new("a45c254e-df1c-4efd-8020-67d146a850e0");

    internal static (uint Bus, uint Device)? Read()
    {
        try
        {
            if (Native.GetDisplayConfigBufferSizes(OnlyActivePaths, out var pathCount, out var modeCount) != 0)
            {
                return null;
            }

            var paths = new Native.DisplayPath[pathCount];
            var modes = new Native.DisplayMode[modeCount];
            if (Native.QueryDisplayConfig(OnlyActivePaths, ref pathCount, paths, ref modeCount, modes, 0) != 0)
            {
                return null;
            }

            for (var i = 0; i < pathCount; i++)
            {
                var path = paths[i];
                if (path.ModeIndex >= modeCount)
                {
                    continue;
                }

                var mode = modes[path.ModeIndex];
                if (mode.InfoType == SourceMode && mode.X == 0 && mode.Y == 0)
                {
                    return ReadAdapter(path.AdapterId);
                }
            }
        }
        catch (Exception)
        {
            // The display topology or the device node may disappear during a switch.
        }

        return null;
    }

    private static (uint Bus, uint Device)? ReadAdapter(long adapterId)
    {
        var adapter = new Native.AdapterName
        {
            Type = GetAdapterName,
            Size = (uint)Marshal.SizeOf<Native.AdapterName>(),
            AdapterId = adapterId
        };
        if (Native.DisplayConfigGetDeviceInfo(ref adapter) != 0 || string.IsNullOrEmpty(adapter.Path))
        {
            return null;
        }

        var path = adapter.Path;
        var prefix = path.IndexOf(@"?\", StringComparison.Ordinal);
        var end = path.LastIndexOf('#');
        if (prefix < 0 || end <= prefix + 2)
        {
            return null;
        }

        var instance = path[(prefix + 2)..end].Replace('#', '\\');
        if (!instance.StartsWith(@"PCI\VEN_10DE&", StringComparison.OrdinalIgnoreCase)
            || Native.CM_Locate_DevNodeW(out var node, instance, 0) != 0
            || ReadProperty(node, 23) is not { } bus
            || ReadProperty(node, 30) is not { } address)
        {
            return null;
        }

        return (bus, address >> 16);
    }

    private static uint? ReadProperty(uint node, uint id)
    {
        var key = new Native.PropertyKey { Format = DeviceProperties, Id = id };
        uint size = sizeof(uint);
        const uint uint32Type = 7;
        return Native.CM_Get_DevNode_PropertyW(node, ref key, out var type, out var value, ref size, 0) == 0
            && type == uint32Type && size == sizeof(uint) ? value : null;
    }

    private static class Native
    {
        // Only sourceInfo and the position in the source mode union are needed.
        [StructLayout(LayoutKind.Explicit, Size = 72)]
        internal struct DisplayPath
        {
            [FieldOffset(0)] internal long AdapterId;
            [FieldOffset(12)] internal uint ModeIndex;
        }

        [StructLayout(LayoutKind.Explicit, Size = 64)]
        internal struct DisplayMode
        {
            [FieldOffset(0)] internal uint InfoType;
            [FieldOffset(28)] internal int X;
            [FieldOffset(32)] internal int Y;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        internal struct AdapterName
        {
            internal uint Type;
            internal uint Size;
            internal long AdapterId;
            internal uint Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Path;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct PropertyKey
        {
            internal Guid Format;
            internal uint Id;
        }

        [DllImport("user32.dll")]
        internal static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);

        [DllImport("user32.dll")]
        internal static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] DisplayPath[] paths,
            ref uint modeCount, [Out] DisplayMode[] modes, nint topology);

        [DllImport("user32.dll")]
        internal static extern int DisplayConfigGetDeviceInfo(ref AdapterName adapter);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        internal static extern int CM_Locate_DevNodeW(out uint node, string instance, uint flags);

        [DllImport("cfgmgr32.dll", ExactSpelling = true)]
        internal static extern int CM_Get_DevNode_PropertyW(uint node, ref PropertyKey key, out uint type,
            out uint value, ref uint size, uint flags);
    }
}
