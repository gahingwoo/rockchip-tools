// SPDX-License-Identifier: GPL-2.0-only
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
    Task InstallUpdateAsync(string id, CancellationToken ct = default);
    Task SetDefaultBootEntryAsync(string id, CancellationToken ct = default);
    Task<string> CollectLogsAsync(CancellationToken ct = default);
}
