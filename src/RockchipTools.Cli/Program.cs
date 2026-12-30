// SPDX-License-Identifier: GPL-2.0-only
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using RockchipTools.Core;
using RockchipTools.Core.Devices;
using RockchipTools.Core.Update;

namespace RockchipTools.Cli;

// rktool: what the window does, for a console. One line of JSON on stdout.
//   rktool status | settings list | settings get ID
//   rktool update check | update install ID
//   rktool fix wifi | fix wifi check
//   rktool diagnostics | diagnostics --full
//   rktool drivers list | reinstall [ID...] | off ID | on ID | guard
//   rktool board | board setup | board remove
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        CommandResult r;
        if (!OperatingSystem.IsWindows()) r = Envelope.Error(ErrorCodes.NotSupported, "rktool runs on Windows only.");
        else if (args is ["update" or "fix" or "diagnostics" or "drivers" or "board", ..]) r = await UpdateAsync(args);
        else
        {
            r = Commands.RunCli(args, () =>
            {
                IRegistry reg = new WindowsRegistry();
                using var backend = Open();
                ISystemInfo info = new RegistrySystemInfo(reg, backend.OtherChip);
                return new Backend(new SettingsService(
                    SettingsFile.LoadEmbedded(), reg, new RegistryDeviceLocator(reg), info), info);
            });
        }
        Console.Out.WriteLine(r.Line);
        return r.ExitCode;
    }

    [SupportedOSPlatform("windows")]
    private static WindowsBackend Open()
    {
        var version = typeof(Program).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
        var user = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppLayout.FolderName);
        return new WindowsBackend(AppContext.BaseDirectory, version, user);
    }

    [SupportedOSPlatform("windows")]
    private static async Task<CommandResult> UpdateAsync(string[] args)
    {
        // The answer is JSON in any case.
        if (args[0] == "drivers") args = args.Where(a => a != "--json").ToArray();
        using var backend = Open();
        try
        {
            switch (args)
            {
                case ["update", "check"]:
                    return Envelope.Ok(Describe(await backend.GetUpdatesAsync(CheckMode.Now)));
                case ["update", "install", var id]:
                    var overview = await backend.GetUpdatesAsync(CheckMode.Now);
                    if (overview.Items.All(i => i.Id != id)) return Envelope.Error("bad_item", id);
                    var preview = await backend.PreviewUpdatesAsync([id]);
                    var result = await backend.InstallUpdatesAsync(preview.Items.ToDictionary(i => i.Id, i => i.To), new Lines());
                    var bad = result.Items.FirstOrDefault(i => i.Error is not null);
                    return bad is not null
                        ? Envelope.Error(bad.Error!, bad.Id + (bad.Undone ? ": the changes were taken back" : ""))
                        : Envelope.Ok(new JsonObject
                        {
                            ["installed"] = preview.Items[0].To,
                            ["restart_windows"] = result.RestartWindows,
                            ["restart_app"] = result.RestartApp,
                        });
                case ["fix", "wifi"]:
                    return Describe(await backend.FixWifiAsync("en"));
                case ["fix", "wifi", "check"]:
                    return Describe(await backend.CheckWifiAsync("en"));
                case ["diagnostics"] or ["diagnostics", "--full"]:
                    return Envelope.Ok(new JsonObject { ["file"] = await backend.CollectDiagnosticsAsync(args.Length > 1) });
                case ["drivers", "list"]:
                    return Closed(backend.Control, RemoteControl.DriverReinstall, RemoteControl.DriverOff) ??
                        Envelope.Ok(Describe(await backend.GetDevicesAsync()));
                case ["drivers", "guard"]:
                    return Envelope.Ok(Describe(backend.GetGuard()));
                case ["drivers", "reinstall", .. var some]:
                    if (Closed(backend.Control, RemoteControl.DriverReinstall) is { } closed) return closed;
                    var ids = some.Length > 0 ? some : DriverService.AllOf(await backend.GetDevicesAsync());
                    await backend.ReinstallDevicesAsync(ids, new Lines());
                    return Envelope.Ok(new JsonObject { ["devices"] = ids.Count, ["restart_windows"] = true });
                case ["drivers", "off" or "on", var device]:
                    if (Closed(backend.Control, RemoteControl.DriverOff) is { } off) return off;
                    await backend.TurnDeviceAsync(device, args[1] == "on");
                    return Envelope.Ok(new JsonObject { ["device"] = device, ["restart_windows"] = true });
                case ["board"]:
                    return Envelope.Ok(Describe(await backend.GetOtherBoardAsync(), backend.Control));
                case ["board", "setup"]:
                    if (Closed(backend.Control, RemoteControl.AnyRk3588) is { } shut) return shut;
                    if (await backend.GetOtherBoardAsync() is not { } board) return Envelope.Error("unknown_board", "This is one of our boards, or no RK3588.");
                    return Describe(await backend.SetUpOtherBoardAsync(board.Gpu == PartState.Missing, new Lines()));
                case ["board", "remove"]:
                    return Describe(await backend.RemoveOtherBoardAsync(new Lines()));
                default:
                    return Envelope.Error(ErrorCodes.Usage, "usage: rktool update check | update install ID | fix wifi [check] | diagnostics [--full] | drivers list | drivers reinstall [ID...] | drivers off ID | drivers on ID | board [setup|remove]");
            }
        }
        catch (UpdateException e)
        {
            return Envelope.Error(e.Code, e.Message);
        }
    }

    // Null when one of them is open.
    private static CommandResult? Closed(RemoteControl control, params string[] functions) =>
        functions.Any(control.IsOpen) ? null
        : Envelope.Error("closed", functions.Select(f => control.Closed.GetValueOrDefault(f)?.En).FirstOrDefault(t => t is { Length: > 0 }) ?? "This function is closed.");

    private static JsonObject Describe(OtherBoardStatus? s, RemoteControl control) => new()
    {
        ["other_board"] = s is not null, ["open"] = control.IsOpen(RemoteControl.AnyRk3588), ["name"] = s?.Name,
        ["gpu"] = s?.Gpu.ToString(), ["video"] = s?.Video.ToString(), ["from_table"] = s?.FromTable, ["last"] = s?.Last, ["waits"] = s?.Waits,
    };

    private static CommandResult Describe(UpdateOutcome o) => o.Error is not null
        ? Envelope.Error(o.Error, o.Undone ? "the changes were taken back" : o.Error)
        : Envelope.Ok(new JsonObject { ["restart_windows"] = true });

    private static JsonObject Describe(DeviceOverview o)
    {
        var items = new JsonArray();
        foreach (var d in o.Devices)
        {
            items.Add((JsonNode)new JsonObject
            {
                ["id"] = d.Id, ["name"] = d.Name, ["inf"] = d.Inf, ["version"] = d.Version, ["state"] = d.State.ToString(),
                ["problem"] = d.Node?.Problem, ["can_turn_off"] = d.Rule.TurnOff, ["can_reinstall"] = d.Rule.Reinstall, ["warning"] = d.Rule.Warn,
                ["restart_needed"] = d.WaitsForRestart,
            });
        }
        return new JsonObject { ["devices"] = items, ["graphics_off"] = Describe(o.GraphicsOff) };
    }

    private static JsonObject? Describe(GraphicsOff? g) => g is null ? null : new JsonObject
    {
        ["by"] = g.By, ["reason"] = g.Reason, ["version"] = g.Version, ["when"] = g.When == default ? null : g.When.ToString("o"),
    };

    // What the graphics guard knows, and what it would read now.
    private static JsonObject Describe((GuardState State, LastEnd End, IReadOnlyList<DwmEnd> DwmEnds, bool Open) g) => new()
    {
        ["open"] = g.Open, ["good_version"] = g.State.Good, ["acted_version"] = g.State.Acted, ["off"] = Describe(g.State.Off),
        ["fails"] = g.State.Fails, ["crashes"] = g.State.Crashes, ["last_end_clean"] = !g.End.Unclean, ["last_crash"] = g.End.Code,
        ["dwm_ends"] = g.DwmEnds.Count, ["dwm_burst"] = GuardLogic.IsBurst(g.DwmEnds),
    };

    private static CommandResult Describe(WifiReport? r) => r is null
        ? Envelope.Error("no_answer", "The script gave no answer, or this is no Rockchip board.")
        : Envelope.Ok(new JsonObject
        {
            ["status"] = r.Status, ["problem"] = r.Problem, ["restart_needed"] = r.RestartNeeded, ["message"] = r.Message,
        });

    private static JsonObject Describe(UpdateOverview o)
    {
        var items = new JsonArray();
        foreach (var i in o.Items)
        {
            items.Add((JsonNode)new JsonObject
            {
                ["id"] = i.Id, ["status"] = i.Status.ToString(), ["installed"] = i.Installed,
                ["available"] = i.Available, ["changes"] = i.Changes, ["note"] = i.Note,
            });
        }
        return new JsonObject { ["error"] = o.Error, ["updates"] = items };
    }

    private sealed class Lines : IProgress<UpdateProgress>
    {
        private string _last = "";

        public void Report(UpdateProgress p)
        {
            var line = $"{p.Id}: {p.Step}" + (p.Percent is int n ? $" {n / 10 * 10} %" : "");
            lock (this)
            {
                if (line == _last) return;
                _last = line;
                Console.Error.WriteLine(line);
            }
        }
    }
}
