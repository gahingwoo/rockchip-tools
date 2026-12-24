// SPDX-License-Identifier: GPL-2.0-only
using RockchipTools.Core.Update;

namespace RockchipTools.Core;

// Everything the window can ask for. Read-only calls run as the user.
// Calls that change the system go through the elevated helper and take
// only identifiers from a fixed list, never script text or paths.
public interface IToolBackend
{
    Task<Overview> GetOverviewAsync(CancellationToken ct = default);
    Task<MonitorSample> GetMonitorSampleAsync(CancellationToken ct = default);
    Task<IReadOnlyList<SettingInfo>> GetSettingsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<BootEntry>> GetBootEntriesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<KnownProblem>> GetKnownProblemsAsync(CancellationToken ct = default);

    Task SetSettingAsync(string id, string value, CancellationToken ct = default);
    Task SetDefaultBootEntryAsync(string id, CancellationToken ct = default);
    Task<string> CollectLogsAsync(CancellationToken ct = default);

    // Updates. Progress may be reported from any thread.
    Task<UpdateOptions> GetUpdateOptionsAsync(CancellationToken ct = default);
    Task SetUpdateOptionsAsync(UpdateOptions options, CancellationToken ct = default);
    Task<UpdateOverview> GetUpdatesAsync(CheckMode mode, CancellationToken ct = default);
    Task<UpdatePreview> PreviewUpdatesAsync(IReadOnlyList<string> ids, CancellationToken ct = default);
    // versions: id and version, as the preview showed them.
    Task<UpdateResult> InstallUpdatesAsync(
        IReadOnlyDictionary<string, string> versions, IProgress<UpdateProgress>? progress, CancellationToken ct = default);
}
