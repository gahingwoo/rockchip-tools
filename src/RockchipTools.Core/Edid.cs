// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core;

// What a monitor says about itself (EDID), without what names the one monitor
// on the user's desk: its serial number is in up to three places.
public static class Edid
{
    private const int Block = 128;

    public static byte[] WithoutSerial(byte[] edid)
    {
        var e = (byte[])edid.Clone();
        // The rest of a block that is not whole cannot be read, so it goes.
        Array.Clear(e, e.Length / Block * Block, e.Length % Block);
        for (int at = 0; at + Block <= e.Length; at += Block)
        {
            var b = e.AsSpan(at, Block);
            if (at == 0)
            {
                b.Slice(12, 4).Clear();
                Descriptors(b, 54, 126);
            }
            else if (b[0] == 0x02) { if (b[2] >= 4) Descriptors(b, b[2], 127); }      // CTA-861
            else if (b[0] == 0x70) DisplayId(b);
            else if (b[0] is not (0x10 or 0x40 or 0xF0)) b[1..].Clear();        // unknown: it may have one
            Sum(b);
        }
        return e;
    }

    // 18 bytes each; those that are no timing begin with two zeros. 0xFF is the
    // serial number as text, 0xFE any text, which can be another one.
    private static void Descriptors(Span<byte> b, int from, int end)
    {
        for (int d = from; d + 18 <= end; d += 18)
        {
            if (b[d] != 0 || b[d + 1] != 0 || b[d + 3] is not (0xFF or 0xFE)) continue;
            b.Slice(d + 5, 13).Fill((byte)' ');
            b[d + 5] = (byte)'-';
            b[d + 6] = (byte)'\n';
        }
    }

    // DisplayID 1.x and 2.x: blocks of tag, revision, length and data.
    private static void DisplayId(Span<byte> b)
    {
        int end = Math.Min(5 + b[2], Block - 2);
        for (int d = 5; d + 3 <= end && (b[d], b[d + 2]) != (0, 0); d += 3 + b[d + 2])
        {
            int length = Math.Min(b[d + 2], end - d - 3);
            bool two = b[1] >= 0x20;
            if (b[d] == (two ? 0x20 : 0x00)) { if (length >= 9) b.Slice(d + 3 + 5, 4).Clear(); }    // the product
            else if (b[d] == (two ? 0x29 : 0x0A)) b.Slice(d + 3, length).Clear();       // container ID; serial number
        }
        Sum(b[1..(end + 1)]);
    }

    // The last byte makes the sum zero.
    private static void Sum(Span<byte> b)
    {
        int sum = 0;
        foreach (byte x in b[..^1]) sum += x;
        b[^1] = (byte)-sum;
    }
}
