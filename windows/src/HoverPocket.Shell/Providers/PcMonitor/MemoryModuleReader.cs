using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HoverPocket.Shell.Providers.PcMonitor;

internal enum ModuleKind { Other, Ddr4Dimm, Ddr5Dimm, SoDimm }

internal readonly record struct MemoryModule(ModuleKind Kind, ushort? VoltageMv);

internal static class MemoryModuleReader
{
    private const uint RawSmbios = 0x52534D42; // 'RSMB'
    private static readonly Lazy<IReadOnlyList<MemoryModule>> Installed = new(ReadFirmware);

    internal static IReadOnlyList<MemoryModule> Modules => Installed.Value;

    private static IReadOnlyList<MemoryModule> ReadFirmware()
    {
        try
        {
            var size = GetSystemFirmwareTable(RawSmbios, 0, null, 0);
            if (size < 8 || size > 16 * 1024 * 1024)
            {
                return [];
            }

            var data = new byte[size];
            var bytes = GetSystemFirmwareTable(RawSmbios, 0, data, size);
            if (bytes < 8 || bytes > size)
            {
                return [];
            }

            var length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4));
            return length <= bytes - 8 ? Parse(data.AsSpan(8, (int)length)) : [];
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return [];
        }
    }

    internal static IReadOnlyList<MemoryModule> Parse(ReadOnlySpan<byte> table)
    {
        var modules = new List<MemoryModule>();
        while (table.Length >= 4 && table[0] != 127)
        {
            var length = table[1];
            if (length < 4 || length > table.Length)
            {
                break;
            }

            var end = table[length..].IndexOf("\0\0"u8);
            if (end < 0)
            {
                break;
            }

            var record = table[..length];
            // Only size 0 denotes an empty slot. Unknown and extended sizes still count.
            if (record[0] == 17 && length >= 0x0E && BinaryPrimitives.ReadUInt16LittleEndian(record[0x0C..]) != 0)
            {
                var kind = length > 0x0E ? record[0x0E] switch
                {
                    0x0D => ModuleKind.SoDimm,
                    0x09 when length > 0x12 && record[0x12] == 0x22 => ModuleKind.Ddr5Dimm,
                    0x09 when length > 0x12 && record[0x12] == 0x1A => ModuleKind.Ddr4Dimm,
                    _ => ModuleKind.Other
                } : ModuleKind.Other;
                var voltage = length >= 0x28 ? BinaryPrimitives.ReadUInt16LittleEndian(record[0x26..]) : (ushort)0;
                modules.Add(new MemoryModule(kind, voltage == 0 ? null : voltage));
            }

            table = table[(length + end + 2)..];
        }

        return modules;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetSystemFirmwareTable(uint provider, uint id, [Out] byte[]? buffer, uint size);
}
