// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using System.Text.Json.Nodes;
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// One setting for the Hardware page. Stored: null when nobody chose anything.
// Default: null when the driver decides by the board. InForce: what the driver
// said at its last start, null when it does not say.
public sealed record HardwareSetting(
    string Id, string Group, LocalizedText Title, LocalizedText Description, IReadOnlyList<SettingValue> Values,
    long? Stored, long? Default, long? InForce)
{
    public const string Display = "display", Video = "video", Graphics = "graphics";
}

// The neural processor, to look at only. Problem: a CM_PROB number.
public sealed record NpuInfo(Devices.DeviceState State, uint Problem, string? Version, int Cores)
{
    private static int CoresOf(string? soc) => soc switch { "RK3588" => 3, "RK3576" => 2, _ => 0 };

    public static NpuInfo? Of(IEnumerable<Devices.DriverDevice> devices, string? soc) =>
        devices.FirstOrDefault(d => d.Rule.Kind == "npu") is { } d ? new NpuInfo(d.State, d.Node?.Problem ?? 0, d.Version, CoresOf(soc)) : null;

    // The device that runs with one of the two drivers. The list of the Drivers
    // page knows more, but the first time after a start it takes ten seconds.
    public static NpuInfo? Of(Machine machine, Devices.IDeviceNodes nodes)
    {
        var registry = machine.LocalMachine;
        foreach (var service in new[] { "rknpumcdm", "rknpu" })
        {
            if (new RegistryDeviceLocator(registry).FindDeviceInstance(service) is not string id || nodes.Find(id) is not { } node) continue;
            var key = $@"{RegistryPaths.Enum}\{id}";
            var version = registry.ReadString(key, "Driver") is string driver ? registry.ReadString($@"{InstalledDrivers.Classes}\{driver}", "DriverVersion") : null;
            return new NpuInfo(Devices.DriverDevice.StateOf(registry.ReadDword(key, Devices.ConfigFlags.Value) ?? 0, node), node.Problem, version,
                CoresOf(machine.Soc));
        }
        return null;
    }
}

// WasTakenBack: the last change of display settings went back by itself.
public sealed record HardwareState(IReadOnlyList<HardwareSetting> Settings, bool WasTakenBack, bool LacksVulkanRuntime, NpuInfo? Npu = null);

// The settings of data/settings.json on this computer. Reading needs no
// rights; Apply is for the elevated helper.
public sealed class HardwareSettings(Machine machine, DisplayTrial? trial = null)
{
    // The driver takes USB-C displays by itself where the board has the port.
    private const string DriverDecides = "gpu.usbc_dp";

    private readonly SettingsService _service = new(SettingsFile.LoadEmbedded(), machine.LocalMachine,
        new RegistryDeviceLocator(machine.LocalMachine), new RegistrySystemInfo(machine.LocalMachine, machine.Soc?.ToLowerInvariant()));

    private static string GroupOf(SettingDef d) => d.Page == "video_ai" ? HardwareSetting.Video : d.Page;

    // Those that fit the chip and the driver that is installed, as it runs.
    private IEnumerable<SettingDef> Fitting() => machine.DriverBoard is null ? []
        : _service.All.Where(d => _service.IsSupported(d) && _service.HasDevice(d) && !_service.IsIgnored(d));

    public IReadOnlyList<HardwareSetting> Read()
    {
        var list = new List<HardwareSetting>();
        foreach (var d in Fitting())
        {
            long? stored;
            // A value of another type: not ours to judge, and not shown.
            try { stored = _service.Stored(d); }
            catch (IOException) { continue; }
            list.Add(new HardwareSetting(d.Id, GroupOf(d), d.Title, d.Description, d.Values, stored,
                d.Id == DriverDecides ? null : SettingsService.DefaultFor(d, machine.Soc!.ToLowerInvariant(), machine.WindowsBuild), _service.InForce(d)));
        }
        return list;
    }

    // Null is "as the driver has it": the value goes. All of it is looked at
    // before the first one is written. Null when it is done, else a code.
    public string? Apply(IReadOnlyDictionary<string, long?> values)
    {
        var fitting = Fitting().ToDictionary(d => d.Id);
        if (values.Count == 0) return "not_allowed";
        foreach (var (id, value) in values)
        {
            if (!fitting.TryGetValue(id, out var d) || (value is long v && !SettingsService.IsAllowed(d, v))) return "not_allowed";
        }
        var earlier = trial?.Read();
        Dictionary<string, long?>? before = null;
        try
        {
            before = values.Keys.ToDictionary(id => id, id => _service.Stored(fitting[id]));
            var display = before.Where(b => GroupOf(fitting[b.Key]) == HardwareSetting.Display).ToDictionary(b => b.Key, b => b.Value);
            // First the way back, then the change.
            if (display.Count > 0) trial?.Begin(display);
            foreach (var (id, value) in values) Write(id, value);
            _before = before;
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or RkException)
        {
            if (before is not null) Undo(before, earlier);
            return "change_failed";
        }
    }

    private Dictionary<string, long?>? _before;

    // Takes the last change back, all of it. earlier: the trial there was before it.
    public void Undo(DisplayTrial.Trial? earlier)
    {
        if (_before is not null) Undo(_before, earlier);
        _before = null;
    }

    private void Undo(Dictionary<string, long?> before, DisplayTrial.Trial? earlier)
    {
        foreach (var (id, value) in before)
        {
            // One that cannot be written does not keep the others from going back.
            try { Write(id, value); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or RkException) { }
        }
        try
        {
            if (earlier is null) trial?.End();
            else trial?.Write(earlier);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Write(string id, long? value)
    {
        if (value is long v) _service.Set(id, v.ToString(System.Globalization.CultureInfo.InvariantCulture));
        else _service.Reset(id);
    }
}

// state\display-trial.json: display settings that were changed and that nobody
// has confirmed yet, with what was there before. Only administrators write it.
public sealed class DisplayTrial(AppLayout layout)
{
    private string File { get; } = Path.Combine(layout.State, "display-trial.json");
    private string Back { get; } = Path.Combine(layout.State, "display-taken-back.txt");

    public bool WasTakenBack => System.IO.File.Exists(Back);

    // Id: names the trial, so that an old answer counts for no new one.
    // Starts: of Windows since the change.
    public sealed record Trial(uint Id, int Starts, IReadOnlyDictionary<string, long?> Before);

    public Trial? Read()
    {
        if (UpdateStore.Read(File) is not JsonElement r) return null;
        try
        {
            return new Trial(r.GetProperty("id").GetUInt32(), r.GetProperty("starts").GetInt32(),
                r.GetProperty("before").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.Null ? (long?)null : p.Value.GetInt64()));
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    // A second change before the restart keeps what was there before the first.
    public void Begin(IReadOnlyDictionary<string, long?> before)
    {
        var all = before.ToDictionary(b => b.Key, b => b.Value);
        foreach (var (id, value) in Read()?.Before ?? new Dictionary<string, long?>()) all[id] = value;
        Write(new Trial((uint)Random.Shared.Next(1, int.MaxValue), 0, all));
        System.IO.File.Delete(Back);
    }

    public void Write(Trial t)
    {
        var before = new JsonObject();
        foreach (var (id, value) in t.Before) before[id] = value;
        Directory.CreateDirectory(layout.State);
        using (var f = new FileStream(File + ".new", FileMode.Create))
        {
            f.Write(System.Text.Encoding.UTF8.GetBytes(new JsonObject { ["id"] = t.Id, ["starts"] = t.Starts, ["before"] = before }.ToJsonString()));
            f.Flush(true);
        }
        System.IO.File.Move(File + ".new", File, true);
    }

    public void End(bool takenBack = false)
    {
        try
        {
            System.IO.File.Delete(File);
            if (takenBack) System.IO.File.WriteAllText(Back, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

// What the window says about a trial, in the registry of the user, where the
// task of the system reads it. The worst a user can do there is to answer.
public static class TrialAnswer
{
    public const string Key = @"Software\Rockchip Tools\DisplayTrial";
    public const uint Asked = 1, Keep = 2, GoBack = 3;

    public static void Say(IRegistry user, uint trial, uint answer)
    {
        user.WriteDword(Key, "Answer", answer);
        user.WriteDword(Key, "Trial", trial);
    }

    // users: HKEY_USERS. The strongest answer of anybody who is signed in.
    public static uint Of(IRegistry users, uint trial)
    {
        uint best = 0;
        foreach (var user in users.SubKeyNames(""))
        {
            try
            {
                if (users.ReadDword($@"{user}\{Key}", "Trial") == trial && users.ReadDword($@"{user}\{Key}", "Answer") is uint a) best = Math.Max(best, a);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return best;
    }
}

// The elevated side: writes, and for a display setting sets up the watch, a task
// that runs at the start of Windows. Without the watch there is no change.
public sealed class HardwareChanger(HardwareSettings settings, DisplayTrial trial, IProgramRunner runner, string windowsFolder, string helperFile, Action<string> log)
{
    private const string TaskName = "rockchip-tools-display-trial";

    // Null when it is done, else a code.
    public async Task<string?> ApplyAsync(IReadOnlyDictionary<string, long?> values)
    {
        var before = trial.Read();
        var code = settings.Apply(values);
        log($"settings: {string.Join(", ", values.Select(v => $"{v.Key} {v.Value?.ToString() ?? "default"}"))}: {code ?? "done"}");
        if (code is not null || trial.Read() is not DisplayTrial.Trial t || t.Id == before?.Id) return code;
        if (await RunAsync($"/create /tn {TaskName} /ru SYSTEM /sc onstart /f /tr \"\\\"{helperFile}\\\" {HelperCommands.SettingsTrial}\"").ConfigureAwait(false) == 0) return null;
        settings.Undo(before);
        return "change_failed";
    }

    public Task<int> RemoveTaskAsync() => RunAsync($"/delete /tn {TaskName} /f");

    private Task<int> RunAsync(string arguments)
    {
        var system = Path.Combine(windowsFolder, "System32");
        return runner.RunAsync(Path.Combine(system, "schtasks.exe"), arguments, system, l => log("  " + l), TimeSpan.FromMinutes(1));
    }
}

// What the watch needs of Windows.
public interface ITrialSystem
{
    uint Answer(uint trial);
    bool IsSignedIn();
    // The program, on the desktop of who is signed in.
    void OpenWindow();
    TimeSpan Clock { get; }
    Task WaitAsync(TimeSpan time);
    void Restart();
    void Log(string text);
}

// Runs as SYSTEM at each start of Windows while there is a trial. The window
// asks "Keep these settings?" at the first sign-in. Without a yes the display
// settings go back and Windows restarts once. Who sees no picture at all can
// also just switch the board off and on: the second start goes back at once.
public sealed class DisplayTrialWatch(ITrialSystem system, DisplayTrial store, HardwareSettings settings)
{
    public static readonly TimeSpan AnswerIn = TimeSpan.FromSeconds(30);
    // The window counts down by itself; a little later nobody answers any more.
    private static readonly TimeSpan Late = TimeSpan.FromSeconds(8), Step = TimeSpan.FromSeconds(1);
    // The desktop is there. Windows itself can take two minutes to what RunOnce has.
    private static readonly TimeSpan Desktop = TimeSpan.FromSeconds(5);
    // The window has not even opened this long after the sign-in.
    private static readonly TimeSpan NoWindow = TimeSpan.FromMinutes(3), Longest = TimeSpan.FromHours(24);

    // Null: nothing to do. Else "kept" or "back".
    public async Task<string?> RunAsync()
    {
        if (store.Read() is not DisplayTrial.Trial t) return null;
        store.Write(t = t with { Starts = t.Starts + 1 });
        if (t.Starts > 1) return GoBack(t, "a second start and no answer");
        TimeSpan? signedIn = null, asked = null;
        var opened = false;
        for (var began = system.Clock; system.Clock - began < Longest; await system.WaitAsync(Step).ConfigureAwait(false))
        {
            var answer = system.Answer(t.Id);
            if (answer == TrialAnswer.Keep)
            {
                store.End();
                system.Log("display settings: kept");
                return "kept";
            }
            if (answer == TrialAnswer.GoBack) return GoBack(t, "the user said so");
            if (answer == TrialAnswer.Asked) asked ??= system.Clock;
            if (signedIn is null && system.IsSignedIn()) signedIn = system.Clock;
            if (!opened && asked is null && signedIn is TimeSpan d && system.Clock - d >= Desktop)
            {
                opened = true;
                system.OpenWindow();
            }
            if (asked is TimeSpan a && system.Clock - a > AnswerIn + Late) return GoBack(t, "no answer");
            if (asked is null && signedIn is TimeSpan s && system.Clock - s > NoWindow) return GoBack(t, "no window asked");
        }
        return null;
    }

    private string GoBack(DisplayTrial.Trial t, string why)
    {
        system.Log($"display settings: back to what was before ({why}): {string.Join(", ", t.Before.Select(b => $"{b.Key} {b.Value?.ToString() ?? "default"}"))}");
        foreach (var (id, value) in t.Before)
        {
            try { settings.Write(id, value); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or RkException) { system.Log($"{id}: {e.Message}"); }
        }
        // Before the restart: whatever happened above, it does this once.
        store.End(true);
        system.Restart();
        return "back";
    }
}
