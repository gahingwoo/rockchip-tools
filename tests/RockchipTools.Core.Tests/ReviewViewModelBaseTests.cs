// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.ViewModels;

namespace RockchipTools.Core.Tests;

// Review additions: what RunAsync does with failures and with two calls at once.
public class ReviewViewModelBaseTests
{
    private sealed class Probe : ViewModelBase
    {
        public Task Run(Func<Task> work) => RunAsync(work);
    }

    [Fact]
    public async Task UnknownExceptionBecomesBackendFailed()
    {
        var vm = new Probe();
        await vm.Run(() => throw new InvalidOperationException("x"));
        Assert.Equal("backend_failed", vm.ErrorCode);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task CancelLeavesNoError()
    {
        var vm = new Probe();
        await vm.Run(() => Task.FromCanceled(new CancellationToken(true)));
        Assert.Null(vm.ErrorCode);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task ErrorIsClearedByTheNextGoodCall()
    {
        var vm = new Probe();
        await vm.Run(() => throw new InvalidOperationException("x"));
        await vm.Run(() => Task.CompletedTask);
        Assert.Null(vm.ErrorCode);
    }

    [Fact]
    public async Task BusyIsRaisedOnceUpAndOnceDown()
    {
        var vm = new Probe();
        var seen = new List<bool>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ViewModelBase.IsBusy)) seen.Add(vm.IsBusy);
        };
        await vm.Run(() => Task.CompletedTask);
        Assert.Equal(new[] { true, false }, seen);
    }

    // Fails with the RunAsync of 7ac2532: the first call to end sets IsBusy
    // to false while the second still runs. Remove Skip with the fix.
    [Fact(Skip = "RunAsync is not safe for two calls at once yet")]
    public async Task BusyStaysTrueUntilTheLastOfTwoCallsEnds()
    {
        var vm = new Probe();
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        Task a = vm.Run(() => first.Task);
        Task b = vm.Run(() => second.Task);
        first.SetResult();
        await a;
        Assert.True(vm.IsBusy);
        second.SetResult();
        await b;
        Assert.False(vm.IsBusy);
    }
}
