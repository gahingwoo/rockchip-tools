// SPDX-License-Identifier: GPL-2.0-only
using System.Text;

namespace RockchipTools.Core;

public static class Smbios
{
    // The serial numbers and the UUID of the machine, from the table as
    // GetSystemFirmwareTable gives it: 8 bytes, then the structures.
    public static List<string> Serials(byte[] table)
    {
        var found = new List<string>();
        for (var at = 8; at + 4 <= table.Length && table[at + 1] >= 4;)
        {
            int type = table[at], length = table[at + 1], text = at + length;
            // The strings end with an empty one.
            var end = text;
            while (end + 1 < table.Length && (table[end] != 0 || table[end + 1] != 0)) end++;
            if (end + 1 >= table.Length) break;
            var strings = Encoding.UTF8.GetString(table, text, end - text).Split('\0');
            // System, board, case, processor, memory module.
            var field = type switch { 1 or 2 or 3 => 7, 4 => 0x20, 17 => 0x18, _ => 0 };
            if (field > 0 && field < length && table[at + field] is > 0 and var n && n <= strings.Length) found.Add(strings[n - 1].Trim());
            if (type == 1 && length >= 24)
            {
                var id = table.AsSpan(at + 8, 16);
                found.Add(new Guid(id).ToString());
                found.Add(new Guid(id, bigEndian: true).ToString());
            }
            at = end + 2;
        }
        return found;
    }
}
