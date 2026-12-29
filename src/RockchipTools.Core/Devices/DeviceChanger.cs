// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using System.Text.Json.Nodes;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Devices;

// Turns devices off and on and marks them for a reinstall, all of it for the
// next restart: it writes ConfigFlags and leaves the running device alone. A
// graphics driver that is changed under the desktop can hang the shutdown.
// Only SYSTEM may write there, so the elevated helper leaves a note and a task
// runs the helper again. DeviceRules is asked on both sides.
public sealed class DeviceChanger(
    Machine machine, IDeviceNodes nodes, AppLayout layout, IProgramRunner runner, string windowsFolder, string helperFile,
    GuardStore guard, Action<string> log)
{
    public const string Off = "off", On = "on", Reinstall = "reinstall";
    private const string TaskName = "rockchip-tools-devices";

    private string Note => Path.Combine(layout.State, "devices.json");
    private string Answer => Path.Combine(layout.State, "devices-answer.txt");

    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan Pause { get; init; } = TimeSpan.FromMilliseconds(300);

    // As administrator. Null when it is done, else a code.
    public async Task<string?> ChangeAsync(string change, IReadOnlyList<string> ids)
    {
        // On a computer that is no board of ours nothing is changed, whoever asks.
        if (machine.DriverBoard is null) return "unknown_board";
        var devices = DeviceList.Read(machine, nodes);
        foreach (var id in ids)
        {
            if (Refusal(change, Find(devices, id)) is string no)
            {
                log($"devices: {change} {id}: {no}");
                return no;
            }
        }
        if (ids.Count == 0) return "bad_device";

        Directory.CreateDirectory(layout.State);
        File.Delete(Answer);
        var list = new JsonArray();
        foreach (var id in ids) list.Add((JsonNode)JsonValue.Create(id)!);
        File.WriteAllText(Note, new JsonObject { ["change"] = change, ["ids"] = list }.ToJsonString());
        try
        {
            var schtasks = Path.Combine(windowsFolder, "System32", "schtasks.exe");
            async Task<int> Run(string arguments) => await runner.RunAsync(schtasks, arguments, Path.GetDirectoryName(schtasks)!,
                l => log("  " + l), TimeSpan.FromMinutes(1)).ConfigureAwait(false);
            if (await Run($"/create /tn {TaskName} /ru SYSTEM /sc once /st 00:00 /f /tr \"\\\"{helperFile}\\\" {HelperCommands.DevicesApply}\"").ConfigureAwait(false) != 0)
                return "change_failed";
            await Run($"/run /tn {TaskName}").ConfigureAwait(false);
            for (var t = TimeSpan.Zero; t < Patience && !File.Exists(Answer); t += Pause) await Task.Delay(Pause).ConfigureAwait(false);
            await Run($"/delete /tn {TaskName} /f").ConfigureAwait(false);
        }
        finally
        {
            File.Delete(Note);
        }
        // Not what the task says, but what is there.
        devices = DeviceList.Read(machine, nodes);
        foreach (var id in ids)
        {
            var flags = Find(devices, id)?.Flags ?? 0;
            var right = change == Off ? (flags & ConfigFlags.Disabled) != 0
                : (flags & ConfigFlags.Disabled) == 0 && (change == On || (flags & ConfigFlags.Reinstall) != 0);
            log($"devices: {change} {id}: flags {flags:x8}{(right ? "" : ", not done")}");
            if (!right) return "change_failed";
        }
        foreach (var id in ids.Where(i => Find(devices, i)!.IsGraphics))
        {
            var version = Find(devices, id)!.Version;
            guard.Write(change == Off ? GuardLogic.TurnedOffByUser(guard.Read(), version, DateTimeOffset.UtcNow) : GuardLogic.Rearm(guard.Read()));
        }
        return null;
    }

    // As SYSTEM, for the note above.
    public bool Apply()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Note));
            var change = doc.RootElement.GetProperty("change").GetString()!;
            var done = Apply(change, doc.RootElement.GetProperty("ids").EnumerateArray().Select(i => i.GetString()!).ToList());
            File.WriteAllText(Answer, done ? "ok" : "refused");
            return done;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            log("devices: " + e.Message);
            return false;
        }
    }

    public bool Apply(string change, IReadOnlyList<string> ids)
    {
        if (machine.DriverBoard is null) return false;
        var devices = DeviceList.Read(machine, nodes);
        var chosen = ids.Select(id => Find(devices, id)).ToList();
        if (chosen.Any(d => Refusal(change, d) is not null)) return false;
        foreach (var d in chosen)
        {
            var flags = change switch
            {
                Off => d!.Flags | ConfigFlags.Disabled,
                On => d!.Flags & ~ConfigFlags.Disabled,
                // Who installs a driver again wants the device.
                _ => (d!.Flags & ~ConfigFlags.Disabled) | ConfigFlags.Reinstall,
            };
            machine.LocalMachine.WriteDword($@"{RegistryPaths.Enum}\{d.Id}", ConfigFlags.Value, flags);
        }
        return true;
    }

    private static DriverDevice? Find(IReadOnlyList<DriverDevice> devices, string id) =>
        devices.FirstOrDefault(d => d.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    // Turning on what is off is always right.
    private static string? Refusal(string change, DriverDevice? d) => d is null ? "bad_device" : change switch
    {
        Off => d.Rule.TurnOff ? null : "not_allowed",
        On => null,
        Reinstall => d.Rule.Reinstall ? null : "not_allowed",
        _ => "not_allowed",
    };
}
