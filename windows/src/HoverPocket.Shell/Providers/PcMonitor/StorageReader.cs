using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace HoverPocket.Shell.Providers.PcMonitor;

internal enum DiskKind { Other, Nvme, SataSsd, SataHdd, UsbSsd, UsbHdd }

internal sealed class StorageReader
{
    private const uint VolumeGetDiskExtents = 0x00560000;
    private const uint StorageQueryProperty = 0x002D1400;
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(15);

    internal sealed record Snapshot(IReadOnlyList<PcMonitorDriveSample> Drives, IReadOnlyList<DiskKind> Disks)
    {
        internal long Timestamp { get; } = Stopwatch.GetTimestamp();
    }

    private Snapshot? _last;
    private Task<Snapshot>? _pending;
    private bool _discardPending;

    // Only the sampler holds the cache. The worker never publishes into a released session.
    public Snapshot? Read()
    {
        if (_pending is { IsCompleted: true })
        {
            if (!_discardPending && _pending.IsCompletedSuccessfully)
            {
                _last = _pending.Result;
            }

            _pending = null;
            _discardPending = false;
        }

        if (_pending is null && (_last is null || Stopwatch.GetElapsedTime(_last.Timestamp) >= RefreshInterval))
        {
            _pending = Task.Run(ReadStorage);
            if (_last is null && _pending.Wait(300))
            {
                _last = _pending.Result;
                _pending = null;
            }
        }

        return _last;
    }

    public void Release()
    {
        _last = null;
        if (_pending is { IsCompleted: true })
        {
            _pending = null;
        }

        _discardPending = _pending is not null;
    }

    internal static bool IsLocalVolumeTarget(string? target) =>
        // Some USB sticks and dynamic disks use \Device\Harddisk1\DP(1)… or \Device\HarddiskDmVolumes.
        target?.StartsWith(@"\Device\Harddisk", StringComparison.OrdinalIgnoreCase) == true;

    private static Snapshot ReadStorage()
    {
        var drives = new List<PcMonitorDriveSample>();
        var disks = new List<DiskKind>();
        var numbers = new HashSet<uint>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady)
                    {
                        continue;
                    }

                    var name = drive.Name[..2];
                    var target = new StringBuilder(1024);
                    // Virtual drives can report both a local capacity and bogus disk extents.
                    if (Native.QueryDosDeviceW(name, target, target.Capacity) == 0 || !IsLocalVolumeTarget(target.ToString()))
                    {
                        continue;
                    }

                    var total = drive.TotalSize;
                    var free = drive.TotalFreeSpace;
                    if (total <= 0 || free < 0 || free > total)
                    {
                        continue;
                    }

                    var label = drive.VolumeLabel;
                    drives.Add(new PcMonitorDriveSample(name, string.IsNullOrEmpty(label) ? null : label, total, free));
                    if (!AddDiskNumbers(name, numbers))
                    {
                        disks.Add(DiskKind.Other);
                    }
                }
                catch (Exception)
                {
                    // Removable media may disappear between queries.
                }
            }

            foreach (var number in numbers)
            {
                disks.Add(ReadDiskKind(number));
            }
        }
        catch (Exception)
        {
            // Keep any volumes that were already read.
        }

        return new Snapshot(drives, disks);
    }

    private static bool AddDiskNumbers(string name, HashSet<uint> numbers)
    {
        using var volume = Native.CreateFileW(@"\\.\" + name, 0, 3, 0, 3, 0, 0);
        if (volume.IsInvalid)
        {
            return false;
        }

        // VOLUME_DISK_EXTENTS aligns its DISK_EXTENT array to 8 bytes.
        const int header = 8;
        const int stride = 24;
        var buffer = new byte[header + stride];
        if (!Native.DeviceIoControl(volume, VolumeGetDiskExtents, null, 0, buffer, buffer.Length, out var bytes, 0))
        {
            const int errorMoreData = 234;
            var count = BitConverter.ToUInt32(buffer);
            if (Marshal.GetLastWin32Error() != errorMoreData || count is < 2 or > 65536)
            {
                return false;
            }

            buffer = new byte[header + count * stride];
            if (!Native.DeviceIoControl(volume, VolumeGetDiskExtents, null, 0, buffer, buffer.Length, out bytes, 0))
            {
                return false;
            }
        }

        var extents = BitConverter.ToUInt32(buffer);
        if (bytes < header || extents == 0 || extents > (bytes - header) / stride)
        {
            return false;
        }

        for (var i = 0; i < extents; i++)
        {
            numbers.Add(BitConverter.ToUInt32(buffer, header + i * stride));
        }

        return true;
    }

    private static DiskKind ReadDiskKind(uint number)
    {
        using var disk = Native.CreateFileW($@"\\.\PhysicalDrive{number}", 0, 3, 0, 3, 0, 0);
        var query = new byte[12];
        var descriptor = new byte[1024];
        if (disk.IsInvalid
            || !Native.DeviceIoControl(disk, StorageQueryProperty, query, query.Length, descriptor, descriptor.Length, out var bytes, 0)
            || bytes < 32)
        {
            return DiskKind.Other;
        }

        var bus = BitConverter.ToUInt32(descriptor, 28);
        if (bus == 17)
        {
            return DiskKind.Nvme;
        }

        query[0] = 7; // StorageDeviceSeekPenaltyProperty
        if (bus is not (11 or 7)
            || !Native.DeviceIoControl(disk, StorageQueryProperty, query, query.Length, descriptor, descriptor.Length, out bytes, 0)
            || bytes < 9)
        {
            return DiskKind.Other;
        }

        var incursSeekPenalty = descriptor[8] != 0;
        return bus == 11
            ? incursSeekPenalty ? DiskKind.SataHdd : DiskKind.SataSsd
            : incursSeekPenalty ? DiskKind.UsbHdd : DiskKind.UsbSsd;
    }

    private static class Native
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        internal static extern uint QueryDosDeviceW(string name, StringBuilder target, int capacity);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        internal static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security,
            uint disposition, uint flags, nint template);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DeviceIoControl(SafeFileHandle handle, uint code, byte[]? input, int inputSize,
            [Out] byte[] output, int outputSize, out int bytes, nint overlapped);
    }
}
