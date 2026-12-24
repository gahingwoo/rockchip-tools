// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.Text.Json.Nodes;

namespace RockchipTools.Core;

// Settings as the window shows them. Its ids have "_" where data/settings.json
// has ".", so that they pass the helper's rule for names.
public static class SettingsAdapter
{
    public static IReadOnlyList<SettingInfo> List(SettingsService service)
    {
        var list = new List<SettingInfo>();
        foreach (JsonNode? n in service.List()["settings"]!.AsArray())
        {
            if (n is not JsonObject s || !s["supported"]!.GetValue<bool>()) continue;
            var values = s["values"]!.AsArray().Select(v => Number(v!["value"])!).ToList();
            list.Add(new SettingInfo(
                WindowId(s["id"]!.GetValue<string>()),
                s["type"]!.GetValue<string>(),
                Number(s["current"]),
                Number(s["default"]) ?? "",
                values,
                s["restart"]!.GetValue<string>() is "device" or "reboot",
                Array.Empty<string>())
            {
                Title = Text(s["title"]),
                Description = Text(s["description"]),
            });
        }
        return list;
    }

    public static string WindowId(string id) => id.Replace('.', '_');

    private static string? Number(JsonNode? n) => n?.GetValue<long>().ToString(CultureInfo.InvariantCulture);

    private static LocalizedText? Text(JsonNode? n) =>
        n is null ? null : new LocalizedText(n["en"]!.GetValue<string>(), n["zh"]!.GetValue<string>());
}
