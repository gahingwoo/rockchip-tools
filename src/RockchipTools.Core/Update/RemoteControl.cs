// SPDX-License-Identifier: GPL-2.0-only
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RockchipTools.Core.Update;

public sealed record ControlText(string En, string Zh)
{
    public string In(string language) => language.StartsWith("zh", StringComparison.Ordinal) ? Zh : En;
}

// Reason may be empty: a bad text does not bring the version back.
public sealed record Withdrawn(string Product, ReleaseVersion Version, ControlText Reason);

public sealed record ControlNotice(string Id, ControlText Text, Uri? Link);

// cloud/control.json: what was withdrawn, closed or has to be said after a
// release (docs/updates.md). There is no way here to offer a file or to name
// another source. It opens only what this program has built in and keeps closed
// by itself (ClosedByDefault). What it says for one kind of board is in Boards
// and counts after For.
public sealed partial record RemoteControl(
    IReadOnlyList<Withdrawn> Withdrawn, IReadOnlyDictionary<string, ControlText> Closed, ControlNotice? Notice)
{
    public static readonly RemoteControl Empty = new([], new Dictionary<string, ControlText>(), null);

    // tools/check_control.py reads the two lists here.
    public const string WifiFix = "wifi-fix";
    public const string Ssh = "ssh";
    public const string DriverReinstall = "driver-reinstall";
    public const string DriverOff = "driver-off";
    public const string GraphicsGuard = "graphics-guard";
    // Drivers for Boards.OtherRk3576.
    public const string AnyRk3576 = "other-rk3576";
    // Setting up Boards.OtherRk3588 from the window, with the GPU table where it is needed.
    public const string AnyRk3588 = "other-rk3588";
    // What the Hardware page says about the NPU.
    public const string HardwareNpu = "hardware-npu";
    // The page about the NPU and its models, instead of that.
    public const string NpuPage = "npu-page";
    // Each setting of data/settings.json by its id, such as gpu.vulkan: closed
    // until it is opened, for everybody or for one kind of board.
    public static readonly string[] Settings = [.. SettingsFile.LoadEmbedded().Settings.Select(s => s.Id)];
    private static readonly string[] KnownFunctions = ["update-app", "update-drivers", "update-charsiu", WifiFix, Ssh, DriverReinstall, DriverOff, GraphicsGuard, AnyRk3576, AnyRk3588, HardwareNpu, NpuPage, .. Settings];
    public static readonly string[] ClosedByDefault = [DriverReinstall, DriverOff, GraphicsGuard, AnyRk3576, AnyRk3588, HardwareNpu, NpuPage, .. Settings];
    private static readonly string[] KnownProducts = [Products.App, Products.Drivers, Products.Charsiu, Products.Firmware];

    private const int MaxEntries = 100;
    private const int MaxText = 200;

    // Of ClosedByDefault, what "open" names.
    public IReadOnlyList<string> Opened { get; init; } = [];

    // By the board's name, as Machine.KnownAs has it.
    private IReadOnlyDictionary<string, Lists> OnBoard { get; init; } = new Dictionary<string, Lists>();

    // Open may name any function here: it lifts what is closed for everybody.
    private sealed record Lists(IReadOnlyList<Withdrawn> Withdrawn, IReadOnlyDictionary<string, ControlText> Closed, IReadOnlyList<string> Opened);

    // What counts on this board: its own entries go before those for everybody.
    public RemoteControl For(string? board) => board is null || !OnBoard.TryGetValue(board, out var own) ? this : this with
    {
        Withdrawn = [.. own.Withdrawn, .. Withdrawn],
        Closed = own.Closed.Concat(Closed.Where(c => !own.Closed.ContainsKey(c.Key) && !own.Opened.Contains(c.Key))).ToDictionary(c => c.Key, c => c.Value),
        Opened = Opened.Union(own.Opened.Where(f => ClosedByDefault.Contains(f))).ToList(),
    };

    // Nothing of it is shown.
    public bool IsHidden(string function) => ClosedByDefault.Contains(function) && !Opened.Contains(function);

    public bool IsOpen(string function) => !IsHidden(function) && !Closed.ContainsKey(function);

    // The choice of an administrator on this computer goes first.
    public RemoteControl With(IReadOnlyDictionary<string, bool> here) => here.Count == 0 ? this : this with
    {
        Opened = Opened.Where(f => !here.ContainsKey(f)).Concat(here.Where(h => h.Value).Select(h => h.Key)).ToList(),
        Closed = Closed.Where(c => !here.ContainsKey(c.Key)).ToDictionary(c => c.Key, c => c.Value),
    };

    // Null when it is open.
    public ControlText? ClosedUpdate(string id) => Closed.GetValueOrDefault("update-" + Products.PackageOf(id));

    // Null for a file that is none. An entry that is wrong or not known to
    // this version is left out, the others count.
    public static RemoteControl? Parse(byte[]? json, string appVersion)
    {
        if (json is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.GetProperty("schema").GetInt32() != 1) return null;

            var all = ReadLists(root, appVersion, ClosedByDefault);
            var boards = new Dictionary<string, Lists>();
            if (root.TryGetProperty("boards", out var b) && b.ValueKind == JsonValueKind.Object)
            {
                foreach (var one in b.EnumerateObject().Take(MaxEntries))
                {
                    if (one.Value.ValueKind == JsonValueKind.Object && Boards.Ids.Contains(one.Name))
                        boards.TryAdd(one.Name, ReadLists(one.Value, appVersion, KnownFunctions));
                }
            }

            ControlNotice? notice = null;
            if (root.TryGetProperty("notice", out var n) && n.ValueKind == JsonValueKind.Object &&
                Text(n, "id") is string id && NoticeId().IsMatch(id) && Texts(n, "text") is { En.Length: > 0 } text)
                notice = new ControlNotice(id, text, Text(n, "url") is string url && OurPage().IsMatch(url) && !url.Contains("..") ? new Uri(url) : null);
            return new RemoteControl(all.Withdrawn, all.Closed, notice) { Opened = all.Opened, OnBoard = boards };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
        {
            return null;
        }
    }

    // canOpen: the functions its "open" may name.
    private static Lists ReadLists(JsonElement o, string appVersion, string[] canOpen)
    {
        var withdrawn = new List<Withdrawn>();
        foreach (var e in Entries(o, "withdrawn"))
        {
            if (Text(e, "product") is string p && KnownProducts.Contains(p) && ReleaseVersion.Parse(Text(e, "version")) is ReleaseVersion v)
                withdrawn.Add(new Withdrawn(p, v, Texts(e, "reason")));
        }

        var closed = new Dictionary<string, ControlText>();
        foreach (var e in Entries(o, "closed"))
        {
            if (Text(e, "function") is not string f || !KnownFunctions.Contains(f)) continue;
            if (e.TryGetProperty("below", out _) &&
                (ReleaseVersion.Parse(Text(e, "below")) is not ReleaseVersion below || ReleaseVersion.Parse(appVersion)?.CompareTo(below) >= 0)) continue;
            closed.TryAdd(f, Texts(e, "reason"));
        }

        var opened = new List<string>();
        foreach (var e in Entries(o, "open"))
        {
            if (Text(e, "function") is not string f || !canOpen.Contains(f) || opened.Contains(f)) continue;
            if (e.TryGetProperty("from", out _) &&
                (ReleaseVersion.Parse(Text(e, "from")) is not ReleaseVersion from || !(ReleaseVersion.Parse(appVersion)?.CompareTo(from) >= 0))) continue;
            opened.Add(f);
        }
        return new Lists(withdrawn, closed, opened);
    }

    private static IEnumerable<JsonElement> Entries(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Take(MaxEntries).Where(e => e.ValueKind == JsonValueKind.Object) : [];

    private static string? Text(JsonElement e, string name)
    {
        try { return e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null; }
        // Half a character, written as \ud800.
        catch (InvalidOperationException) { return null; }
    }

    // A language that is missing gets the text of the other.
    private static ControlText Texts(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var t) || t.ValueKind != JsonValueKind.Object) return new("", "");
        string en = OneLine(Text(t, "en")), zh = OneLine(Text(t, "zh-Hans"));
        return new(en.Length > 0 ? en : zh, zh.Length > 0 ? zh : en);
    }

    // One line without control and direction characters.
    private static string OneLine(string? text)
    {
        var s = Unseen().Replace(text ?? "", " ").Trim();
        return string.Concat(s.EnumerateRunes().Take(MaxText));
    }

    [GeneratedRegex(@"[\p{Cc}\p{Cf}\s]+")]
    private static partial Regex Unseen();

    [GeneratedRegex(@"^[a-z0-9-]{1,40}\z")]
    private static partial Regex NoticeId();

    [GeneratedRegex(@"^https://github\.com/gahingwoo/[A-Za-z0-9._/#-]+\z")]
    private static partial Regex OurPage();
}

// HKLM\SOFTWARE\Rockchip Tools\Features: a DWORD with the name of a function
// that is closed by default, 1 open or 0 closed (docs/drivers.md).
public static class LocalFeatures
{
    public const string Key = @"SOFTWARE\Rockchip Tools\Features";

    public static IReadOnlyDictionary<string, bool> Read(IRegistry machine)
    {
        var all = new Dictionary<string, bool>();
        foreach (var f in RemoteControl.ClosedByDefault)
        {
            try { if (machine.ReadDword(Key, f) is uint v) all[f] = v != 0; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return all;
    }
}

// Asks github.com itself, never a mirror, and keeps the last good copy.
public sealed class RemoteControlSource
{
    public const string Address = UpdateHttp.GitHub + Products.AppRepo + "/releases/download/cloud/control.json";
    private const int MaxFile = 64 << 10;

    private readonly UpdateHttp _http;
    private readonly UpdateStore _store;
    private readonly string _appVersion;
    private readonly Func<IReadOnlyDictionary<string, bool>>? _here;
    private readonly Func<string?>? _board;
    private byte[]? _file;

    // board: Machine.KnownAs. here: LocalFeatures, which goes before the file.
    public RemoteControlSource(UpdateHttp http, UpdateStore store, string appVersion,
        Func<IReadOnlyDictionary<string, bool>>? here = null, Func<string?>? board = null)
    {
        (_http, _store, _appVersion, _here, _board) = (http, store, appVersion, here, board);
        _file = store.ReadControl();
        Current = Read(_file) ?? Here(RemoteControl.Empty);
    }

    public RemoteControl Current { get; private set; }

    // True when something changed. Without an answer, or with one that cannot
    // be read, what was known stays.
    public async Task<bool> RefreshAsync(CancellationToken ct)
    {
        byte[]? file;
        try { file = await _http.GetSmallAsync(new Uri(Address), MaxFile, ct).ConfigureAwait(false); }
        catch (UpdateException) { return false; }
        if (Read(file) is not RemoteControl control || (_file is not null && file.AsSpan().SequenceEqual(_file))) return false;
        _store.WriteControl(_file = file!);
        Current = control;
        return true;
    }

    // For good: this notice does not come back.
    public void CloseNotice()
    {
        if (Current.Notice is not ControlNotice n) return;
        _store.AddClosedNotice(n.Id);
        Current = Current with { Notice = null };
    }

    private RemoteControl Here(RemoteControl c) => _here is null ? c : c.With(_here());

    private RemoteControl? Read(byte[]? file)
    {
        var c = RemoteControl.Parse(file, _appVersion) is RemoteControl r ? Here(r.For(_board?.Invoke())) : null;
        return c?.Notice is ControlNotice n && _store.ReadClosedNotices().Contains(n.Id) ? c with { Notice = null } : c;
    }
}
