// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Tests;

public class WindowSizeTests
{
    [Theory]
    [InlineData(96, 1920, 1040, 1000, 740, 520, 360)]
    [InlineData(144, 1920, 1008, 1500, 1008, 780, 540)]
    [InlineData(192, 3840, 2064, 2000, 1480, 1040, 720)]
    [InlineData(288, 3840, 2016, 3000, 2016, 1560, 1080)]
    [InlineData(192, 1280, 752, 1280, 752, 1040, 720)]
    public void GrowsWithTheScalingAndFitsTheScreen(uint dpi, int w, int h, int width, int height, int leastWidth, int leastHeight)
    {
        var area = new Box(100, 40, w, h);
        Assert.Equal(new Box(100 + ((w - width) / 2), 40 + ((h - height) / 2), width, height), WindowSize.Start(dpi, area));
        Assert.Equal((leastWidth, leastHeight), WindowSize.Least(dpi, area));
    }

    [Fact]
    public void OnlyAWindowThatIsTooLargeMoves()
    {
        var area = new Box(1920, 0, 1920, 1040);
        var half = new Box(3500, 900, 1000, 740);
        Assert.Equal(half, WindowSize.Fit(half, area));
        Assert.Equal(new Box(1920, 0, 1920, 1040), WindowSize.Fit(new Box(2500, 300, 3000, 2220), area));
        Assert.Equal(new Box(2340, 0, 1500, 1040), WindowSize.Fit(new Box(2500, 300, 1500, 1110), area));
    }
}
