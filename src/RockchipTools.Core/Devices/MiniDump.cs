// SPDX-License-Identifier: GPL-2.0-only
using System.Buffers.Binary;
using System.Text;

namespace RockchipTools.Core.Devices;

// A small crash dump of 64 bit Windows (C:\Windows\Minidump): which crash it
// is, and whether a driver has to do with it.
public sealed class MiniDump
{
    private const int Header = 0x2000, EntrySize = 144, MaxDrivers = 2000;
    private readonly byte[] _data;

    private MiniDump(byte[] data) => _data = data;

    public uint Code => U32(0x38);
    public ulong FirstParameter => U64(0x40);

    // Null for another kind of file. 4 at 0xF98: a small dump.
    public static MiniDump? Read(byte[] data) =>
        data.Length > Header + 0x100 && data.AsSpan(0, 8).SequenceEqual("PAGEDU64"u8) && BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0xF98)) == 4
            ? new MiniDump(data) : null;

    // Windows blames it, one of the numbers of the crash is an address in it, or
    // it is on the stack of the thread that crashed. The list of loaded drivers
    // alone says nothing: every dump has it.
    public bool Names(string driver)
    {
        try
        {
            if (Triage(16) is > 0 and var blamed && Text(blamed).EndsWith(driver, StringComparison.OrdinalIgnoreCase)) return true;
            int list = Triage(12), count = Math.Min(Triage(13), MaxDrivers);
            for (var i = 0; i < count; i++)
            {
                var entry = list + (i * EntrySize);
                if (!Text((int)U32(entry)).EndsWith('\\' + driver, StringComparison.OrdinalIgnoreCase)) continue;
                ulong from = U64(entry + 8 + 0x30), size = U32(entry + 8 + 0x40);
                bool Inside(ulong a) => a - from < size;
                // The four parameters, and where the exception was.
                if (new[] { 0x40, 0x48, 0x50, 0x58, 0xF10 }.Any(o => Inside(U64(o)))) return true;
                int stack = Triage(10), bytes = Triage(11);
                for (var o = 0; o + 8 <= bytes; o += 8)
                {
                    if (Inside(U64(stack + o))) return true;
                }
            }
        }
        catch (ArgumentOutOfRangeException) { }
        return false;
    }

    private int Triage(int index) => (int)Math.Min(U32(Header + (index * 4)), int.MaxValue);

    private string Text(int at)
    {
        var length = (int)Math.Min(U32(at), 1000u);
        return Encoding.Unicode.GetString(_data.AsSpan(at + 4, length * 2)).TrimEnd('\0');
    }

    private uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(at, 4));
    private ulong U64(int at) => BinaryPrimitives.ReadUInt64LittleEndian(_data.AsSpan(at, 8));
}
