// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RockchipTools.Core.Update;

// Starts the elevated helper and returns the stream to it.
public interface IHelperStarter
{
    // Null when this program does not run from its place in Program Files.
    bool IsAvailable { get; }

    // Throws UpdateException "rights_refused" when the user says no.
    Task<Stream> StartAsync(CancellationToken ct);
}

// The window's side of the talk described at HelperServer.
public sealed class HelperClient(Stream stream) : IAsyncDisposable
{
    private readonly HelperWire _wire = new(stream);

    public async Task SendListAsync(LoadedCatalog list, CancellationToken ct)
    {
        if (list.Manifest is null || list.Signature is null) return;
        var message = new JsonObject
        {
            ["do"] = "list",
            ["manifest"] = Convert.ToBase64String(list.Manifest),
            ["signature"] = Convert.ToBase64String(list.Signature),
        };
        // Too large for one message: the helper then asks GitHub itself.
        if (list.Manifest.Length < 700_000) await _wire.SendAsync(message, ct).ConfigureAwait(false);
    }

    // Returns what needs a restart of Windows and how it went.
    public Task<(UpdateOutcome Outcome, bool Restart)> InstallAsync(
        string id, string version, string file, IProgress<UpdateProgress>? progress, CancellationToken ct, DriverWay way = DriverWay.Update) =>
        RunAsync(new JsonObject { ["do"] = "install", ["id"] = id, ["version"] = version, ["way"] = way.ToString() }, id, file, progress, ct);

    // The driver package that is on this disk already.
    public Task<(UpdateOutcome Outcome, bool Restart)> RepairAsync(
        IProgress<UpdateProgress>? progress, CancellationToken ct, DriverWay way = DriverWay.Update) =>
        RunAsync(new JsonObject { ["do"] = "repair", ["way"] = way.ToString() }, Products.Drivers, null, progress, ct);

    private async Task<(UpdateOutcome Outcome, bool Restart)> RunAsync(
        JsonObject question, string id, string? file, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        // One cancel at most. What cannot be stopped goes on to its end.
        using var hook = ct.Register(() => _ = TrySendAsync("cancel"));
        try
        {
            await _wire.SendAsync(question).ConfigureAwait(false);
            while (await _wire.ReceiveAsync().ConfigureAwait(false) is (byte Kind, byte[] Content) frame)
            {
                if (frame.Kind != HelperWire.Json) continue;
                var m = HelperWire.ReadJson(frame.Content);
                switch (Text(m, "say"))
                {
                    case "send" when file is not null:
                        await SendFileAsync(id, file, progress, ct).ConfigureAwait(false);
                        break;
                    case "step":
                        int? percent = m.TryGetProperty("percent", out var p) && p.TryGetInt32OrNull() is int n ? n : null;
                        progress?.Report(new UpdateProgress(id, Text(m, "step") ?? "", percent,
                            m.TryGetProperty("cancel", out var c) && c.ValueKind == JsonValueKind.True));
                        break;
                    case "done":
                        return (new UpdateOutcome(id, null, false),
                            m.TryGetProperty("restart", out var r) && r.ValueKind == JsonValueKind.True);
                    case "failed":
                        return (new UpdateOutcome(id, Text(m, "code") ?? "internal",
                            m.TryGetProperty("undone", out var u) && u.ValueKind == JsonValueKind.True) 
                            {
                                Reason = Text(m, "code") == "package_refused" && Text(m, "detail") is { Length: > 0 } d &&
                                    !d.StartsWith("install.cmd:", StringComparison.Ordinal) ? d : null,
                            }, false);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidDataException or JsonException) { }
        return (new UpdateOutcome(id, "helper_gone", false), false);
    }

    // The script's own answer, null when there was none.
    public Task<string?> FixAsync(string id, string language) =>
        AskAsync(new JsonObject { ["do"] = "fix", ["id"] = id, ["language"] = language });

    public Task<string?> SshAsync(SshChange change, string? key) =>
        AskAsync(new JsonObject { ["do"] = "ssh", ["change"] = change.ToString(), ["key"] = key });

    // Null when it was done, else a code. change: a constant of DeviceChanger.
    public async Task<string?> DevicesAsync(string change, IReadOnlyList<string> ids)
    {
        var list = new JsonArray();
        foreach (var id in ids) list.Add((JsonNode)JsonValue.Create(id)!);
        var answer = await AskAsync(new JsonObject { ["do"] = "devices", ["change"] = change, ["ids"] = list }).ConfigureAwait(false);
        return answer switch { "ok" => null, null => "helper_gone", _ => answer };
    }

    // Null when it was done, else a code.
    public async Task<string?> PrepareAsync(string change) =>
        await AskAsync(new JsonObject { ["do"] = "prepare", ["change"] = change }).ConfigureAwait(false) switch { "ok" => null, null => "helper_gone", var code => code };

    // Null when it was done, else a code.
    public async Task<string?> SettingsAsync(IReadOnlyDictionary<string, long?> values)
    {
        var o = new JsonObject();
        foreach (var (id, value) in values) o[id] = value;
        return await AskAsync(new JsonObject { ["do"] = "settings", ["values"] = o }).ConfigureAwait(false) switch { "ok" => null, null => "helper_gone", var code => code };
    }

    private async Task<string?> AskAsync(JsonObject question)
    {
        try
        {
            await _wire.SendAsync(question).ConfigureAwait(false);
            while (await _wire.ReceiveAsync().ConfigureAwait(false) is (byte Kind, byte[] Content) frame)
            {
                if (frame.Kind == HelperWire.Json && HelperWire.ReadJson(frame.Content) is var m && Text(m, "say") == "fixed")
                    return Text(m, "report");
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidDataException or JsonException) { }
        return null;
    }

    private async Task SendFileAsync(string id, string file, IProgress<UpdateProgress>? progress, CancellationToken ct)
    {
        await using var f = File.OpenRead(file);
        var buffer = new byte[256 * 1024];
        long done = 0;
        var shown = -1;
        int n;
        while (!ct.IsCancellationRequested && (n = await f.ReadAsync(buffer, CancellationToken.None).ConfigureAwait(false)) > 0)
        {
            await _wire.SendAsync(HelperWire.Data, buffer.AsMemory(0, n)).ConfigureAwait(false);
            done += n;
            var percent = (int)(done * 100 / f.Length);
            if (percent != shown) progress?.Report(new UpdateProgress(id, "send", shown = percent, true));
        }
        // The helper may wait for more than there is, when its list differs.
        await _wire.SendAsync(new JsonObject { ["do"] = "end" }).ConfigureAwait(false);
    }

    private async Task TrySendAsync(string what)
    {
        try { await _wire.SendAsync(new JsonObject { ["do"] = what }).ConfigureAwait(false); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    public async ValueTask DisposeAsync()
    {
        await TrySendAsync("bye").ConfigureAwait(false);
        await stream.DisposeAsync().ConfigureAwait(false);
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

internal static class JsonExtensions
{
    public static int? TryGetInt32OrNull(this JsonElement e) =>
        e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n) ? n : null;
}
