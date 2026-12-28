// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.ViewModels;

public sealed class HelpViewModel(IToolBackend backend) : ViewModelBase
{
    private string? _path;

    // Where the last diagnostics were saved, or null.
    public string? DiagnosticsPath
    {
        get => _path;
        private set { if (Set(ref _path, value)) Raise(nameof(HasDiagnostics)); }
    }

    public bool HasDiagnostics => !string.IsNullOrEmpty(_path);

    public Task CollectAsync(bool full, CancellationToken ct = default) => RunAsync(async () =>
    {
        DiagnosticsPath = null;
        DiagnosticsPath = await backend.CollectDiagnosticsAsync(full, ct);
    });
}
