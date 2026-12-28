// SPDX-License-Identifier: GPL-2.0-only
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using RockchipTools.Core;
using RockchipTools.Core.Update;

namespace RockchipTools.Cli;

// rktool: what the window does, for a console. One line of JSON on stdout.
//   rktool status | settings list | settings get ID
//   rktool update check | update install ID
//   rktool fix wifi | fix wifi check
//   rktool diagnostics | diagnostics --full
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        CommandResult r;
        if (!OperatingSystem.IsWindows()) r = Envelope.Error(ErrorCodes.NotSupported, "rktool runs on Windows only.");
        else if (args is ["update" or "fix" or "diagnostics", ..]) r = await UpdateAsync(args);
        else
        {
            r = Commands.RunCli(args, () =>
            {
                IRegistry reg = new WindowsRegistry();
                ISystemInfo info = new RegistrySystemInfo(reg);
                return new Backend(new SettingsService(
                    SettingsFile.LoadEmbedded(), reg, new RegistryDeviceLocator(reg), info), info);
            });
        }
        Console.Out.WriteLine(r.Line);
        return r.ExitCode;
    }

    [SupportedOSPlatform("windows")]
    private static async Task<CommandResult> UpdateAsync(string[] args)
    {
        var version = typeof(Program).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";
        var user = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppLayout.FolderName);
        using var backend = new WindowsBackend(AppContext.BaseDirectory, version, user);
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
                default:
                    return Envelope.Error(ErrorCodes.Usage, "usage: rktool update check | update install ID | fix wifi [check] | diagnostics [--full]");
            }
        }
        catch (UpdateException e)
        {
            return Envelope.Error(e.Code, e.Message);
        }
    }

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
