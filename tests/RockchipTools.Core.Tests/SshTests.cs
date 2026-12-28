// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core;
using RockchipTools.Core.Update;
using RockchipTools.Core.ViewModels;
using Xunit;

namespace RockchipTools.Core.Tests;

public class SshTests
{
    // Made up: the type, then 32 zero bytes.
    private const string Key = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA pc";

    [Theory]
    [InlineData(Key, Key)]
    [InlineData("  " + Key + "\r\n", Key)]
    [InlineData("", null)]
    [InlineData("-----BEGIN OPENSSH PRIVATE KEY-----", null)]
    [InlineData("ssh-ed25519 AAAA", null)]
    [InlineData("ssh-rsa AAAAC3NzaC1lZDI1NTE5AAAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", null)]       // another type inside
    [InlineData("command=\"x\" " + Key, null)]
    [InlineData(Key + "\nssh-rsa AAAA", null)]
    public void OnlyAPublicKeyIsOne(string text, string? key) => Assert.Equal(key, SshKey.Clean(text));

    [Fact]
    public void TheAnswerOfTheScript()
    {
        var s = SshState.Parse("""{"schema":1,"error":null,"detail":"","installed":true,"on":true,"password":false,"port":2222,"keys":"a b c"}""");
        Assert.NotNull(s);
        Assert.Equal((true, true, false, 2222, null), (s.Installed, s.On, s.Password, s.Port, s.Error));
        Assert.Equal(["a b c"], s.Keys!);
        Assert.Null(SshState.Parse("""{"schema":1,"error":"no_key","detail":"","installed":true,"on":true,"password":true,"port":22,"keys":null}""")!.Keys);
        Assert.Null(SshState.Parse("nothing"));
    }

    [Fact]
    public void TheCommandToType()
    {
        Assert.Equal("ssh me@10.0.0.2", SshAddress.Command("me", "10.0.0.2", 22));
        Assert.Equal("ssh -p 2222 \"a b@10.0.0.2\"", SshAddress.Command("a b", "10.0.0.2", 2222));
    }

    [Fact]
    public async Task WhenClosedItCanOnlyBeTurnedOff()
    {
        var backend = new FakeBackend
        {
            Control = RemoteControl.Parse("""{"schema":1,"closed":[{"function":"ssh","reason":{"en":"Why."}}]}"""u8.ToArray(), "0.1.0")!,
        };
        var vm = new SshViewModel(backend, () => [], "me");
        await vm.LoadAsync();
        Assert.Equal("Why.", vm.Closed!.En);
        Assert.False(await vm.ChangeAsync(SshChange.PasswordOff));
        Assert.True(await vm.ChangeAsync(SshChange.Off));
        Assert.False(await vm.ChangeAsync(SshChange.On));
        Assert.False(vm.IsOn);
    }

    [Fact]
    public async Task PasswordsStayWithoutAKey()
    {
        var backend = new FakeBackend { Ssh = new SshState(true, false, true, 22, null) };
        var vm = new SshViewModel(backend, () => ["10.0.0.2"], "me");
        await vm.LoadAsync();
        Assert.False(vm.IsOn);
        Assert.Empty(vm.Commands);
        Assert.True(await vm.ChangeAsync(SshChange.On));
        Assert.Equal(["ssh me@10.0.0.2"], vm.Commands);
        Assert.False(await vm.ChangeAsync(SshChange.PasswordOff));
        Assert.Equal("no_key", vm.ErrorCode);
        Assert.True(vm.State!.Password);
        Assert.True(await vm.ChangeAsync(SshChange.AddKey, Key));
        Assert.True(await vm.ChangeAsync(SshChange.PasswordOff));
        Assert.False(vm.State!.Password);
        Assert.Equal([Key], vm.Keys);
    }

    // As Get-Setting in scripts/ssh.ps1.
    [Fact]
    public void TheConfigurationOfTheServer()
    {
        string[] lines = ["#Port 23", "  port 2222", "Port 24", "PasswordAuthentication", "Match Group administrators", "PasswordAuthentication no"];
        Assert.Equal("2222", SshConfig.Setting(lines, "Port", "22"));
        Assert.Equal("yes", SshConfig.Setting(lines, "PasswordAuthentication", "yes"));
        Assert.Equal("22", SshConfig.Setting([], "Port", "22"));
        Assert.Equal([Key], SshConfig.Keys(["# mine", "", " " + Key + " "]));
    }

    [Fact]
    public async Task TheLastStateIsThereWhileTheNewOneIsRead()
    {
        var slow = new TaskCompletionSource();
        var backend = new FakeBackend { Ssh = new SshState(true, false, true, 22, null), Slow = { ["ssh"] = slow.Task } };
        backend.Last = new KnownView(null, null, new SshState(true, true, true, 22, null));
        var vm = new SshViewModel(backend, () => [], "me");
        var on = new TaskCompletionSource();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.IsOn) && vm.IsOn) on.TrySetResult(); };
        var load = vm.LoadAsync();
        await on.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(vm.IsBusy);
        slow.SetResult();
        await load;
        Assert.False(vm.IsOn);
    }
}
