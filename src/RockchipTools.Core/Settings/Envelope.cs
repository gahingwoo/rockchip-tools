// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json.Nodes;

namespace RockchipTools.Core;

public static class ErrorCodes
{
    public const string Usage = "usage";
    public const string UnknownCommand = "unknown_command";
    public const string UnknownSetting = "unknown_setting";
    public const string BadValue = "bad_value";
    public const string NotSupported = "not_supported";
    public const string NeedsElevation = "needs_elevation";
    public const string AccessDenied = "access_denied";
    public const string DeviceNotFound = "device_not_found";
    public const string Io = "io";
    public const string Internal = "internal";
}

public sealed class RkException : Exception
{
    public string Code { get; }

    public RkException(string code, string message) : base(message)
    {
        Code = code;
    }
}

public sealed record CommandResult(string Line, int ExitCode);

/// <summary>Contract version 1: every reply is exactly one JSON line.</summary>
public static class Envelope
{
    public const int Api = 1;

    public static CommandResult Ok(JsonNode data)
    {
        var o = new JsonObject { ["schema"] = Api, ["ok"] = true, ["data"] = data };
        return new CommandResult(o.ToJsonString(), 0);
    }

    public static CommandResult Error(string code, string message)
    {
        var o = new JsonObject
        {
            ["schema"] = Api,
            ["ok"] = false,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        };
        return new CommandResult(o.ToJsonString(), code is "usage" or "unknown_command" ? 2 : 1);
    }
}
