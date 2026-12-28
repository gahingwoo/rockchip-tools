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
        private set
        {
            if (!Set(ref _options, value)) return;
            Raise(nameof(HasOptions));
            Raise(nameof(HasOpacity));
        }
    }

    public bool HasOptions => _options is not null;

    public bool HasOpacity => _options?.HasOpacity == true;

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
        int before = _writes;
        try { now = await backend.GetMonitorOptionsAsync(); }
        catch (Exception) { return false; }     // the next second again
        // Read before a change of this page and answered after it.
        if (now == Options || IsBusy || before != _writes) return false;
        Options = now;
        return true;
    }

    public Task SetOptionsAsync(MonitorOptions options) => RunAsync(async () =>
    {
        _writes++;
        await backend.SetMonitorOptionsAsync(options);
        Options = await backend.GetMonitorOptionsAsync();
    });

    private int _writes;
    private int? _opacity;
    private bool _writingOpacity;

    // Between two writes while the slider moves.
    public TimeSpan OpacityPause { get; init; } = TimeSpan.FromMilliseconds(100);

    // For every step of the slider: the first is written at once, then the
    // latest after each pause, so the one where the user lets go always is.
    // Null: back to how the monitor has it by itself.
    public Task SetOpacityAsync(int? percent)
    {
        _opacity = percent;
        if (_writingOpacity) return Task.CompletedTask;
        _writingOpacity = true;
        return RunAsync(async () =>
        {
            try
            {
                int? written;
                do
                {
                    written = _opacity;
                    _writes++;
                    await backend.SetMonitorOpacityAsync(written);
                    if (Options is { } o) Options = o with { Opacity = written };
                    await Task.Delay(OpacityPause);
                } while (_opacity != written);
            }
            finally { _writingOpacity = false; }
        });
    }

    public Task ResetPlaceAsync() => RunAsync(() => backend.ResetMonitorPlaceAsync());

    public Task ShowMonitorAsync() => RunAsync(() => backend.ShowMonitorAsync());
}
