// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace RockchipTools.Core;

// One event of a Windows log, from the XML Windows gives of it.
public sealed record EventEntry(string Time, string Provider, string Id, string Level, IReadOnlyList<(string Name, string Value)> Data)
{
    private const int MaxValue = 2000;

    // Its number in the log.
    public long Record { get; init; }

    public static EventEntry Parse(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { CheckCharacters = false });
        var e = XElement.Load(reader);
        var ns = e.Name.Namespace;
        var system = e.Element(ns + "System");
        var time = system?.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value;
        return new EventEntry(
            DateTime.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
                ? t.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) : time ?? "",
            system?.Element(ns + "Provider")?.Attribute("Name")?.Value ?? "",
            system?.Element(ns + "EventID")?.Value ?? "",
            system?.Element(ns + "Level")?.Value switch { "1" => "critical", "2" => "error", "3" => "warning", _ => "information" },
            // EventData or UserData. What is binary can hide a name, so it stays out.
            e.Elements().Where(x => x.Name.LocalName is "EventData" or "UserData").Descendants()
                .Where(x => !x.HasElements && x.Name.LocalName != "Binary" && x.Value.Trim().Length > 0)
                .Select(x => (x.Attribute("Name")?.Value ?? x.Name.LocalName, x.Value.Trim())).ToList())
        {
            Record = long.TryParse(system?.Element(ns + "EventRecordID")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0,
        };
    }

    // Both the message and the data: the message is in the language of Windows,
    // and it does not say everything (the bugcheck code of Kernel-Power 41).
    public string Describe(string? message)
    {
        var s = new StringBuilder($"{Time} {Provider} {Id} {Level}\n");
        foreach (var line in (message ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            s.Append("  ").Append(line).Append('\n');
        foreach (var (name, value) in Data)
        {
            s.Append("    ").Append(name).Append(": ")
                .Append(value.Length > MaxValue ? value[..MaxValue] + "..." : value).Append('\n');
        }
        return s.ToString();
    }
}
