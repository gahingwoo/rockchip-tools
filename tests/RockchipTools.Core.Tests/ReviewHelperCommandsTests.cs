// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core;

namespace RockchipTools.Core.Tests;

// Review additions: argument shapes the first test set does not cover.
public class ReviewHelperCommandsTests
{
    private static bool Parse(params string[] args) =>
        HelperCommands.TryParse(args, out _, out _);

    [Theory]
    [InlineData("quiet\n")]
    [InlineData("quiet\r")]
    [InlineData("Quiet")]
    [InlineData("")]
    [InlineData(" quiet")]
    [InlineData("--id")]
    [InlineData("a-b")]
    [InlineData("a.b")]
    [InlineData("..")]
    [InlineData("a b")]
    [InlineData("a\0b")]
    [InlineData("\u0661")]
    [InlineData("\uff41")]
    public void RejectsBadValue(string value)
    {
        Assert.False(Parse("settings", "set", "--id", "fan_mode", "--value", value));
        Assert.False(Parse("settings", "set", "--id", value, "--value", "quiet"));
        Assert.False(Parse("update", "install", "--id", value));
        Assert.False(Parse("boot", "set-default", "--id", value));
    }

    [Fact]
    public void RejectsNameOfSixtyFiveCharacters()
    {
        Assert.False(Parse("update", "install", "--id", new string('a', 65)));
    }

    [Fact]
    public void RejectsOptionsInTheWrongOrder()
    {
        Assert.False(Parse("settings", "set", "--value", "quiet", "--id", "fan_mode"));
    }

    [Fact]
    public void RejectsTheSameOptionTwice()
    {
        Assert.False(Parse("settings", "set", "--id", "fan_mode", "--id", "quiet"));
    }

    [Theory]
    [InlineData("logs", "collect", "extra")]
    [InlineData("logs", "collect", "--id", "a")]
    [InlineData("update", "install", "--id", "a", "extra")]
    [InlineData("update", "install", "--id")]
    [InlineData("settings", "set", "--id", "a")]
    [InlineData("settings", "set", "--id", "a", "--value", "b", "--force", "c")]
    public void RejectsWrongArgumentCount(params string[] args)
    {
        Assert.False(Parse(args));
    }

    [Fact]
    public void RejectsNullArrayAndNullElements()
    {
        Assert.False(HelperCommands.TryParse(null!, out _, out _));
        Assert.False(Parse("update", "install", "--id", null!));
        Assert.False(Parse("update", "install", null!, "a"));
        Assert.False(Parse(null!, "install", "--id", "a"));
    }

    [Fact]
    public void RejectedCallLeavesAnEmptyCommandAndAnError()
    {
        Assert.False(HelperCommands.TryParse(
            new[] { "update", "install", "--id", "..\\x" }, out HelperCommand cmd, out string error));
        Assert.Equal(string.Empty, cmd.Name);
        Assert.Empty(cmd.Arguments);
        Assert.NotEqual(string.Empty, error);
    }

    [Fact]
    public void AcceptedArgumentsCannotBeChangedByTheCaller()
    {
        Assert.True(HelperCommands.TryParse(
            new[] { "logs", "collect" }, out HelperCommand cmd, out _));
        Assert.Throws<NotSupportedException>(() => ((IList<string>)cmd.Arguments).Add("x"));
    }

    [Fact]
    public void NamesListIsTheFixedFour()
    {
        Assert.Equal(
            new[] { "settings set", "update install", "boot set-default", "logs collect" },
            HelperCommands.Names);
    }
}
