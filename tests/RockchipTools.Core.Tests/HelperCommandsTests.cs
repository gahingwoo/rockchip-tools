// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core;

namespace RockchipTools.Core.Tests;

public class HelperCommandsTests
{
    [Fact]
    public void AcceptsTheOneCommandThereIs()
    {
        string[] args = { "update", "install", "--id", "rktools_1" };
        Assert.True(HelperCommands.TryParse(args, out HelperCommand cmd, out string error));
        Assert.Equal(string.Empty, error);
        Assert.Equal(HelperCommands.UpdateInstall, cmd.Name);
        Assert.Equal<string>(args, cmd.Arguments);
    }

    [Fact]
    public void AcceptsLongestName()
    {
        string id = new string('a', 64);
        Assert.True(HelperCommands.TryParse(new[] { "update", "install", "--id", id }, out _, out _));
    }

    [Theory]
    [InlineData("devices", "apply")]
    [InlineData("graphics", "guard")]
    public void TheCommandsOfTasksTakeNothing(string first, string second)
    {
        Assert.True(HelperCommands.TryParse(new[] { first, second }, out HelperCommand cmd, out _));
        Assert.Equal(first + " " + second, cmd.Name);
        AssertRejected(first, second, "--id", "a");
        AssertRejected(first, second, "x");
    }

    [Theory]
    [InlineData()]
    [InlineData("overview")]
    [InlineData("settings")]
    [InlineData("settings", "list")]
    [InlineData("settings", "set", "--id", "a", "--value", "b")]
    [InlineData("boot", "set-default", "--id", "a")]
    [InlineData("logs", "collect")]
    [InlineData("update install", "--id")]
    [InlineData("Update", "Install", "--id", "a")]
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
        AssertRejected("update", "install", "--id", value);
    }

    [Fact]
    public void RejectsTooLongName()
    {
        AssertRejected("update", "install", "--id", new string('a', 65));
    }

    [Theory]
    [InlineData("update", "install", "--id", "a", "extra")]
    [InlineData("update", "install", "--id", "a", "--value", "b")]
    [InlineData("update", "install", "--id")]
    [InlineData("update", "install")]
    [InlineData("update", "install", "a", "--id")]
    [InlineData("update", "install", "--id", "a", "--id", "b")]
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
