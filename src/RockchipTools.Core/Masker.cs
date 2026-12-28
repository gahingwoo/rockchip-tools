// SPDX-License-Identifier: GPL-2.0-only
using System.Text.RegularExpressions;

namespace RockchipTools.Core;

// What names this computer and its people. Users: the current one first.
// Versions: of the drivers, some look like an IP address.
public sealed record PersonalNames(IReadOnlyList<string> Computers, IReadOnlyList<string> Users,
    IReadOnlyList<string> Networks, IReadOnlyList<string> Serials, IReadOnlyList<string> Versions);

// Puts <computer>, <user1>, <mac1> and so on in the place of what is personal.
// The same thing has the same name in everything one object masks.
public sealed class Masker
{
    private static readonly string[] Kinds = ["mail", "sid", "user", "computer", "network", "serial", "mac", "ip"];

    // As names these would take the sense out of a log; they go in paths only.
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "user", "users", "admin", "administrator", "guest", "owner", "test", "home", "local", "system", "root", "public",
        "default", "windows", "microsoft", "rockchip", "computer", "desktop", "laptop", "board", "device", "driver",
        "drivers", "display", "network", "wifi", "wi-fi", "ethernet", "internet", "service", "setup", "install", "update",
        "error", "warning", "info", "none", "null", "true", "false", "unknown", "name", "file", "power", "kernel",
        "all", "and", "app", "arm", "arm64", "bus", "com", "dev", "for", "get", "gpu", "inf", "log", "max", "min", "net",
        "new", "not", "npu", "out", "run", "set", "sys", "the", "usb", "win",
    };

    // Names stand alone also next to Chinese text, where there are no spaces.
    private const string Before = "(?<![a-z0-9])", After = "(?![a-z0-9])", Hex12 = "(?!0{12})[0-9a-f]{12}(?![0-9a-z])";
    private const string Octet = @"(?:25[0-5]|2[0-4]\d|1?\d?\d)", Group = "[0-9a-f]{1,4}";

    private readonly Regex _find;
    private readonly HashSet<string> _versions;
    private readonly Dictionary<(string Kind, string Value), string> _names = [];
    private readonly Dictionary<string, int> _counts = [];

    public Masker(PersonalNames p)
    {
        _versions = [.. p.Versions];
        foreach (var u in p.Users.Where(u => u.Length > 0)) NameOf("user", u);
        string users = Any(p.Users), computers = Any(p.Computers);
        _find = new Regex(string.Join('|', new[]
        {
            @"(?<mail>(?<![\w.+-])[\w.+-]{1,64}@[\w-]{1,63}(?:\.[\w-]{1,63}){0,4}\.[a-z]{2,24}\b)",
            @"(?<sid>\bS-1-(?:5-21|12-1)(?:-\d{1,10}){3,5}\b)",
            // Any folder of a user, also of one that is gone or in its short form.
            @"(?<user>(?<=[\\/]Users[\\/]{1,2})(?!(?:Public|Default|Default User|All Users|defaultuser0)(?!\w))(?:[^\\/:*?""<>|\r\n]{1,64}(?=[\\/])|[^\\/:*?""<>|\s,;)\]']{1,64}))",
            $@"(?<user>(?<={Before}(?:{computers})\\)(?:{users}){After})",
            $"(?<user>{Before}(?:{Any(p.Users.Where(IsPlain))}){After})",
            $"(?<computer>{Before}(?:{Any(p.Computers.Where(IsPlain))}){After})",
            $@"(?<computer>(?<=\\\\)(?:{computers}){After}|{Before}(?:{computers})(?=\\(?:{users}){After}))",
            // The names Windows makes up: another one is from before a change.
            @"(?<computer>\b(?-i:DESKTOP-[A-Z0-9]{7}|LAPTOP-[A-Z0-9]{8}|WIN-[A-Z0-9]{11})\b)",
            $"(?<network>{Before}(?:{Any(p.Networks.Where(IsPlain))}){After})",
            @"(?<network>(?<=\bSSID\s{0,8}[:=]\s{0,4}""?)[^\s""][^\r\n""]{0,31})",
            $"(?<serial>{Before}(?:{Any(p.Serials.Where(IsSerial))}){After})",
            @"(?<serial>(?<=serial[ _]?(?:number|num|no)?\.?\s{0,4}[:=]\s{0,4}""?)(?=[^\s"",;]*\d)[^\s"",;]{4,64})",
            // The last part of an instance ID is a serial number, unless Windows made it: that has a "&".
            @"(?<serial>(?<=(?<![a-z])(?:USB|USBSTOR|PCI)[\\#][^\\#\s]{0,80}(?:VID|VEN)_[^\\#\s]{1,120}[\\#])[^\\#&\s""'\]),;]{5,64}(?![^\\#&\s""'\]),;]))",
            "(?<mac>(?<![0-9a-z:-])[0-9a-f]{2}(?:(?:-[0-9a-f]{2}){5}|(?::[0-9a-f]{2}){5})(?![0-9a-z:-]))",
            $"(?<mac>(?<=DEV_|[&_]){Hex12})",
            $@"(?<ip>(?<![\w.-])(?:192\.168|169\.254|172\.(?:1[6-9]|2\d|3[01]))\.{Octet}\.{Octet}(?![\w-]|\.\w))",
            $@"(?<ip>(?<![\w.-])(?<!(?:version|driver|(?<![a-z])(?:driver)?ver|版本)[ \t:="",-]{{0,12}}|\d/\d{{4}}[ ,]{{1,3}})(?!0\.|127\.|255\.){Octet}(?:\.{Octet}){{3}}(?![\w-]|\.\w))",
            $"(?<ip>(?<![0-9a-z:])(?:fe[89ab][0-9a-f]|f[cd][0-9a-f]{{2}}|[23][0-9a-f]{{3}})(?:(?::{Group}){{7}}|(?::{Group}){{0,5}}::(?:{Group}(?::{Group}){{0,5}})?)(?![0-9a-z:]))",
        }), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    public string Mask(string text) => _find.Replace(text, m =>
    {
        var kind = Kinds.First(k => m.Groups[k].Success);
        return kind == "ip" && _versions.Contains(m.Value) ? m.Value : NameOf(kind, m.Value);
    });

    private string NameOf(string kind, string value)
    {
        if (kind == "computer") return "<computer>";
        if (kind == "mac") value = value.Replace(":", "").Replace("-", "");
        var key = (kind, value.ToUpperInvariant());
        if (_names.TryGetValue(key, out var name)) return name;
        _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
        return _names[key] = $"<{kind}{_counts[kind]}>";
    }

    // Long and rare enough to be looked for anywhere. Two Chinese characters are a name.
    private static bool IsPlain(string s) =>
        s.Length >= (s.All(char.IsAscii) ? 3 : 2) && s.Any(char.IsLetter) && !Common.Contains(s);

    private static bool IsSerial(string s) => s.Length >= 5 && s.Any(char.IsDigit) && s.Distinct().Count() > 2;

    // (?!) is never found.
    private static string Any(IEnumerable<string> words)
    {
        var all = words.Where(w => w.Length > 0).Distinct().OrderByDescending(w => w.Length).Select(Regex.Escape).ToList();
        return all.Count == 0 ? "(?!)" : string.Join('|', all);
    }
}
