// SPDX-License-Identifier: GPL-2.0-only
using System.Text;

namespace RockchipTools.Core.Tests;

public class EdidTests
{
    private const string Serial = "SN12345678";

    // The base block, a CTA block and a DisplayID block, a serial number in each.
    private static byte[] Sample(byte displayId)
    {
        var e = new byte[384];
        new byte[] { 0, 255, 255, 255, 255, 255, 255, 0, 0x10, 0xAC, 0xF5, 0x40, 0xDE, 0xAD, 0xBE, 0xEF, 12, 30 }.CopyTo(e, 0);
        new byte[] { 0x02, 0x3A, 0x80 }.CopyTo(e, 54);          // a timing
        Text(e, 72, 0xFF, Serial);
        Text(e, 90, 0xFC, "GOOD NAME");
        Text(e, 108, 0xFE, Serial);
        e[126] = 2;
        new byte[] { 2, 3, 10, 0, 0x23, 9, 7, 7 }.CopyTo(e, 128);
        Text(e, 138, 0xFF, Serial);
        new byte[] { 0x70, displayId, 60, 0, 0 }.CopyTo(e, 256);
        int d = 261;
        new byte[] { (byte)(displayId >= 0x20 ? 0x20 : 0), 0, 12, 1, 2, 3, 4, 5, 0xDE, 0xAD, 0xBE, 0xEF, 1, 2, 0 }.CopyTo(e, d);
        new byte[] { (byte)(displayId >= 0x20 ? 0x29 : 0x0A), 0, 10 }.CopyTo(e, d + 15);
        Encoding.ASCII.GetBytes(Serial).CopyTo(e, d + 18);
        return e;

        static void Text(byte[] e, int at, byte tag, string text)
        {
            e[at + 3] = tag;
            Encoding.ASCII.GetBytes(text + "\n").CopyTo(e, at + 5);
        }
    }

    [Theory]
    [InlineData(0x12)]
    [InlineData(0x20)]
    public void NoSerialNumberIsLeft(byte displayId)
    {
        var from = Sample(displayId);
        var e = Edid.WithoutSerial(from);
        Assert.Equal(from.Length, e.Length);
        var text = Encoding.Latin1.GetString(e);
        Assert.DoesNotContain("SN1", text);
        Assert.DoesNotContain("5678", text);
        Assert.DoesNotContain("\u00de\u00ad", text);
        Assert.Contains("GOOD NAME", text);
        Assert.Equal(from[..12], e[..12]);
        Assert.Equal(from[54..72], e[54..72]);
        Assert.Equal(from[128..138], e[128..138]);
        for (int b = 0; b < e.Length; b += 128) Assert.Equal(0, e.Skip(b).Take(128).Sum(x => x) % 256);
        Assert.Equal(0, e.Skip(257).Take(65).Sum(x => x) % 256);
        Assert.Contains(Serial, Encoding.Latin1.GetString(from));       // the one given stays
    }

    // From a registry: anything can be in it.
    [Fact]
    public void AnythingElseDoesNoHarm()
    {
        Assert.Empty(Edid.WithoutSerial([]));
        Assert.Equal(new byte[5], Edid.WithoutSerial([1, 2, 3, 4, 5]));
        var random = new Random(1);
        for (int n = 0; n < 2000; n++)
        {
            var b = new byte[random.Next(0, 520)];
            random.NextBytes(b);
            foreach (int at in new[] { 128, 256 }) if (at < b.Length) b[at] = (byte)(n % 2 == 0 ? 0x70 : 2);
            Assert.Equal(b.Length, Edid.WithoutSerial(b).Length);
        }
    }
}
