// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;

namespace RockchipTools.Core.ViewModels;

public sealed class SshViewModel(IToolBackend backend, Func<IReadOnlyList<string>> addresses, string user) : ViewModelBase
{
    private SshState? _state;
    private IReadOnlyList<string> _commands = [];

    // Null until the first answer.
    public SshState? State
    {
        get => _state;
        private set
        {
            if (!Set(ref _state, value)) return;
            Raise(nameof(IsOn));
            Raise(nameof(Keys));
        }
    }

    public bool IsOn => _state?.On ?? false;

    // Known after the first change, which has the rights to read them.
    public IReadOnlyList<string> Keys => _state?.Keys ?? [];

    // What to type on the other computer, one per address.
    public IReadOnlyList<string> Commands { get => _commands; private set => Set(ref _commands, value); }

    // What it was the last time, then what it is.
    public Task LoadAsync() => RunAsync(async () =>
    {
        if (_state is null && (await backend.GetLastAsync()).Ssh is SshState last) await TakeAsync(last);
        await TakeAsync(await backend.GetSshAsync());
    });

    // The control file closed it. Turning SSH off stays possible.
    public ControlText? Closed => backend.Control.Closed.GetValueOrDefault(RemoteControl.Ssh);

    // True when it is as asked.
    public async Task<bool> ChangeAsync(SshChange change, string? key = null)
    {
        if (Closed is not null && change != SshChange.Off) return false;
        await RunAsync(async () => await TakeAsync(await backend.ChangeSshAsync(change, key)));
        return ErrorCode is null;
    }

    private async Task TakeAsync(SshState? s)
    {
        if (s is null) { ErrorCode = "no_answer"; return; }
        var keys = s.Keys ?? _state?.Keys;
        // Asking every network adapter is nothing for the thread of the window.
        Commands = s.On ? await Task.Run(() => addresses().Select(a => SshAddress.Command(user, a, s.Port)).ToList()) : [];
        State = s with { Keys = keys, Error = null, Detail = "" };
        if (s.Error is not null) ErrorCode = s.Error;
    }
}
