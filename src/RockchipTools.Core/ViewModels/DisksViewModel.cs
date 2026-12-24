// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;

namespace RockchipTools.Core.ViewModels;

public sealed record DiskRow(string Name, string Bus, string Size, string Free);
public sealed record BootRow(string Id, string Name, bool IsDefault);

public sealed class DisksViewModel : ViewModelBase
{
    private readonly IToolBackend _backend;
    private IReadOnlyList<DiskRow> _disks = Array.Empty<DiskRow>();
    private IReadOnlyList<BootRow> _bootEntries = Array.Empty<BootRow>();

    public DisksViewModel(IToolBackend backend)
    {
        _backend = backend;
    }

    public IReadOnlyList<DiskRow> Disks { get => _disks; private set => Set(ref _disks, value); }
    public IReadOnlyList<BootRow> BootEntries { get => _bootEntries; private set => Set(ref _bootEntries, value); }

    public Task LoadAsync(CancellationToken ct = default) => RunAsync(async () =>
    {
        var overview = await _backend.GetOverviewAsync(ct);
        Disks = overview.Disks
            .Select(d => new DiskRow(d.Name, d.Bus ?? "-", FormatSize(d.SizeBytes), FormatSize(d.FreeBytes)))
            .ToList();
        await ReloadBootAsync(ct);
    });

    public Task SetDefaultAsync(string id, CancellationToken ct = default) => RunAsync(async () =>
    {
        await _backend.SetDefaultBootEntryAsync(id, ct);
        await ReloadBootAsync(ct);
    });

    private async Task ReloadBootAsync(CancellationToken ct)
    {
        var entries = await _backend.GetBootEntriesAsync(ct);
        BootEntries = entries.Select(e => new BootRow(e.Id, e.Name, e.IsDefault)).ToList();
    }

    // Decimal units, as printed on the disk.
    public static string FormatSize(long? bytes)
    {
        if (bytes is null) return "-";
        double gb = bytes.Value / 1e9;
        return gb >= 1
            ? gb.ToString("0.0", CultureInfo.InvariantCulture) + " GB"
            : (bytes.Value / 1e6).ToString("0", CultureInfo.InvariantCulture) + " MB";
    }
}
