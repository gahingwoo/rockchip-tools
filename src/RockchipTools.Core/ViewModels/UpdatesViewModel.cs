// SPDX-License-Identifier: GPL-2.0-only
using System.ComponentModel;

namespace RockchipTools.Core.ViewModels;

public sealed record UpdateRow(string Id, string Kind, string Installed, string Available, bool HasUpdate);

public sealed class UpdatesViewModel : ViewModelBase
{
    public const string KindDrivers = "drivers";
    public const string KindGraphics = "graphics";
    public const string KindFirmware = "firmware";

    private readonly IToolBackend _backend;
    private IReadOnlyList<UpdateRow> _drivers = Array.Empty<UpdateRow>();
    private IReadOnlyList<UpdateRow> _graphics = Array.Empty<UpdateRow>();
    private IReadOnlyList<UpdateRow> _firmware = Array.Empty<UpdateRow>();

    public UpdatesViewModel(IToolBackend backend)
    {
        _backend = backend;
        PropertyChanged += OnOwnPropertyChanged;
    }

    public IReadOnlyList<UpdateRow> Drivers { get => _drivers; private set => Set(ref _drivers, value); }
    public IReadOnlyList<UpdateRow> Graphics { get => _graphics; private set => Set(ref _graphics, value); }
    public IReadOnlyList<UpdateRow> Firmware { get => _firmware; private set => Set(ref _firmware, value); }

    public bool AnyAvailable =>
        _drivers.Any(r => r.HasUpdate) || _graphics.Any(r => r.HasUpdate) || _firmware.Any(r => r.HasUpdate);

    // True when "install all" would also write firmware.
    public bool FirmwareAvailable => _firmware.Any(r => r.HasUpdate);

    public bool CanInstallAll => AnyAvailable && !IsBusy;

    public bool IsFirmware(string id) => _firmware.Any(r => r.Id == id);

    public Task LoadAsync(CancellationToken ct = default) => RunAsync(() => ReloadAsync(ct));

    public Task InstallAsync(string id, CancellationToken ct = default) => RunAsync(async () =>
    {
        await _backend.InstallUpdateAsync(id, ct);
        await ReloadAsync(ct);
    });

    public Task InstallAllAsync(CancellationToken ct = default) => RunAsync(async () =>
    {
        var ids = _drivers.Concat(_graphics).Concat(_firmware)
            .Where(r => r.HasUpdate).Select(r => r.Id).ToList();
        foreach (var id in ids)
            await _backend.InstallUpdateAsync(id, ct);
        await ReloadAsync(ct);
    });

    private async Task ReloadAsync(CancellationToken ct)
    {
        var overview = await _backend.GetOverviewAsync(ct);
        Drivers = Rows(overview, KindDrivers);
        Graphics = Rows(overview, KindGraphics);
        Firmware = Rows(overview, KindFirmware);
        Raise(nameof(AnyAvailable));
        Raise(nameof(FirmwareAvailable));
        Raise(nameof(CanInstallAll));
    }

    private static IReadOnlyList<UpdateRow> Rows(Overview overview, string kind) =>
        overview.Updates
            .Where(u => u.Kind == kind)
            .Select(u => new UpdateRow(
                u.Id,
                u.Kind,
                u.Installed ?? "-",
                u.Available ?? "-",
                u.Available is not null && u.Available != u.Installed))
            .ToList();

    private void OnOwnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IsBusy)) Raise(nameof(CanInstallAll));
    }
}
