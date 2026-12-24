// SPDX-License-Identifier: GPL-2.0-only
using System.Collections.ObjectModel;

namespace RockchipTools.Core.ViewModels;

// One row of the Hardware page. Immutable: a reload replaces the rows.
public sealed class HardwareSettingItem
{
    public HardwareSettingItem(SettingInfo info)
    {
        Id = info.Id;
        Kind = info.Kind;
        Value = info.Value;
        Default = info.Default;
        Choices = info.Choices;
        RestartNeeded = info.RestartNeeded;
        Title = info.Title;
        Description = info.Description;
    }

    public LocalizedText? Title { get; }
    public LocalizedText? Description { get; }

    public string Id { get; }
    public string Kind { get; }
    public string? Value { get; }
    public string Default { get; }
    public IReadOnlyList<string> Choices { get; }
    public bool RestartNeeded { get; }

    public bool IsBool => Kind == "bool";
    public bool IsEnum => !IsBool;

    // Unknown value falls back to the default.
    public bool IsOn => HardwareViewModel.IsTrue(Value ?? Default);
    public string CurrentChoice => Value ?? Default;
}

public sealed class HardwareViewModel : ViewModelBase
{
    private readonly IToolBackend _backend;
    private bool _isEmpty;

    public HardwareViewModel(IToolBackend backend)
    {
        _backend = backend;
    }

    public ObservableCollection<HardwareSettingItem> Items { get; } = new();

    // True after a load that returned no settings.
    public bool IsEmpty { get => _isEmpty; private set => Set(ref _isEmpty, value); }

    public static bool IsTrue(string? value) =>
        value is not null &&
        (value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
                      || string.Equals(value, "on", StringComparison.OrdinalIgnoreCase));

    public Task LoadAsync(CancellationToken ct = default) => RunAsync(() => ReloadAsync(ct));

    public Task SetAsync(string id, string value, CancellationToken ct = default) =>
        RunAsync(async () =>
        {
            await _backend.SetSettingAsync(id, value, ct);
            await ReloadAsync(ct);
        });

    public Task SetBoolAsync(string id, bool on, CancellationToken ct = default) =>
        SetAsync(id, on ? "true" : "false", ct);

    private async Task ReloadAsync(CancellationToken ct)
    {
        IReadOnlyList<SettingInfo> list = await _backend.GetSettingsAsync(ct);
        Items.Clear();
        foreach (SettingInfo info in list)
        {
            Items.Add(new HardwareSettingItem(info));
        }
        IsEmpty = Items.Count == 0;
    }
}
