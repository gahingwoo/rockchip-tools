// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core;

namespace RockchipTools.Core.Tests;

public class HelperCommandsTests
{
    [Fact]
    public void AcceptsSettingsSet()
    {
        string[] args = { "settings", "set", "--id", "fan_mode", "--value", "quiet" };
        Assert.True(HelperCommands.TryParse(args, out HelperCommand cmd, out string error));
        Assert.Equal(string.Empty, error);
        Assert.Equal(HelperCommands.SettingsSet, cmd.Name);
        Assert.Equal<string>(args, cmd.Arguments);
    }

    [Theory]
    [InlineData("update", "install", "graphics")]
    [InlineData("boot", "set-default", "windows_1")]
    public void AcceptsCommandsWithOneId(string first, string second, string id)
    {
        string[] args = { first, second, "--id", id };
        Assert.True(HelperCommands.TryParse(args, out HelperCommand cmd, out _));
        Assert.Equal(first + " " + second, cmd.Name);
        Assert.Equal<string>(args, cmd.Arguments);
    }

    [Fact]
    public void AcceptsLogsCollect()
    {
        string[] args = { "logs", "collect" };
        Assert.True(HelperCommands.TryParse(args, out HelperCommand cmd, out _));
        Assert.Equal(HelperCommands.LogsCollect, cmd.Name);
        Assert.Equal<string>(args, cmd.Arguments);
    }

    [Fact]
    public void AcceptsLongestName()
    {
        string id = new string('a', 64);
        Assert.True(HelperCommands.TryParse(new[] { "update", "install", "--id", id }, out _, out _));
    }

    [Theory]
    [InlineData()]
    [InlineData("overview")]
    [InlineData("settings")]
    [InlineData("settings", "list")]
    [InlineData("settings set", "--id")]
    [InlineData("Settings", "Set", "--id", "a", "--value", "b")]
    [InlineData("run", "script", "--id", "a")]
    [InlineData("logs", "delete")]
    public void RejectsUnknownCommands(params string[] args)
    {
        AssertRejected(args);
    }

    [Theory]
    [InlineData("C:\\Windows\\System32\\cmd.exe")]
    [InlineData("..\\evil")]
    [InlineData("../evil")]
    [InlineData("a/b")]
    [InlineData("file.ps1")]
    [InlineData("c:")]
    public void RejectsPaths(string value)
    {
        AssertRejected("update", "install", "--id", value);
        AssertRejected("settings", "set", "--id", "fan_mode", "--value", value);
        AssertRejected("settings", "set", "--id", value, "--value", "on");
    }

    [Theory]
    [InlineData("\"quiet\"")]
    [InlineData("'quiet'")]
    [InlineData("a b")]
    [InlineData("a;b")]
    [InlineData("a&b")]
    [InlineData("$(x)")]
    [InlineData("a\n")]
    [InlineData("Quiet")]
    [InlineData("a-b")]
    [InlineData("")]
    public void RejectsQuotesAndScriptText(string value)
    {
        AssertRejected("boot", "set-default", "--id", value);
        AssertRejected("settings", "set", "--id", "fan_mode", "--value", value);
    }

    [Fact]
    public void RejectsTooLongName()
    {
        AssertRejected("update", "install", "--id", new string('a', 65));
    }

    [Theory]
    [InlineData("logs", "collect", "--path", "x")]
    [InlineData("logs", "collect", "extra")]
    [InlineData("update", "install", "--id", "a", "extra")]
    [InlineData("update", "install", "--id", "a", "--value", "b")]
    [InlineData("update", "install", "--id")]
    [InlineData("update", "install")]
    [InlineData("settings", "set", "--id", "a")]
    [InlineData("settings", "set", "--value", "b", "--id", "a")]
    [InlineData("settings", "set", "--id", "a", "--value", "b", "--force", "yes")]
    [InlineData("settings", "set", "--id", "a", "--id", "b")]
    public void RejectsExtraOrMissingArguments(params string[] args)
    {
        AssertRejected(args);
    }

    private static void AssertRejected(params string[] args)
    {
        Assert.False(HelperCommands.TryParse(args, out HelperCommand cmd, out string error));
        Assert.NotEqual(string.Empty, error);
        Assert.Empty(cmd.Arguments);
    }
}
