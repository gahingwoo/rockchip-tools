// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json.Nodes;

namespace RockchipTools.Core;

public static class ErrorCodes
{
    public const string Usage = "E_USAGE";
    public const string UnknownCommand = "E_UNKNOWN_COMMAND";
    public const string UnknownSetting = "E_UNKNOWN_SETTING";
    public const string BadValue = "E_BAD_VALUE";
    public const string NotSupported = "E_NOT_SUPPORTED";
    public const string NeedsElevation = "E_NEEDS_ELEVATION";
    public const string AccessDenied = "E_ACCESS_DENIED";
    public const string DeviceNotFound = "E_DEVICE_NOT_FOUND";
    public const string Io = "E_IO";
    public const string Internal = "E_INTERNAL";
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
        var o = new JsonObject { ["api"] = Api, ["ok"] = true, ["data"] = data };
        return new CommandResult(o.ToJsonString(), 0);
    }

    public static CommandResult Error(string code, string message)
    {
        var o = new JsonObject
        {
            ["api"] = Api,
            ["ok"] = false,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        };
        return new CommandResult(o.ToJsonString(), 1);
    }
}
