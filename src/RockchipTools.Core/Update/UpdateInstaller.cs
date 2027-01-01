// SPDX-License-Identifier: GPL-2.0-only
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using RockchipTools.Core.Devices;

namespace RockchipTools.Core.Update;

// Undone: what the failed install had changed was taken back.
public sealed class InstallFailedException(string code, string detail, bool undone) : Exception(detail)
{
    public string Code { get; } = code;
    public bool Undone { get; } = undone;
}

// Runs one program of Windows, or one of a checked package, and waits.
public interface IProgramRunner
{
    // file: a full path. line gets each line it prints. Returns the exit code.
    Task<int> RunAsync(string file, string arguments, string folder, Action<string> line, TimeSpan limit);
}

public delegate Task StepReport(string step, int? percent, bool mayCancel);

// How the driver package goes in. All but Update are for Boards.OtherRk3588:
// Plain installs its drivers, Table brings the GPU table too, Remove takes out
// what these two did.
public enum DriverWay { Update, Plain, Table, Remove }

// The last line of install.cmd with /window (README.md of the driver package).
public sealed record PackageResult(string State, IReadOnlyList<string> Codes)
{
    private const string Head = "##result ";

    // Those the window has a text for: Error_pkg_<code>.
    public static readonly string[] Known =
    [
        "wrong_chip", "chip_unsure", "windows_old", "secure_boot", "test_signing", "no_gpu", "other_gpu_driver", "other_table",
        "registers_used", "registers_unknown", "hibernation", "table_not_needed", "clock", "gpu_firmware",
    ];

    public string? Reason => Codes.Where(c => Known.Contains(c)).Select(c => "pkg_" + c).FirstOrDefault();

    public static PackageResult? Parse(string line)
    {
        if (!line.StartsWith(Head, StringComparison.Ordinal)) return null;
        try
        {
            using var doc = JsonDocument.Parse(line[Head.Length..]);
            return new PackageResult(doc.RootElement.GetProperty("state").GetString() ?? "",
                doc.RootElement.GetProperty("codes").EnumerateArray().Select(c => c.GetString() ?? "").ToList());
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }
}

// The elevated install of each product. Everything it unpacks and runs lies
// below the program's folder in Program Files, where only administrators
// write, and was compared with the hash of the release list there.
public sealed class UpdateInstaller(Machine machine, AppLayout layout, IProgramRunner runner, string windowsFolder)
{
    private const long MaxUnpacked = 2L << 30;
    private const int MaxFiles = 20000;

    public Machine Machine { get; } = machine;

    // The program that writes firmware, next to this helper.
    public string FirmwareTool { get; init; } =
        Path.Combine(AppContext.BaseDirectory, "firmware-update", "rockchip-firmware-update.exe");

    private string System32 => Path.Combine(windowsFolder, "System32");
    private string CommandShell => Path.Combine(System32, "cmd.exe");

    public void Log(string text)
    {
        try
        {
            Directory.CreateDirectory(layout.Logs);
            var file = Path.Combine(layout.Logs, "update.log");
            if (File.Exists(file) && new FileInfo(file).Length > 4 << 20) File.Move(file, file + ".old", true);
            File.AppendAllText(file, $"{DateTime.Now:s} {text}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // Refuses before a byte is sent.
    public void Check(Product product, Offer offer, bool signed, DriverWay way = DriverWay.Update)
    {
        ReleaseVersion? have = product.Id switch
        {
            Products.App => ReleaseVersion.Parse(Machine.AppVersion),
            Products.Charsiu => ReleaseVersion.Parse(Machine.CharsiuVersion),
            Products.Firmware => ReleaseVersion.ParseFirmware(Machine.FirmwareText),
            _ => null,
        };
        if (have is not null && offer.Version.CompareTo(have) <= 0) throw new UpdateException("not_newer", offer.Version.ToString());
        if (product.Id == Products.Drivers) BoardFor(way);
        else if (way != DriverWay.Update) throw new UpdateException("bad_item", product.Id);
        if (product.Id == Products.Firmware)
        {
            if (Machine.Board is not Board board) throw new UpdateException("unknown_board");
            if (!board.DirectWrite) throw new UpdateException("firmware_needs_pc");
            // Without a signature nobody can say where the image is from.
            if (!signed) throw new UpdateException("firmware_not_signed");
            if (have is null) throw new UpdateException("firmware_unknown");
            if (!File.Exists(FirmwareTool)) throw new UpdateException("firmware_no_tool");
        }
    }

    // True when Windows has to restart.
    public async Task<bool> InstallAsync(
        Product product, Offer offer, Func<Stream, Task> receive, StepReport step, CancellationToken ct, DriverWay way = DriverWay.Update)
    {
        var work = Path.Combine(layout.Work, Guid.NewGuid().ToString("N")[..8]);
        ClearFolder(layout.Work);
        Directory.CreateDirectory(work);
        try
        {
            CheckSpace(offer.Asset.Size * (product.Id == Products.Firmware ? 4 : 6));
            var file = Path.Combine(work, offer.Asset.Name);
            await step("receive", null, true).ConfigureAwait(false);
            await using (var f = File.Create(file)) await receive(f).ConfigureAwait(false);
            await step("verify", null, true).ConfigureAwait(false);
            if (await Downloader.HashAsync(file, ct).ConfigureAwait(false) != offer.Asset.Sha256)
                throw new UpdateException("hash_mismatch", offer.Asset.Name);
            Log($"{product.Id} {offer.Version}: {offer.Asset.Name} {offer.Asset.Sha256} is right");
            return product.Id switch
            {
                Products.Drivers => await DriversAsync(file, work, offer, step, way, ct).ConfigureAwait(false),
                Products.App => await AppAsync(file, work, offer, step, ct).ConfigureAwait(false),
                Products.Charsiu => await CharsiuAsync(file, work, step, ct).ConfigureAwait(false),
                Products.Firmware => await FirmwareAsync(file, work, offer, step, ct).ConfigureAwait(false),
                _ => throw new UpdateException("bad_item", product.Id),
            };
        }
        finally
        {
            ClearFolder(layout.Work);
        }
    }

    // ---- drivers: the package's own install.cmd /online <board> ----------

    // The name the package gets. Setting up is only for a board of others, whoever asks.
    private string BoardFor(DriverWay way) =>
        (way == DriverWay.Update ? Machine.DriverBoard : Machine.IsOtherRk3588 ? Boards.OtherRk3588 : null) ?? throw new UpdateException("unknown_board");

    private async Task<bool> DriversAsync(string file, string work, Offer offer, StepReport step, DriverWay way, CancellationToken ct)
    {
        var board = BoardFor(way);
        await step("unpack", null, true).ConfigureAwait(false);
        var package = await Task.Run(() => Unpack(file, Path.Combine(work, "p"), ct), ct).ConfigureAwait(false);
        File.Delete(file);
        await RunDriversAsync(package, board, offer.Version.ToString(), step, way, ct).ConfigureAwait(false);
        // Kept: its scripts fetch radio firmware later when there was no network,
        // and it can be installed again without one.
        Keep(package, "drivers");
        return true;
    }

    // Where a program that sets up Windows can leave the unpacked package.
    public string SetupPackage { get; init; } = LocalPackage.SetupFolder;

    // Does only an administrator write this file? Asked for SetupPackage.
    public Func<string, bool> IsAdmins { get; init; } = _ => false;

    // The package that is on this disk already, once more. No network.
    public async Task<bool> RepairDriversAsync(StepReport step, CancellationToken ct, DriverWay way = DriverWay.Update)
    {
        var board = BoardFor(way);
        await step("verify", null, true).ConfigureAwait(false);
        var kept = Path.Combine(layout.Packages, "drivers");
        var found = new[] { kept, SetupPackage }.Where(f => LocalPackage.VersionOf(f, board) is not null &&
                (way != DriverWay.Table || LocalPackage.HasTable(f)))
            .OrderByDescending(f => LocalPackage.VersionOf(f, board)).ToList();
        if (found.Count == 0) throw new UpdateException("no_package");
        ClearFolder(layout.Work);
        try
        {
            foreach (var folder in found)
            {
                ct.ThrowIfCancellationRequested();
                var version = LocalPackage.VersionOf(folder, board)!;
                var package = folder;
                if (folder != kept)
                {
                    // Users may write beside it, so it is copied first and looked at then.
                    package = Path.Combine(layout.Work, "local", "p");
                    if (!await Task.Run(() => LocalPackage.CopyFromSetup(folder, package, IsAdmins), ct).ConfigureAwait(false))
                    {
                        Log($"{folder}: not only administrators could write it, or files are missing");
                        continue;
                    }
                }
                if (!await Task.Run(() => LocalPackage.IsWhole(package), ct).ConfigureAwait(false))
                {
                    Log($"{folder}: files are missing or damaged");
                    continue;
                }
                Log($"drivers {version} again, from {folder}");
                await RunDriversAsync(package, board, version.ToString(), step, way, ct).ConfigureAwait(false);
                if (folder != kept) Keep(package, "drivers");
                return true;
            }
            throw new UpdateException("package_damaged");
        }
        finally
        {
            ClearFolder(layout.Work);
        }
    }

    // The record install.cmd /online rk3588 keeps of what it adds, for /uninstall.
    public string SetupRecord { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "RK3576", "rk3588", "installed.json");

    private async Task RunDriversAsync(string package, string board, string version, StepReport step, DriverWay way, CancellationToken ct)
    {
        var script = Path.Combine(package, "install.cmd");
        var list = Path.Combine(package, "boards", board + ".txt");
        if (!File.Exists(script)) throw new UpdateException("bad_package", "no install.cmd");
        if (!File.Exists(list)) throw new UpdateException("no_board_in_package", board);
        // An older package takes no notice of these switches and says nothing.
        var speaks = board is Boards.OtherRk3588 or Boards.OtherRk3576 && LocalPackage.InterfaceOf(package) >= 1;
        if (way == DriverWay.Table && !LocalPackage.HasTable(package)) throw new UpdateException("package_old", version);
        if (way == DriverWay.Remove)
        {
            await RemoveDriversAsync(script, package, board, version, step, ct).ConfigureAwait(false);
            return;
        }
        // /yes: the window has asked. What /window would switch, PrepareAsync did.
        var switches = !speaks ? (way == DriverWay.Table ? " /gputable /yes" : "") : way switch
        {
            // With the GPU table when ours is there. It never comes by itself.
            DriverWay.Update => " /keep /window",
            DriverWay.Table => " /gputable /window",
            _ => " /window",
        };
        PackageResult? result = null;
        var reasons = new List<string>();
        var first = !File.Exists(SetupRecord);
        var hashes = Directory.EnumerateFiles(Path.Combine(package, "drivers"), "*.inf", SearchOption.AllDirectories)
            .Select(HashOf).ToHashSet();
        var total = Math.Max(1, File.ReadLines(list).Count(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('#')));
        var before = Machine.Drivers().Select(d => d.Oem).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ct.ThrowIfCancellationRequested();

        // From here on it runs to its end.
        await step("install", 0, false).ConfigureAwait(false);
        var staged = 0;
        var code = await runner.RunAsync(CommandShell, $"/d /s /c \"\"{script}\" /online {board}{switches}\"", package, l =>
        {
            Log("  " + l);
            if (speaks) result = PackageResult.Parse(l) ?? result;
            if (l.StartsWith("  - ", StringComparison.Ordinal) && reasons.Count < 5) reasons.Add(l[4..].Trim());
            if (!l.Contains(": staged ", StringComparison.Ordinal)) return;
            staged++;
            _ = step("install", Math.Min(95, staged * 95 / total), false);
        }, TimeSpan.FromMinutes(30)).ConfigureAwait(false);
        // It looked first, and the computer is not the right one or not ready.
        if (result?.State == "restart")
        {
            NoteSetup("signing", version);
            throw new UpdateException("pkg_restart", "install.cmd: test signing is on after a restart");
        }
        if (result?.State == "refused") throw new UpdateException(result.Reason ?? "package_refused", "install.cmd: " + string.Join(", ", result.Codes));
        // Its own words go to the window as they are: nothing here depends on them.
        if (code == 3) throw new UpdateException("package_refused", reasons.Count > 0 ? string.Join('\n', reasons) : "install.cmd: exit 3");
        if (code != 0)
        {
            await step("undo", null, false).ConfigureAwait(false);
            // The first time all of it goes again, by the package's own record.
            var undone = way != DriverWay.Update && first
                ? (await UninstallAsync(script, package, board).ConfigureAwait(false)).Code == 0
                : await UndoDriversAsync(before, hashes, version).ConfigureAwait(false);
            throw new InstallFailedException(result?.Reason ?? "install_failed", $"install.cmd: exit {code}", undone);
        }
        if (way != DriverWay.Update) NoteSetup(way == DriverWay.Table ? "table" : "plain", version);
    }

    // What the package wants to be in place before it runs: "signing" turns test
    // signing on from the next start of Windows, "hibernation" turns that off for
    // the GPU table. Null when it is done, else a code.
    public async Task<string?> PrepareAsync(string change)
    {
        if (!Machine.IsOtherRk3588) return "unknown_board";
        var (file, arguments, no) = change switch
        {
            "signing" => ("bcdedit.exe", "/set testsigning on", "pkg_test_signing"),
            "hibernation" => ("powercfg.exe", "/h off", "pkg_hibernation"),
            _ => ("", "", "not_allowed"),
        };
        if (file.Length == 0) return no;
        if (change == "signing" && Machine.SecureBoot) return "pkg_secure_boot";
        var code = await runner.RunAsync(Path.Combine(System32, file), arguments, System32, l => Log("  " + l), TimeSpan.FromMinutes(1)).ConfigureAwait(false);
        Log($"prepare {change}: exit {code}");
        if (code != 0) return no;
        if (change == "signing") NoteSetup("signing", "");
        return null;
    }

    private async Task<(int Code, PackageResult? Result)> UninstallAsync(string script, string package, string board)
    {
        PackageResult? result = null;
        var code = await runner.RunAsync(CommandShell, $"/d /s /c \"\"{script}\" /uninstall {board} /window\"", package, l =>
        {
            Log("  " + l);
            result = PackageResult.Parse(l) ?? result;
        }, TimeSpan.FromMinutes(15)).ConfigureAwait(false);
        return (code, result);
    }

    private async Task RemoveDriversAsync(string script, string package, string board, string version, StepReport step, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await step("remove", null, false).ConfigureAwait(false);
        var (code, _) = await UninstallAsync(script, package, board).ConfigureAwait(false);
        if (code == 2) throw new UpdateException("pkg_no_record");
        if (code != 0) throw new InstallFailedException("remove_failed", $"install.cmd: exit {code}", false);
        NoteSetup("removed", version);
    }

    private void NoteSetup(string change, string version)
    {
        try { new SetupNote(layout).Write(change, version, SetupNote.BootOf(Machine.LocalMachine)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("note: " + e.Message); }
    }

    // Takes out again what a failed install put into the driver store. The
    // drivers from before are still in the store and in use. Only packages
    // that were not there before and whose INF is one of this package go;
    // never one a service already points at, and never by force.
    private async Task<bool> UndoDriversAsync(HashSet<string> before, HashSet<string> ours, string version)
    {
        var added = Machine.Drivers().Where(d => !before.Contains(d.Oem) && ours.Contains(d.Sha256)).ToList();
        var images = ServiceImages();
        var all = true;
        foreach (var d in added)
        {
            if (images.Any(i => i.Contains("\\" + d.StoreFolder + "\\", StringComparison.OrdinalIgnoreCase)))
            {
                Log($"undo: {d.Inf} ({d.Oem}) stays, a service already uses it");
                all = false;
                continue;
            }
            var code = await runner.RunAsync(Path.Combine(System32, "pnputil.exe"), "/delete-driver " + d.Oem, System32,
                l => Log("  " + l), TimeSpan.FromMinutes(2)).ConfigureAwait(false);
            Log($"undo: {d.Inf} ({d.Oem}): {(code == 0 ? "removed" : "exit " + code)}");
            if (code != 0) all = false;
        }
        // The check after the restart would look for drivers that are gone.
        if (all && FollowUpVersion() == version)
        {
            await runner.RunAsync(Path.Combine(System32, "schtasks.exe"), "/delete /tn rk3576-drivers-verify /f", System32,
                l => Log("  " + l), TimeSpan.FromMinutes(1)).ConfigureAwait(false);
        }
        return all;
    }

    private IReadOnlyList<string> ServiceImages() =>
        Machine.LocalMachine.SubKeyNames(RegistryPaths.Services)
            .Select(s => Machine.LocalMachine.ReadString($@"{RegistryPaths.Services}\{s}", "ImagePath"))
            .OfType<string>().ToList();

    public string FollowUpFile { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "RK3576", "drivers", "expected.json");

    private string? FollowUpVersion()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(FollowUpFile));
            return ReleaseVersion.Parse(doc.RootElement.GetProperty("package").GetString())?.ToString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
            or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    // ---- the program itself -------------------------------------------------

    // The new version goes beside the running one; the starter takes it at the
    // next start, and goes back to the old one when it shows no window. Its
    // setup script then puts the monitor, the NPU tools and the entry in
    // Settings, Apps on the new version too.
    private async Task<bool> AppAsync(string file, string work, Offer offer, StepReport step, CancellationToken ct)
    {
        await step("unpack", null, true).ConfigureAwait(false);
        var version = offer.Version.ToString();
        var package = await Task.Run(() => Unpack(file, Path.Combine(work, "p"), ct), ct).ConfigureAwait(false);
        foreach (var f in new[] { AppLayout.WindowFile, AppLayout.HelperFile, AppLayout.SetupScript })
        {
            if (!File.Exists(Path.Combine(package, f))) throw new UpdateException("bad_package", "no " + f);
        }
        ct.ThrowIfCancellationRequested();
        await step("install", null, false).ConfigureAwait(false);
        var running = ReleaseVersion.Parse(Machine.AppVersion)?.ToString();
        var target = layout.VersionFolder(version);
        if (version == running) throw new UpdateException("not_newer", version);
        if (Directory.Exists(target)) Directory.Delete(target, true);
        Directory.CreateDirectory(layout.Versions);
        Directory.Move(package, target);
        var before = layout.ReadState();
        layout.WriteState(new AppState(version, running, Guid.NewGuid().ToString("N")[..8]));
        var code = await SetupAsync(target).ConfigureAwait(false);
        if (code != 0)
        {
            await step("undo", null, false).ConfigureAwait(false);
            var undone = before is not null;
            if (before is not null)
            {
                layout.WriteState(before);
                undone = await SetupAsync(layout.VersionFolder(before.Current)).ConfigureAwait(false) == 0;
            }
            ClearFolder(target);
            throw new InstallFailedException("install_failed", $"app-setup.ps1: exit {code}", undone);
        }
        foreach (var d in Directory.GetDirectories(layout.Versions))
        {
            var name = Path.GetFileName(d);
            if (name != version && name != running) ClearFolder(d);
        }
        Log($"app: {version} is next, {running} stays as the way back");
        return false;
    }

    private Task<int> SetupAsync(string versionFolder)
    {
        var script = Path.Combine(versionFolder, AppLayout.SetupScript);
        return runner.RunAsync(Programs.PowerShell(windowsFolder),
            $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Do Apply", versionFolder,
            l => Log("  " + l), TimeSpan.FromMinutes(10));
    }

    // ---- Charsiu Desktop: its own setup, without questions ------------------

    private async Task<bool> CharsiuAsync(string file, string work, StepReport step, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await step("install", null, false).ConfigureAwait(false);
        var code = await runner.RunAsync(file, "/S", work, l => Log("  " + l), TimeSpan.FromMinutes(10)).ConfigureAwait(false);
        Log($"charsiu: exit {code}");
        return code == 0 ? false : throw new UpdateException("install_failed", $"{Path.GetFileName(file)}: exit {code}");
    }

    // ---- firmware -----------------------------------------------------------

    // rockchip-firmware-update.exe knows the boards. It looks at the board,
    // the image, the partition table and the settings, refuses what does not
    // fit, saves the old firmware, writes and compares.
    private async Task<bool> FirmwareAsync(string file, string work, Offer offer, StepReport step, CancellationToken ct)
    {
        await step("check", null, true).ConfigureAwait(false);
        var image = file;
        if (file.EndsWith(".gz", StringComparison.Ordinal))
        {
            image = file[..^3];
            await using var from = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
            await using var to = File.Create(image);
            await CopyAsync(from, to, 64L << 20, ct).ConfigureAwait(false);
        }
        var sums = Path.Combine(work, "SHA256SUMS.txt");
        await File.WriteAllTextAsync(sums, $"{offer.Asset.Sha256}  {offer.Asset.Name}\n", ct).ConfigureAwait(false);
        if (await RunBitLockerCheckAsync(work).ConfigureAwait(false)) throw new UpdateException("firmware_bitlocker");

        var backups = Path.Combine(layout.Root, "firmware-backup");
        Directory.CreateDirectory(backups);
        // The saved firmware holds the UEFI settings: for administrators only.
        if (await runner.RunAsync(Path.Combine(System32, "icacls.exe"),
            $"\"{backups}\" /inheritance:r /grant:r *S-1-5-32-544:(OI)(CI)F *S-1-5-18:(OI)(CI)F", System32,
            l => Log("  " + l), TimeSpan.FromMinutes(1)).ConfigureAwait(false) != 0)
            throw new UpdateException("disk_error", "icacls");
        var backup = Path.Combine(backups, $"old-firmware-{DateTime.Now:yyyyMMdd-HHmmss}.img");
        var common = $"--lang en --file \"{image}\" --asset \"{file}\" --sums \"{sums}\"";
        if (await Tool(common + " --check").ConfigureAwait(false) != 0) throw new UpdateException("firmware_refused");
        ct.ThrowIfCancellationRequested();

        await step("write", 0, false).ConfigureAwait(false);
        var code = await Tool($"{common} --backup \"{backup}\" --yes").ConfigureAwait(false);
        // 3: it stopped while it wrote. Writing once more is the way out.
        if (code == 3) code = await Tool($"{common} --backup \"{backup}.2\" --yes").ConfigureAwait(false);
        if (code == 0) return true;
        if (code != 3) throw new InstallFailedException("firmware_refused", $"exit {code}", true);
        await step("undo", null, false).ConfigureAwait(false);
        var back = await Tool($"--lang en --file \"{backup}\" --sums \"{backup}.sha256\" --backup \"{backup}.3\" --yes")
            .ConfigureAwait(false);
        throw new InstallFailedException(back == 0 ? "install_failed" : "firmware_half", $"exit {code}, back {back}", back == 0);

        Task<int> Tool(string arguments) => runner.RunAsync(FirmwareTool, arguments, work, l =>
        {
            foreach (var part in l.Split('\r'))
            {
                var p = part.Trim();
                if (p.StartsWith("Writing ", StringComparison.Ordinal) && p.EndsWith('%') &&
                    int.TryParse(p[8..^1].Trim(), out var n)) _ = step("write", n, false);
                else if (p.Length > 0) Log("  " + p);
            }
        }, TimeSpan.FromMinutes(20));
    }

    // True when BitLocker keeps the key of this Windows in a TPM.
    private async Task<bool> RunBitLockerCheckAsync(string work)
    {
        const string script =
            "$p = 0; try { $v = Get-BitLockerVolume -MountPoint $env:SystemDrive -ErrorAction Stop; " +
            "if ($v.ProtectionStatus -eq 'On' -and ($v.KeyProtector.KeyProtectorType -match 'Tpm')) { $p = 7 } } catch { }; exit $p";
        return await runner.RunAsync(CommandShell,
            $"/d /s /c \"powershell.exe -NoProfile -ExecutionPolicy Bypass -Command \"{script}\"\"", work,
            l => Log("  " + l), TimeSpan.FromMinutes(2)).ConfigureAwait(false) == 7;
    }

    // ---- files --------------------------------------------------------------

    // Unpacks a zip with one folder at its top and returns that folder.
    private static string Unpack(string file, string target, CancellationToken ct)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            if (zip.Entries.Count > MaxFiles || zip.Entries.Sum(e => e.Length) > MaxUnpacked)
                throw new UpdateException("bad_package", "too large");
            Directory.CreateDirectory(target);
            foreach (var e in zip.Entries)
            {
                ct.ThrowIfCancellationRequested();
                var name = e.FullName.Replace('\\', '/');
                var path = Path.GetFullPath(Path.Combine(target, name));
                if (name.Contains(':') || !Machine.IsBelow(path, target)) throw new UpdateException("bad_package", "path " + name);
                if (name.EndsWith('/'))
                {
                    Directory.CreateDirectory(path);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                e.ExtractToFile(path, true);
            }
        }
        catch (InvalidDataException e)
        {
            throw new UpdateException("bad_package", e.Message);
        }
        var folders = Directory.GetDirectories(target);
        if (folders.Length != 1 || Directory.GetFiles(target).Length != 0) throw new UpdateException("bad_package", "layout");
        return folders[0];
    }

    // One package of a kind stays on the disk: the installed one.
    private void Keep(string package, string kind)
    {
        try
        {
            Directory.CreateDirectory(layout.Packages);
            var target = Path.Combine(layout.Packages, kind);
            ClearFolder(target);
            Directory.Move(package, target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log("keep " + kind + ": " + e.Message);
        }
    }

    private void ClearFolder(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log("clean " + folder + ": " + e.Message); }
    }

    private static async Task CopyAsync(Stream from, Stream to, long limit, CancellationToken ct)
    {
        var buffer = new byte[128 * 1024];
        long total = 0;
        int n;
        try
        {
            while ((n = await from.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                if ((total += n) > limit) throw new UpdateException("bad_package", "too large");
                await to.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
            }
        }
        catch (InvalidDataException e)
        {
            throw new UpdateException("bad_package", e.Message);
        }
    }

    private static string HashOf(string file) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();

    private void CheckSpace(long bytes)
    {
        try
        {
            if (new DriveInfo(layout.Root).AvailableFreeSpace < bytes) throw new UpdateException("no_space");
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { }
    }
}
