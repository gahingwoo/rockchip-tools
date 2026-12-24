// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.ViewModels;

public sealed record ProblemRow(string Id, string Title, Uri? Link, bool HasLink);

public sealed class HelpViewModel : ViewModelBase
{
    private readonly IToolBackend _backend;
    private IReadOnlyList<ProblemRow> _problems = Array.Empty<ProblemRow>();
    private string? _logPath;

    public HelpViewModel(IToolBackend backend)
    {
        _backend = backend;
    }

    public IReadOnlyList<ProblemRow> Problems { get => _problems; private set => Set(ref _problems, value); }

    // Where the last collected logs were saved, or null.
    public string? LogPath
    {
        get => _logPath;
        private set { if (Set(ref _logPath, value)) Raise(nameof(HasLogPath)); }
    }

    public bool HasLogPath => !string.IsNullOrEmpty(_logPath);

    public Task LoadAsync(CancellationToken ct = default) => RunAsync(async () =>
    {
        var problems = await _backend.GetKnownProblemsAsync(ct);
        Problems = problems.Select(ToRow).ToList();
    });

    public Task CollectLogsAsync(CancellationToken ct = default) => RunAsync(async () =>
    {
        LogPath = null;
        LogPath = await _backend.CollectLogsAsync(ct);
    });

    private static ProblemRow ToRow(KnownProblem p)
    {
        Uri? link = null;
        if (!string.IsNullOrEmpty(p.Url) &&
            Uri.TryCreate(p.Url, UriKind.Absolute, out var parsed) &&
            (parsed.Scheme == Uri.UriSchemeHttps || parsed.Scheme == Uri.UriSchemeHttp))
        {
            link = parsed;
        }
        return new ProblemRow(p.Id, p.Title, link, link is not null);
    }
}
