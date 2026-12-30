// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;

namespace RockchipTools.Core.ViewModels;

// The switch on "Settings and about". errors: Updates.resw, which has the codes.
public sealed class VulkanViewModel(IToolBackend backend, IUpdateTexts errors) : ViewModelBase
{
    private VulkanState? _state;
    private bool _needsRestart;
    private string _result = "";

    public bool IsShown => _state is not null;
    public bool IsOn => _state is { On: true };
    public bool LacksRuntime => _state is { HasRuntime: false };
    public bool NeedsRestart { get => _needsRestart; private set => Set(ref _needsRestart, value); }
    public string Result { get => _result; private set { if (Set(ref _result, value)) Raise(nameof(HasResult)); } }
    public bool HasResult => _result.Length > 0;

    public Task LoadAsync() => RunAsync(async () => Show(await backend.GetVulkanAsync()));

    public async Task SetAsync(bool on)
    {
        if (IsBusy || _state is null || on == IsOn) return;
        Result = "";
        await RunAsync(async () => await backend.SetVulkanAsync(on));
        if (ErrorCode is string code)
        {
            var text = errors.Get("Error_" + code);
            Result = text.Length > 0 ? text : string.Format(errors.Get("ErrorOther"), code);
        }
        else NeedsRestart = true;
        // What is there now, also when Windows said no.
        await LoadAsync();
    }

    private void Show(VulkanState? s)
    {
        _state = s;
        Raise(nameof(IsShown));
        Raise(nameof(IsOn));
        Raise(nameof(LacksRuntime));
    }
}
