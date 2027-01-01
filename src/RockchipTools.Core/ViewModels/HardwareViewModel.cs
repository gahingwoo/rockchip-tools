// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;

namespace RockchipTools.Core.ViewModels;

// One line of the Hardware page: a switch for on and off, else a choice.
public sealed class HardwareRow : ViewModelBase
{
    private readonly HardwareSetting _s;
    private readonly List<long?> _values;
    private readonly Action _changed;
    private int _selected;

    public HardwareRow(HardwareSetting s, IUpdateTexts texts, string language, bool lacksVulkan, Action changed)
    {
        (_s, _changed) = (s, changed);
        string In(LocalizedText t) => language.StartsWith("zh", StringComparison.Ordinal) ? t.Zh : t.En;
        string Label(long v) => s.Values.FirstOrDefault(x => x.Value == v) is { } x ? In(x.Label) : v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Title = In(s.Title);
        Description = In(s.Description);
        _values = s.Values.Select(v => (long?)v.Value).ToList();
        var options = s.Values.Select(v => v.Value == s.Default ? string.Format(texts.Get("IsDefault"), In(v.Label)) : In(v.Label)).ToList();
        if (s.Default is null)
        {
            // The driver looks at the board.
            _values.Insert(0, null);
            options.Insert(0, texts.Get("DriverDecides"));
        }
        Options = options;
        IsSwitch = s.Default is not null && s.Values.Count == 2 && s.Values.Any(v => v.Value == 0) && s.Values.Any(v => v.Value == 1);
        (OnText, OffText) = IsSwitch ? (Label(1), Label(0)) : ("", "");
        _selected = Math.Max(0, _values.IndexOf(s.Stored ?? s.Default));
        Saved = _selected;
        State = string.Join(" ", new[]
        {
            IsSwitch ? string.Format(texts.Get("DefaultIs"), Label(s.Default!.Value)) : "",
            s.InForce is long now ? string.Format(texts.Get("InForce"), Label(now)) : "",
        }.Where(t => t.Length > 0));
        HasRuntimeLink = s.Id == "gpu.vulkan" && lacksVulkan;
    }

    public string Id => _s.Id;
    public string Title { get; }
    public string Description { get; }
    public IReadOnlyList<string> Options { get; }
    public bool IsSwitch { get; }
    public bool IsChoice => !IsSwitch;
    // Beside the switch: its own words are in the language of Windows.
    public string OnText { get; }
    public string OffText { get; }
    // The default, and what the driver runs with now.
    public string State { get; }
    public bool HasState => State.Length > 0;
    // Windows has no vulkan-1.dll.
    public bool HasRuntimeLink { get; }

    public int Selected
    {
        get => _selected;
        // A list that is being taken away says -1.
        set
        {
            if (value < 0 || value >= _values.Count || !Set(ref _selected, value)) return;
            Raise(nameof(IsOn));
            _changed();
        }
    }

    public bool IsOn
    {
        get => _values[_selected] == 1;
        set { if (IsSwitch) Selected = _values.IndexOf(value ? 1 : 0); }
    }

    private int Saved { get; }
    public bool IsChanged => _selected != Saved;
    // Null: the default, so the value goes away.
    public long? Wanted => _values[_selected] == _s.Default ? null : _values[_selected];
    public bool IsStored => _s.Stored is not null;
    // The driver runs with something else than what is chosen here. Where nothing
    // is chosen it is no news: an older driver can have another default.
    public bool WaitsForRestart => _s.InForce is long now && _s.Stored is long c && c != now;
    public string Group => _s.Group;
}

public sealed record HardwareGroup(string Name, IReadOnlyList<HardwareRow> Rows);

// The settings of the graphics driver that are open on this computer. Nothing
// is written before "Save", which takes all changes at once.
public sealed class HardwareViewModel(IToolBackend backend, IUpdateTexts texts, IUpdateTexts errors, string language, IUpdateTexts? states = null) : ViewModelBase
{
    private IReadOnlyList<HardwareGroup> _groups = [];
    private string _result = "";
    private bool _saved, _wasTakenBack, _isSaving;

    public IReadOnlyList<HardwareGroup> Groups { get => _groups; private set => Set(ref _groups, value); }
    private IEnumerable<HardwareRow> Rows => _groups.SelectMany(g => g.Rows);

    public bool IsEmpty => !Rows.Any() && !HasNpu;

    // The neural processor has nothing to choose here.
    private NpuInfo? _npu;
    public bool HasNpu => _npu is not null;
    public string NpuState => _npu is null ? "" : _npu.State == Devices.DeviceState.Error
        ? string.Format((states ?? texts).Get("State_Error"), _npu.Problem) : (states ?? texts).Get("State_" + _npu.State);
    public string NpuDetails => string.Join(" ", new[]
    {
        _npu is { Cores: > 0 } ? string.Format(texts.Get("NpuCores"), _npu.Cores) : "",
        _npu?.Version is string v ? string.Format(texts.Get("NpuDriver"), v) : "",
    }.Where(t => t.Length > 0));
    public bool CanSave => !IsBusy && Rows.Any(r => r.IsChanged);
    public bool CanReset => !IsBusy && Rows.Any(r => r.IsStored);
    public bool NeedsRestart => _saved || Rows.Any(r => r.WaitsForRestart);
    // Nobody confirmed the last change of a display setting.
    public bool WasTakenBack { get => _wasTakenBack; private set => Set(ref _wasTakenBack, value); }
    public bool HasDisplay => _groups.Any(g => g.Rows.Any(r => r.Group == HardwareSetting.Display));
    public string Result { get => _result; private set { if (Set(ref _result, value)) Raise(nameof(HasResult)); } }
    public bool HasResult => _result.Length > 0;

    // Is there anything to show on this computer?
    public static bool MayShow(RemoteControl control) => control.IsOpen(RemoteControl.HardwareNpu) || RemoteControl.Settings.Any(control.IsOpen);

    public Task LoadAsync() => RunAsync(async () =>
    {
        var state = await backend.GetHardwareAsync();
        _npu = backend.Control.IsOpen(RemoteControl.HardwareNpu) ? state.Npu : null;
        foreach (var name in new[] { nameof(HasNpu), nameof(NpuState), nameof(NpuDetails) }) Raise(name);
        // A choice that is not saved yet stays when only the page is opened again.
        if (!_isSaving && Rows.Any(r => r.IsChanged)) return;
        WasTakenBack = state.WasTakenBack;
        var open = state.Settings.Where(s => backend.Control.IsOpen(s.Id)).ToList();
        Groups = new[] { HardwareSetting.Display, HardwareSetting.Video, HardwareSetting.Graphics }
            .Select(g => new HardwareGroup(texts.Get("Group_" + g), open.Where(s => s.Group == g)
                .Select(s => new HardwareRow(s, texts, language, state.LacksVulkanRuntime, Changed)).ToList()))
            .Where(g => g.Rows.Count > 0).ToList();
        Changed();
    });

    public Task SaveAsync() => WriteAsync(Rows.Where(r => r.IsChanged).ToDictionary(r => r.Id, r => r.Wanted));

    public Task ResetAsync() => WriteAsync(Rows.Where(r => r.IsStored).ToDictionary(r => r.Id, _ => (long?)null));

    private async Task WriteAsync(Dictionary<string, long?> values)
    {
        if (IsBusy || values.Count == 0) return;
        Result = "";
        await RunAsync(async () => await backend.SetHardwareAsync(values));
        if (ErrorCode is string code)
        {
            var text = errors.Get("Error_" + code);
            Result = text.Length > 0 ? text : string.Format(errors.Get("ErrorOther"), code);
            Changed();
            return;
        }
        _saved = true;
        _isSaving = true;
        try { await LoadAsync(); }
        finally { _isSaving = false; }
    }

    private void Changed()
    {
        foreach (var name in new[] { nameof(IsEmpty), nameof(CanSave), nameof(CanReset), nameof(NeedsRestart), nameof(HasDisplay) }) Raise(name);
    }

    // The buttons follow IsBusy.
    public void BusyChanged() => Changed();
}
