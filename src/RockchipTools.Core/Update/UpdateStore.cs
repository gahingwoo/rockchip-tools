// SPDX-License-Identifier: GPL-2.0-only
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RockchipTools.Core.Update;

// The user's choices and the last answer, in %LOCALAPPDATA%. The answer is
// only for showing: every install asks again.
public sealed class UpdateStore(string folder)
{
    private string OptionsFile => Path.Combine(folder, "update-options.json");
    private string ListFile => Path.Combine(folder, "last-check.json");
    private string ControlFile => Path.Combine(folder, "control.json");
    private string NoticesFile => Path.Combine(folder, "closed-notices.json");

    public string Folder { get; } = folder;
    public string Downloads => Path.Combine(Folder, "downloads");

    public UpdateOptions ReadOptions()
    {
        if (Read(OptionsFile) is not JsonElement r) return UpdateOptions.Default;
        bool Flag(string name, bool other) => r.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.True || (v.ValueKind != JsonValueKind.False && other) : other;
        var mirrors = r.TryGetProperty("mirrors", out var m) && m.ValueKind == JsonValueKind.Array
            ? m.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => Sources.CleanMirror(x.GetString())).OfType<string>().Take(Sources.MaxMirrors).ToList()
            : [];
        return new UpdateOptions(Flag("auto_check", true), Flag("pre_releases", false), mirrors);
    }

    public void WriteOptions(UpdateOptions o)
    {
        var mirrors = new JsonArray();
        foreach (var m in o.Mirrors) mirrors.Add((JsonNode)JsonValue.Create(m)!);
        Write(OptionsFile, new JsonObject
        {
            ["auto_check"] = o.AutoCheck, ["pre_releases"] = o.PreReleases,
            ["mirrors"] = mirrors,
        });
    }

    public Catalog? ReadCatalog()
    {
        if (Read(ListFile) is not JsonElement r) return null;
        try
        {
            var list = new List<Release>();
            foreach (var x in r.GetProperty("releases").EnumerateArray())
            {
                var tag = x.GetProperty("tag").GetString()!;
                list.Add(new Release(x.GetProperty("repo").GetString()!, tag, ReleaseVersion.Parse(tag),
                    x.GetProperty("pre").GetBoolean(),
                    x.GetProperty("assets").EnumerateArray().Select(a => new ReleaseAsset(
                        a.GetProperty("name").GetString()!, a.GetProperty("path").GetString()!,
                        a.GetProperty("size").GetInt64(), a.GetProperty("sha256").GetString()!)).ToList()));
            }
            return new Catalog(list, r.GetProperty("signed").GetBoolean(), r.GetProperty("time").GetDateTimeOffset());
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    public void WriteCatalog(Catalog c)
    {
        var list = new JsonArray();
        foreach (var x in c.Releases)
        {
            var assets = new JsonArray();
            foreach (var a in x.Assets)
                assets.Add((JsonNode)new JsonObject { ["name"] = a.Name, ["path"] = a.Path, ["size"] = a.Size, ["sha256"] = a.Sha256 });
            list.Add((JsonNode)new JsonObject { ["repo"] = x.Repo, ["tag"] = x.Tag, ["pre"] = x.PreRelease, ["assets"] = assets });
        }
        Write(ListFile, new JsonObject { ["time"] = c.Time, ["signed"] = c.Signed, ["releases"] = list });
    }

    // The control file as it came; it is checked again each time it is read.
    public byte[]? ReadControl()
    {
        try { return File.ReadAllBytes(ControlFile); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public void WriteControl(byte[] file) => Write(ControlFile, file);

    // The notices the user closed, the newest last.
    public IReadOnlyList<string> ReadClosedNotices() =>
        Read(NoticesFile) is JsonElement r && r.TryGetProperty("ids", out var ids) && ids.ValueKind == JsonValueKind.Array
            ? ids.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList() : [];

    public void AddClosedNotice(string id)
    {
        var ids = new JsonArray();
        foreach (var x in ReadClosedNotices().TakeLast(49).Append(id)) ids.Add((JsonNode)JsonValue.Create(x)!);
        Write(NoticesFile, new JsonObject { ["ids"] = ids });
    }

    // What the driver package of one release holds for this board, so that it
    // is read from the server once only.
    public DriverPackage? ReadPackage(string key)
    {
        if (Read(PackageFile(key)) is not JsonElement r) return null;
        try
        {
            return new DriverPackage(r.GetProperty("version").GetString()!, r.GetProperty("drivers").EnumerateArray().Select(d =>
                new PackageDriver(d.GetProperty("dir").GetString()!, d.GetProperty("what").GetString()!,
                    d.GetProperty("inf").GetString()!, d.GetProperty("sha256").GetString()!,
                    DriverVer.Create(d.GetProperty("date").GetString(), d.GetProperty("ver").GetString()))).ToList())
                { HasTable = r.TryGetProperty("table", out var t) && t.ValueKind is JsonValueKind.True or JsonValueKind.False ? t.GetBoolean() : null };
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException) { return null; }
    }

    public void WritePackage(string key, DriverPackage p)
    {
        var drivers = new JsonArray();
        foreach (var d in p.Drivers)
        {
            drivers.Add((JsonNode)new JsonObject
            {
                ["dir"] = d.Dir, ["what"] = d.What, ["inf"] = d.Inf, ["sha256"] = d.Sha256,
                ["date"] = d.Ver is null ? null : $"{d.Ver.Date.Month}/{d.Ver.Date.Day}/{d.Ver.Date.Year}",
                ["ver"] = d.Ver?.Version.ToString(),
            });
        }
        Write(PackageFile(key), new JsonObject { ["version"] = p.Version, ["table"] = p.HasTable, ["drivers"] = drivers });
    }

    private string PackageFile(string key) => Path.Combine(Folder, "driver-package-" + key + ".json");

    internal static JsonElement? Read(string file)
    {
        try
        {
            var data = File.ReadAllBytes(file);
            Work.File(data.Length);
            using var doc = JsonDocument.Parse(data);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    internal void Write(string file, JsonObject o) => Write(file, System.Text.Encoding.UTF8.GetBytes(o.ToJsonString()));

    private void Write(string file, byte[] data)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(file + ".new", data);
            File.Move(file + ".new", file, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
