// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.ViewModels;

// The settings of the monitor in the tray and on the desktop. The readings
// are its own to show.
public sealed class MonitorViewModel(IToolBackend backend) : ViewModelBase
{
    private bool _isLoaded;
    // False until the first answer: the page says nothing yet.
    public bool IsMissing => _isLoaded && _options is null;

    private MonitorOptions? _options;

    // Null: not installed, and the page has no settings for it.
    public MonitorOptions? Options
    {
        get => _options;
        private set { if (Set(ref _options, value)) Raise(nameof(HasOptions)); }
    }

    public bool HasOptions => _options is not null;

    public Task LoadOptionsAsync() => RunAsync(async () =>
    {
        Options = await backend.GetMonitorOptionsAsync();
        _isLoaded = true;
        Raise(nameof(IsMissing));
    });

    // What the menu of the monitor itself changed. True: something is new.
    public async Task<bool> RefreshOptionsAsync()
    {
        MonitorOptions? now;
        try { now = await backend.GetMonitorOptionsAsync(); }
        catch (Exception) { return false; }     // the next second again
        if (now == Options) return false;
        Options = now;
        return true;
    }

    public Task SetOptionsAsync(MonitorOptions options) => RunAsync(async () =>
    {
        await backend.SetMonitorOptionsAsync(options);
        Options = await backend.GetMonitorOptionsAsync();
    });

    public Task ResetPlaceAsync() => RunAsync(() => backend.ResetMonitorPlaceAsync());

    public Task ShowMonitorAsync() => RunAsync(() => backend.ShowMonitorAsync());
}
