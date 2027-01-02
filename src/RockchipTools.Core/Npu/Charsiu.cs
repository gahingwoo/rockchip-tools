// SPDX-License-Identifier: GPL-2.0-only
using System.Globalization;
using System.Text.RegularExpressions;
using RockchipTools.Core.Update;

namespace RockchipTools.Core.Npu;

// Bytes: the model and what charsiu keeps for it. InUse: what charsiu runs without a name.
public sealed record NpuModel(string Name, string Path, long Bytes, bool InUse);

// Device: null when no NPU runs with a driver; FindNpuAsync knows more, later.
// HasTools: charsiu is here. HasDesktop: Charsiu Desktop is.
public sealed record NpuOverview(NpuInfo? Device, int? Millicelsius, bool HasTools, bool HasDesktop, IReadOnlyList<NpuModel> Models, long? FreeBytes)
{
    // Since 0.4.3 Charsiu Desktop uses a service that is on, in place of a server of its own.
    public bool DesktopShares { get; init; }
}

// OnNpu: false when charsiu took the CPU.
public sealed record NpuSpeed(double PerSecond, bool OnNpu);

// What charsiu (npu\charsiu.ps1 in our folder) keeps for this user. Read here,
// because PowerShell takes seconds to start on a board; what removes or runs a
// model is charsiu's own command.
public sealed partial class Charsiu(string home, string models)
{
    public const string Script = "charsiu.ps1";

    // As charsiu.ps1 finds them.
    public static Charsiu Of(Func<string, string?> variable, string localAppData)
    {
        static string? Said(string? s) => string.IsNullOrEmpty(s) ? null : s;
        var home = Said(variable("CHARSIU_HOME")) ?? Path.Combine(localAppData, "charsiu");
        return new Charsiu(home, Said(variable("CHARSIU_MODELS")) ?? Path.Combine(home, "models"));
    }

    public string Folder => models;

    public IReadOnlyList<NpuModel> Models()
    {
        try
        {
            if (!Directory.Exists(models)) return [];
            var current = Current();
            var files = new DirectoryInfo(models).GetFiles("*.gguf").Where(f => !f.Name.StartsWith("mmproj-", StringComparison.OrdinalIgnoreCase)).ToList();
            return files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Select(f => new NpuModel(Path.GetFileNameWithoutExtension(f.Name), f.FullName, f.Length + Beside(f),
                    files.Count == 1 || f.FullName.Equals(current, StringComparison.OrdinalIgnoreCase))).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    // What "charsiu rm" takes away with it.
    private long Beside(FileInfo f)
    {
        long sum = 0;
        void Add(string folder, string pattern)
        {
            if (Directory.Exists(folder)) sum += new DirectoryInfo(folder).GetFiles(pattern).Sum(x => x.Length);
        }
        Add(models, f.Name + ".wcache");
        Add(models, f.Name + ".wcache.pk");
        Add(models, f.Name + ".aclip");
        Add(Path.Combine(home, "aclip"), f.Name + ".*.aclip");
        Add(Path.Combine(home, "cache"), f.Name + "-*.wcache");
        Add(Path.Combine(home, "cache"), f.Name + "-*.wcache.pk");
        return sum;
    }

    // path below [model] in config.ini.
    private string? Current()
    {
        var config = Path.Combine(home, "config.ini");
        if (!File.Exists(config)) return null;
        var section = "";
        foreach (var line in File.ReadLines(config).Select(l => l.Trim()))
        {
            if (line.StartsWith('[')) section = line.Trim('[', ']').Trim();
            else if (section == "model" && line.Split('=', 2) is [var key, var value] && key.Trim() == "path") return value.Trim();
        }
        return null;
    }

    public long? FreeBytes()
    {
        try
        {
            var folder = Directory.Exists(models) ? models : home;
            return Path.GetPathRoot(Path.GetFullPath(folder)) is { Length: > 0 } root ? new DriveInfo(root).AvailableFreeSpace : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    // Only one that is in the list: no other file is removed or run.
    public string Known(string path) => Models().Any(m => m.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) && !path.Contains('"')
        ? path : throw new UpdateException("model_gone");

    public static string Arguments(string script, string rest) => $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" {rest}";

    public static string RemoveWords(string model) => $"rm -f \"{model}\"";

    // What "charsiu bench" asks, of a model of one's own choice.
    public static string TestWords(string model) => $"run \"{model}\" -p \"The capital of France is\" -n 64 --ignore-eos -q";

    // "[load 110 ms | staging 6885 ms | prompt ... | gen 64 tok in 2291 ms, 27.93 tok/s | ...]"
    // Only the NPU has a staging.
    public static NpuSpeed? Speed(IEnumerable<string> lines) =>
        lines.Select(l => Generated().Match(l)).LastOrDefault(m => m.Success) is { } m &&
        double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var speed) && speed > 0
            ? new NpuSpeed(speed, m.Groups[1].Value.Contains("staging", StringComparison.Ordinal)) : null;

    [GeneratedRegex(@"^(.*)\bgen \d+ tok in \d+ ms, ([0-9]+(?:\.[0-9]+)?) tok/s")]
    private static partial Regex Generated();
}
