// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using System.Text.Json.Nodes;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Devices;

// state\graphics.json below the program's folder: only administrators write
// it, the window reads it, diagnostics take it along.
public sealed class GuardStore(AppLayout layout)
{
    public string File { get; } = Path.Combine(layout.State, "graphics.json");

    public GuardState Read()
    {
        if (UpdateStore.Read(File) is not JsonElement r) return new GuardState();
        string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        long Number(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n) ? n : 0;
        bool Flag(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
        return new GuardState
        {
            Good = Text(r, "good"), Acted = Text(r, "acted"), CountedFor = Text(r, "counted_for"),
            Fails = (int)Math.Clamp(Number("fails"), 0, 100), Crashes = (int)Math.Clamp(Number("crashes"), 0, 100), Since = Number("since"),
            Off = r.TryGetProperty("off", out var o) && o.ValueKind == JsonValueKind.Object
                ? new GraphicsOff(Text(o, "by") ?? "user", Text(o, "reason"), Text(o, "version"),
                    DateTimeOffset.TryParse(Text(o, "when"), System.Globalization.CultureInfo.InvariantCulture, out var t) ? t : default) : null,
            Boot = r.TryGetProperty("boot", out var b) && b.ValueKind == JsonValueKind.Object
                ? new GuardBoot(Text(b, "version"), Flag(b, "reached"), Flag(b, "setup")) : null,
        };
    }

    // On the disk when this returns: the power may go off next.
    public void Write(GuardState s)
    {
        var o = new JsonObject
        {
            ["good"] = s.Good, ["acted"] = s.Acted, ["counted_for"] = s.CountedFor, ["fails"] = s.Fails, ["crashes"] = s.Crashes, ["since"] = s.Since,
            ["off"] = s.Off is null ? null : new JsonObject
            {
                ["by"] = s.Off.By, ["reason"] = s.Off.Reason, ["version"] = s.Off.Version, ["when"] = s.Off.When.ToString("o"),
            },
            ["boot"] = s.Boot is null ? null : new JsonObject { ["version"] = s.Boot.Version, ["reached"] = s.Boot.Reached, ["setup"] = s.Boot.Setup },
        };
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        using (var f = new FileStream(File + ".new", FileMode.Create))
        {
            f.Write(System.Text.Encoding.UTF8.GetBytes(o.ToJsonString()));
            f.Flush(true);
        }
        System.IO.File.Move(File + ".new", File, true);
    }
}
