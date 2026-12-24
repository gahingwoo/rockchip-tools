// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json.Nodes;

namespace RockchipTools.Core;

public sealed record Backend(SettingsService Settings, ISystemInfo Info);

/// <summary>Command dispatch for rktools (reads) and rktools-helper (writes).</summary>
public static class Commands
{
    /// <summary>rktools: status | settings list | settings get &lt;id&gt;. Never writes.</summary>
    public static CommandResult RunCli(string[] args, Func<Backend> factory)
    {
        return Wrap(() =>
        {
            if (args.Length == 0)
            {
                throw Usage("usage: rktools status | settings list | settings get <id>");
            }
            switch (args[0])
            {
                case "status":
                    RequireCount(args, 1);
                    return Status(factory());
                case "settings":
                    if (args.Length >= 2 && args[1] == "list")
                    {
                        RequireCount(args, 2);
                        return factory().Settings.List();
                    }
                    if (args.Length >= 2 && args[1] == "get")
                    {
                        RequireCount(args, 3);
                        return factory().Settings.Get(args[2]);
                    }
                    throw Usage("usage: rktools settings list | settings get <id>");
                default:
                    throw new RkException(ErrorCodes.UnknownCommand, "Unknown command.");
            }
        });
    }

    /// <summary>rktools-helper: set &lt;setting-id&gt; &lt;value&gt; | reset &lt;setting-id&gt;. Nothing else.</summary>
    public static CommandResult RunHelper(string[] args, Func<Backend> factory, bool elevated)
    {
        return Wrap(() =>
        {
            if (args.Length == 0)
            {
                throw Usage("usage: rktools-helper set <setting-id> <value> | reset <setting-id>");
            }
            switch (args[0])
            {
                case "set":
                    RequireCount(args, 3);
                    RequireElevation(elevated);
                    return factory().Settings.Set(args[1], args[2]);
                case "reset":
                    RequireCount(args, 2);
                    RequireElevation(elevated);
                    return factory().Settings.Reset(args[1]);
                default:
                    throw new RkException(ErrorCodes.UnknownCommand, "Unknown command.");
            }
        });
    }

    private static JsonObject Status(Backend b)
    {
        var drivers = new JsonArray();
        foreach (string name in b.Settings.DriverNames)
        {
            DriverInfo d = b.Info.GetDriver(name);
            drivers.Add(new JsonObject { ["name"] = d.Name, ["version"] = d.Version, ["present"] = d.Present });
        }
        return new JsonObject
        {
            ["chip"] = b.Info.Chip,
            ["board"] = b.Info.Board,
            ["windows_build"] = b.Info.WindowsBuild,
            ["firmware_version"] = b.Info.FirmwareVersion,
            ["drivers"] = drivers,
        };
    }

    private static CommandResult Wrap(Func<JsonObject> body)
    {
        try
        {
            return Envelope.Ok(body());
        }
        catch (RkException e)
        {
            return Envelope.Error(e.Code, e.Message);
        }
        catch (Exception e)
        {
            return Envelope.Error(ErrorCodes.Internal, "Internal error: " + e.GetType().Name);
        }
    }

    private static void RequireCount(string[] args, int count)
    {
        if (args.Length != count)
        {
            throw Usage("Wrong number of arguments.");
        }
    }

    private static void RequireElevation(bool elevated)
    {
        if (!elevated)
        {
            throw new RkException(ErrorCodes.NeedsElevation, "Administrator rights are required.");
        }
    }

    private static RkException Usage(string message) => new RkException(ErrorCodes.Usage, message);
}
