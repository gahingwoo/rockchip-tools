// SPDX-License-Identifier: GPL-2.0-only
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RockchipTools.Core;

// Windows performance counters by their English names, all instances of a
// path. Rates need two readings, so one object is kept and read again.
[SupportedOSPlatform("windows")]
public sealed class Counters : IDisposable
{
    private const uint Double = 0x00000200;
    private const uint NoCap = 0x00008000;
    private const uint MoreData = 0x800007D2;

    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhOpenQueryW(string? source, nint user, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounterW(nint query, string path, nint user, out nint counter);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCloseQuery(nint query);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint size, out uint count, nint items);

    private readonly Dictionary<string, nint> _counters = [];
    private nint _query;

    public Counters(params string[] paths)
    {
        if (PdhOpenQueryW(null, 0, out _query) != 0)
        {
            _query = 0;
            return;
        }
        foreach (var p in paths)
        {
            if (PdhAddEnglishCounterW(_query, p, 0, out var c) == 0) _counters[p] = c;
        }
        PdhCollectQueryData(_query);
    }

    public void Collect()
    {
        if (_query != 0) PdhCollectQueryData(_query);
    }

    // Instance name and value; empty when the counter is not there.
    public IReadOnlyList<(string Instance, double Value)> Read(string path)
    {
        if (!_counters.TryGetValue(path, out var counter)) return [];
        uint size = 0;
        if (PdhGetFormattedCounterArrayW(counter, Double | NoCap, ref size, out _, 0) != MoreData || size == 0) return [];
        var memory = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter, Double | NoCap, ref size, out var count, memory) != 0) return [];
            var list = new List<(string, double)>();
            for (var i = 0; i < count; i++)
            {
                // PDH_FMT_COUNTERVALUE_ITEM_W on 64 bit: name pointer, status, padding, value.
                var item = memory + (i * 24);
                var status = (uint)Marshal.ReadInt32(item, 8);
                if (status > 1) continue;
                list.Add((Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? "",
                    BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16))));
            }
            return list;
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    public void Dispose()
    {
        if (_query != 0) PdhCloseQuery(_query);
        _query = 0;
    }
}
