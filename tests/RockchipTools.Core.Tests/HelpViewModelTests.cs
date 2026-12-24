// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.Generic;
using System.Threading.Tasks;
using RockchipTools.Core;
using RockchipTools.Core.ViewModels;
using Xunit;

namespace RockchipTools.Core.Tests;

public class HelpViewModelTests
{
    [Fact]
    public async Task Load_lists_known_problems()
    {
        var fake = new FakeBackend();
        fake.Problems = new List<KnownProblem>
        {
            new KnownProblem("a", "First", "https://example.org/a"),
            new KnownProblem("b", "Second", null),
            new KnownProblem("c", "Third", "file:///c:/x"),
        };
        var vm = new HelpViewModel(fake);

        await vm.LoadAsync();

        Assert.Equal(3, vm.Problems.Count);
        Assert.Equal("First", vm.Problems[0].Title);
        Assert.True(vm.Problems[0].HasLink);
        Assert.Equal("https://example.org/a", vm.Problems[0].Link!.ToString());
        Assert.False(vm.Problems[1].HasLink);
        Assert.Null(vm.Problems[1].Link);
        Assert.False(vm.Problems[2].HasLink);
        Assert.Contains("problems list", fake.Calls);
    }

    [Fact]
    public async Task CollectLogs_shows_the_returned_path()
    {
        var fake = new FakeBackend();
        var vm = new HelpViewModel(fake);
        Assert.False(vm.HasLogPath);

        await vm.CollectLogsAsync();

        Assert.Contains("logs collect", fake.Calls);
        Assert.True(vm.HasLogPath);
        Assert.False(string.IsNullOrEmpty(vm.LogPath));
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task Backend_error_sets_error_code_and_no_path()
    {
        var fake = new FakeBackend();
        fake.FailWith = new BackendError("logs_failed", "no");
        var vm = new HelpViewModel(fake);

        await vm.CollectLogsAsync();

        Assert.Equal("logs_failed", vm.ErrorCode);
        Assert.False(vm.HasLogPath);
    }
}
