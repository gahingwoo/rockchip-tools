// SPDX-License-Identifier: GPL-2.0-only
namespace RockchipTools.Core.Update;

// Runs the setup of Charsiu Desktop, which installs for this user and needs
// no more rights than the user has.
public interface IUserInstaller
{
    Task<int> RunAsync(string file, string arguments, CancellationToken ct);
}

// Everything the Updates page does, as the normal user.
public sealed class UpdateService(
    Machine machine, UpdateHttp http, UpdateStore store, IHelperStarter helper, IUserInstaller userInstaller,
    IReadOnlyList<string> publicKeys, Func<DateTimeOffset>? clock = null)
{
    // On every board; they stand for the package while its list is not known.
    private static readonly string[] BaseDrivers = ["dwcsdhc.inf", "rk3xgpio.inf", "rk3xi2c.inf", "pl330dma.inf"];

    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(24);
    private static readonly TimeSpan PackageReadLimit = TimeSpan.FromSeconds(60);

    private readonly Func<DateTimeOffset> _now = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly CatalogLoader _loader = new(http, publicKeys, clock);
    private readonly SemaphoreSlim _one = new(1, 1);
    private Catalog? _catalog;
    private DateTimeOffset _lastTry = DateTimeOffset.MinValue;
    private string? _lastError;
    private readonly object _lastGate = new();
    private UpdateOverview? _last;
    private int _made;

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(2);

    // Off, and no choice of the user: writing firmware from Windows is not
    // finished. The package does not even have the program for it.
    public bool WritesFirmware { get; init; }

    // What the control file says now.
    public Func<RemoteControl> Control { get; init; } = () => RemoteControl.Empty;

    private Catalog? Offered => _catalog is null ? null : _catalog with { Withdrawn = Control().Withdrawn };

    public UpdateOptions Options
    {
        get => store.ReadOptions();
        set => store.WriteOptions(value);
    }

    public async Task<UpdateOverview> GetAsync(CheckMode mode, CancellationToken ct)
    {
        // What is known is shown at once, also while a check or an install
        // runs: a check waits for the network, for a minute at worst.
        if (mode == CheckMode.Cached)
        {
            if (_last is not null && _one.CurrentCount == 0) return _last;
            var made = Volatile.Read(ref _made);
            ReadKnownCatalog();
            var now = await DescribeNowAsync(false, ct).ConfigureAwait(false);
            lock (_lastGate)
            {
                // A check that ended in between knows more.
                if (made != _made) return _last!;
                return Keep(now);
            }
        }
        await _one.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ReadKnownCatalog();
            // A failed try counts too: no network means no new try each time
            // a page opens.
            var last = _catalog is not null && _catalog.Time > _lastTry ? _catalog.Time : _lastTry;
            var due = _now() - last >= CheckEvery || _now() < last;
            if (mode == CheckMode.Now || (mode == CheckMode.IfDue && due && Options.AutoCheck))
            {
                _lastTry = _now();
                try
                {
                    var loaded = await LoadAsync(ct).ConfigureAwait(false);
                    // A repository that did not answer keeps what was known.
                    _catalog = loaded with
                    {
                        Releases = loaded.Releases.Concat(
                            (_catalog?.Releases ?? []).Where(r => loaded.Missing.Contains(r.Repo))).ToList(),
                    };
                    store.WriteCatalog(_catalog);
                    _lastError = loaded.Missing.Count > 0 ? "part_offline" : null;
                }
                catch (UpdateException e)
                {
                    _lastError = e.Code;
                }
            }
            var o = await DescribeNowAsync(true, ct).ConfigureAwait(false);
            lock (_lastGate) return Keep(o);
        }
        finally
        {
            _one.Release();
        }
    }

    private UpdateOverview Keep(UpdateOverview o)
    {
        _made++;
        return _last = o;
    }

    private void ReadKnownCatalog()
    {
        if (_catalog is null) Interlocked.CompareExchange(ref _catalog, store.ReadCatalog(), null);
    }

    private async Task<UpdateOverview> DescribeNowAsync(bool mayAsk, CancellationToken ct)
    {
        while (true)
        {
            var control = Control();
            var o = await Task.Run(() => DescribeAsync(mayAsk, ct), ct).ConfigureAwait(false);
            // Else the control file came in between.
            if (ReferenceEquals(control, Control())) return o;
        }
    }

    private async Task<Catalog> LoadAsync(CancellationToken ct)
    {
        var loaded = await _loader.LoadAsync(Products.Repos(machine.Board, machine.IsArm64), Bases, ct).ConfigureAwait(false);
        // The time of the check, not the time the list was signed.
        return loaded.Catalog with { Time = _now() };
    }

    private IReadOnlyList<string> Bases => Sources.Bases(Options.Mirrors);

    private Offer? OfferFor(string id)
    {
        var product = Products.Find(Products.PackageOf(id), machine.Board, machine.Arch);
        return product is null ? null : Offered?.Newest(product, Options.PreReleases);
    }

    private async Task<UpdateOverview> DescribeAsync(bool mayAsk, CancellationToken ct)
    {
        var items = new List<UpdateItem> { Simple(Products.App, ReleaseVersion.Parse(machine.AppVersion), machine.AppVersion) };
        if (machine.IsArm64)
        {
            items.AddRange(await DriversAsync(mayAsk, ct).ConfigureAwait(false));
            // It runs language models on the NPU: no offer where there is none.
            var charsiu = machine.CharsiuVersion;
            if (charsiu is not null || machine.HasNpu)
                items.Add(Simple(Products.Charsiu, ReleaseVersion.Parse(charsiu), charsiu));
            if (Firmware() is UpdateItem fw) items.Add(fw);
        }
        if (!helper.IsAvailable)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if ((items[i].Status == UpdateStatus.Available && items[i].Id != Products.Charsiu) ||
                    (items[i].Status == UpdateStatus.NotInstalled && items[i].Id == Products.Drivers && items[i].Changes > 0))
                    items[i] = items[i] with { Status = UpdateStatus.Manual, Note = items[i].Note ?? "needs_setup" };
            }
        }
        return new UpdateOverview(items, _catalog?.Time, _lastError);
    }

    private UpdateItem Simple(string id, ReleaseVersion? have, string? shown)
    {
        var offer = OfferFor(id);
        var status = _catalog is null ? UpdateStatus.Unknown
            : offer is null ? NoOffer(id)
            : have is null ? UpdateStatus.NotInstalled
            : offer.Version.CompareTo(have) > 0 ? UpdateStatus.Available
            : UpdateStatus.UpToDate;
        return new UpdateItem(id, status, shown, offer?.Version.ToString(), 0, null, LinkOf(offer))
        {
            Withdrawn = Control().Withdrawn.FirstOrDefault(w => w.Product == id && w.Version == have),
        };
    }

    private UpdateStatus NoOffer(string id)
    {
        var product = Products.Find(id, machine.Board, machine.Arch);
        return product is not null && Offered?.Newest(product, true) is not null
            ? UpdateStatus.OnlyPreRelease : UpdateStatus.NoRelease;
    }

    private static string? LinkOf(Offer? offer) =>
        offer is null ? null : $"{UpdateHttp.GitHub}{offer.Release.Repo}/releases/tag/{offer.Release.Tag}";

    private UpdateItem? Firmware()
    {
        if (machine.Board is not Board board) return null;
        var have = ReleaseVersion.ParseFirmware(machine.FirmwareText);
        var item = Simple(Products.Firmware, have, have?.ToString() ?? machine.FirmwareText);
        if (have is null) return item with { Status = UpdateStatus.Manual, Note = "firmware_other" };
        if (item.Status != UpdateStatus.Available) return item;
        return board.DirectWrite && WritesFirmware ? item : item with { Status = UpdateStatus.Manual, Note = "firmware_pc" };
    }

    private async Task<IReadOnlyList<UpdateItem>> DriversAsync(bool mayAsk, CancellationToken ct)
    {
        var installed = machine.Drivers();
        var offer = OfferFor(Products.Drivers);
        string? note = null;
        if (machine.DriverBoard is null) note = machine.IsOtherRk3588 && Control().IsOpen(RemoteControl.AnyRk3588) ? "setup_first" : "unknown_board";

        IReadOnlyList<DriverDifference>? diff = null;
        if (offer is not null && note is null)
        {
            var package = await PackageAsync(offer, installed, mayAsk, ct).ConfigureAwait(false);
            // Older than the board's list: there is nothing to offer.
            if (package == NothingForBoard) (note, offer) = ("no_board_in_package", null);
            else if (package is not null) diff = DriverComparison.Compare(package, installed);
        }
        // Nothing of ours is there: not an update but the first installation. On
        // the overview when that is open and something has to be switched first.
        var first = diff is not null && IsFirst(diff);
        if (first && Control().IsOpen(RemoteControl.AnyRk3588) && (machine.SecureBoot || !machine.TestSigning)) note = "setup_first";
        // The offered package, all of it, is what is installed: nothing to say.
        var withdrawn = note is not null || (diff is { Count: > 0 } && diff.All(d => d.State == DriverChange.Same))
            ? null : await WithdrawnDriversAsync(installed, mayAsk, ct).ConfigureAwait(false);
        UpdateItem Row(string id, Func<string, bool> mine)
        {
            var part = diff?.Where(d => mine(d.Package.Dir)).ToList();
            var known = part is not null
                ? part.Select(d => d.Installed).OfType<InstalledDriver>().ToList()
                : installed.Where(d => d.InUse && mine(Path.GetFileNameWithoutExtension(d.Inf)) &&
                    (id != Products.Drivers || BaseDrivers.Contains(d.Inf, StringComparer.OrdinalIgnoreCase))).ToList();
            var changes = part?.Count(IsChange) ?? 0;
            var waiting = part?.Any(d => d.State == DriverChange.Same && d.Installed is { InUse: true } i &&
                i.Sha256 != d.Package.Sha256) ?? false;
            var have = part is { Count: > 0 } && part.All(d => d.State == DriverChange.Same) && id == Products.Drivers
                ? offer!.Version.ToString()
                : known.Select(d => d.Ver).OfType<DriverVer>().Max() is DriverVer v
                    ? id == Products.Drivers ? v.Date.ToString("yyyy-MM-dd") : v.ToString()
                    : null;
            var available = id == Products.Drivers || part is null
                ? offer?.Version.ToString()
                : part.Select(d => d.State == DriverChange.Same ? d.Installed?.Ver : d.Package.Ver).OfType<DriverVer>().Max()?.ToString();
            var status = note is not null || _catalog is null ? UpdateStatus.Unknown
                : offer is null ? NoOffer(Products.Drivers)
                : part is null ? UpdateStatus.Unknown
                : first && id == Products.Drivers ? UpdateStatus.NotInstalled
                // No driver there is never "up to date". The package as a
                // whole, with something of it to install, stays an update.
                : known.Count == 0 && (id != Products.Drivers || (changes == 0 && part.Count > 0)) ? UpdateStatus.NotInstalled
                : changes > 0 ? UpdateStatus.Available
                : waiting ? UpdateStatus.RestartPending
                : UpdateStatus.UpToDate;
            var gone = id == Products.Drivers ? withdrawn : null;
            if (gone is not null) have = gone.Version.ToString();
            // What the NPU is for, on every chip that has one here.
            var remark = note ?? (id == Products.Npu ? "npu" : null);
            return new UpdateItem(id, status, have, available, changes, remark, LinkOf(offer)) { Withdrawn = gone };
        }
        var rows = new List<UpdateItem> { Row(Products.Drivers, _ => true) };
        if (note is null)
        {
            rows.Add(Row(Products.Graphics, d => d.Equals("maliwddm", StringComparison.OrdinalIgnoreCase)));
            if (machine.HasNpu)
                rows.Add(Row(Products.Npu, d => d.StartsWith("rknpu", StringComparison.OrdinalIgnoreCase)));
        }
        return rows;
    }

    // The withdrawn package whose drivers are the installed ones. Its release
    // has to be there still, for the list of what is in it.
    private async Task<Withdrawn?> WithdrawnDriversAsync(IReadOnlyList<InstalledDriver> installed, bool mayAsk, CancellationToken ct)
    {
        var product = Products.Find(Products.Drivers, machine.Board, machine.Arch)!;
        foreach (var w in Control().Withdrawn.Where(w => w.Product == Products.Drivers).OrderByDescending(w => w.Version))
        {
            if (_catalog?.Exact(product, w.Version.ToString()) is not Offer offer) continue;
            if (await PackageAsync(offer, installed, mayAsk, ct).ConfigureAwait(false) is not DriverPackage package) continue;
            var diff = DriverComparison.Compare(package, installed);
            if (diff.Any(d => d.State == DriverChange.Same) &&
                diff.All(d => d.State == DriverChange.Same || (d.State == DriverChange.Missing && !IsChange(d)))) return w;
        }
        return null;
    }

    // On other RK3588 boards the package leaves out what already has a driver
    // of somebody else, so a missing one says nothing there. Before the first
    // installation all of them are missing, and that does.
    private bool IsChange(DriverDifference d) => d.State == DriverChange.Newer ||
        (d.State == DriverChange.Missing && (machine.DriverBoard != Boards.OtherRk3588 || machine.WaitsForFirstDrivers));

    private bool IsFirst(IReadOnlyList<DriverDifference> diff) => machine.WaitsForFirstDrivers &&
        diff.Any(d => d.State == DriverChange.Missing && d.Package.Dir.Equals("maliwddm", StringComparison.OrdinalIgnoreCase));

    // Packages from before the list of OtherRk3576 are still the released ones.
    private static readonly DriverPackage NothingForBoard = new("", []);

    // Nothing is downloaded for a board the package does not know.
    private async Task CheckBoardAsync(Offer offer, DriverWay way, CancellationToken ct)
    {
        if (way != DriverWay.Update)
        {
            if (!machine.IsOtherRk3588) throw new UpdateException("unknown_board");
            if (way == DriverWay.Remove) return;
            var p = await PackageAsync(offer, machine.Drivers(), true, ct).ConfigureAwait(false) ?? throw new UpdateException("offline");
            if (way == DriverWay.Table && p.HasTable != true) throw new UpdateException("package_old", offer.Version.ToString());
            return;
        }
        if (machine.DriverBoard is null) throw new UpdateException("unknown_board");
        if (machine.DriverBoard != Boards.OtherRk3576) return;
        var package = await PackageAsync(offer, machine.Drivers(), true, ct).ConfigureAwait(false);
        if (package == NothingForBoard) throw new UpdateException("no_board_in_package", offer.Version.ToString());
        if (package is null) throw new UpdateException("offline");
    }

    // The list of drivers in the package, read from the zip on the server.
    private async Task<DriverPackage?> PackageAsync(
        Offer offer, IReadOnlyList<InstalledDriver> installed, bool mayAsk, CancellationToken ct)
    {
        var board = machine.DriverBoard ?? Boards.OtherRk3588;
        var key = $"{offer.Asset.Sha256[..16]}-{board}-{machine.WindowsBuild}";
        var have = installed.Select(i => i.Sha256).ToHashSet();
        if (store.ReadPackage(key) is { Drivers.Count: 0 } && board == Boards.OtherRk3576) return NothingForBoard;
        if (store.ReadPackage(key) is DriverPackage known && known.Drivers.All(d => d.Ver is not null || have.Contains(d.Sha256)) &&
            (known.HasTable is not null || !machine.IsOtherRk3588))
            return known;
        if (!mayAsk) return null;
        foreach (var b in Bases)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(PackageReadLimit);
            try
            {
                using var remote = new RangeStream(http, new Uri(b + offer.Asset.Path), offer.Asset.Size, limit.Token);
                var package = DriverPackage.Read(remote, board, machine.WindowsBuild, sha => !have.Contains(sha));
                store.WritePackage(key, package);
                return package;
            }
            catch (UpdateException e) when (e.Code == "no_board_in_package")
            {
                if (board != Boards.OtherRk3576) return null;
                store.WritePackage(key, NothingForBoard);
                return NothingForBoard;
            }
            catch (UpdateException) { }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        }
        return null;
    }

    // The newest driver package to be had, whatever the board has now.
    public async Task<(ReleaseVersion? Version, string? Error)> NewestDriversAsync(CancellationToken ct)
    {
        await GetAsync(CheckMode.Now, ct).ConfigureAwait(false);
        return (OfferFor(Products.Drivers)?.Version, _lastError);
    }

    // What an install of these items would do. Graphics and NPU mean the
    // driver package.
    public async Task<UpdatePreview> PreviewAsync(IReadOnlyList<string> ids, CancellationToken ct)
    {
        var items = new List<PreviewItem>();
        var overview = await GetAsync(CheckMode.Cached, ct).ConfigureAwait(false);
        foreach (var id in ids.Select(Products.PackageOf).Distinct())
        {
            if (OfferFor(id) is not Offer offer) throw new UpdateException("not_in_list", id);
            var item = overview.Items.First(i => i.Id == id);
            var drivers = new List<DriverRow>();
            if (id == Products.Drivers)
            {
                if (machine.DriverBoard == Boards.OtherRk3576) await CheckBoardAsync(offer, DriverWay.Update, ct).ConfigureAwait(false);
                var installed = machine.Drivers();
                var package = await PackageAsync(offer, installed, true, ct).ConfigureAwait(false);
                if (package is not null)
                {
                    drivers.AddRange(DriverComparison.Compare(package, installed)
                        .Where(IsChange)
                        .Select(d => new DriverRow(d.Package.What, d.Installed?.Ver?.ToString(), d.Package.Ver?.ToString() ?? "")
                            { Dir = d.Package.Dir }));
                }
            }
            items.Add(new PreviewItem(id, item.Installed, offer.Version.ToString(), offer.Asset.Size,
                id is Products.Drivers or Products.Firmware, id == Products.App, drivers));
        }
        return new UpdatePreview(items);
    }

    // Downloads everything first, as the user; then asks for rights once.
    // versions: what the user agreed to. A cancel stops before the change of
    // the running item begins; items already installed stay installed.
    // then: more for the helper once everything went well, without asking again.
    public async Task<UpdateResult> InstallAsync(
        IReadOnlyDictionary<string, string> versions, IProgress<UpdateProgress>? progress, CancellationToken ct,
        Func<HelperClient, Task>? then = null, DriverWay way = DriverWay.Update)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        var outcomes = new List<UpdateOutcome>();
        bool restartWindows = false, restartApp = false;
        try
        {
            // A fresh list: hashes and versions of now, not of the last check.
            var list = await _loader.LoadAsync(Products.Repos(machine.Board, machine.IsArm64), Bases, ct).ConfigureAwait(false);
            var work = new List<(Product Product, Offer Offer, string File)>();
            var downloader = new Downloader(http, store.Downloads) { RetryDelay = RetryDelay };
            // The program itself comes last: the rest is done by the version
            // that asked.
            foreach (var (id, version) in versions.OrderBy(v => v.Key == Products.App))
            {
                try
                {
                    var product = Products.Find(id, machine.Board, machine.Arch) ?? throw new UpdateException("bad_item", id);
                    if (id == Products.Firmware && !WritesFirmware) throw new UpdateException("firmware_off");
                    if (id == Products.Firmware && !list.Catalog.Signed) throw new UpdateException("firmware_not_signed");
                    if (product.NeedsRights && !helper.IsAvailable) throw new UpdateException("needs_setup");
                    var offer = (list.Catalog with { Withdrawn = Control().Withdrawn }).Exact(product, version) ?? throw new UpdateException("not_in_list", version);
                    if (id == Products.Drivers) await CheckBoardAsync(offer, way, ct).ConfigureAwait(false);
                    progress?.Report(new UpdateProgress(id, "download", 0, true));
                    var file = await downloader.GetAsync(offer.Asset, Bases,
                        new Relay<int>(p => progress?.Report(new UpdateProgress(id, "download", p, true))), ct).ConfigureAwait(false);
                    work.Add((product, offer, file));
                }
                catch (UpdateException e)
                {
                    outcomes.Add(new UpdateOutcome(id, e.Code, false));
                }
            }

            foreach (var w in work.Where(w => !w.Product.NeedsRights))
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(new UpdateProgress(w.Product.Id, "install", null, false));
                // Hashed again right before it runs.
                if (await Downloader.HashAsync(w.File, ct).ConfigureAwait(false) != w.Offer.Asset.Sha256)
                {
                    outcomes.Add(new UpdateOutcome(w.Product.Id, "hash_mismatch", false));
                    continue;
                }
                var code = await userInstaller.RunAsync(w.File, "/S", CancellationToken.None).ConfigureAwait(false);
                outcomes.Add(new UpdateOutcome(w.Product.Id, code == 0 ? null : "install_failed", false));
            }

            var elevated = work.Where(w => w.Product.NeedsRights).ToList();
            if (elevated.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report(new UpdateProgress(elevated[0].Product.Id, "rights", null, false));
                await using var client = new HelperClient(await helper.StartAsync(ct).ConfigureAwait(false));
                await client.SendListAsync(list, ct).ConfigureAwait(false);
                foreach (var w in elevated)
                {
                    if (ct.IsCancellationRequested)
                    {
                        outcomes.Add(new UpdateOutcome(w.Product.Id, "cancelled", false));
                        continue;
                    }
                    var (outcome, restart) = await client.InstallAsync(
                        w.Product.Id, w.Offer.Version.ToString(), w.File, progress, ct, way).ConfigureAwait(false);
                    outcomes.Add(outcome);
                    if (outcome.Error is not null) continue;
                    restartWindows |= restart;
                    restartApp |= w.Product.Id == Products.App;
                }
                if (then is not null && outcomes.All(o => o.Error is null)) await then(client).ConfigureAwait(false);
            }
            // Files that were installed need not be downloaded again.
            downloader.Clean(work.Where(w => outcomes.Any(o => o.Id == w.Product.Id && o.Error is not null)).Select(w => w.Offer.Asset));
        }
        catch (OperationCanceledException)
        {
            AddRest("cancelled");
        }
        catch (UpdateException e)
        {
            AddRest(e.Code);
        }
        finally
        {
            _one.Release();
        }
        return new UpdateResult(outcomes, restartWindows, restartApp);

        void AddRest(string code)
        {
            foreach (var id in versions.Keys.Where(k => outcomes.All(o => o.Id != k))) outcomes.Add(new UpdateOutcome(id, code, false));
        }
    }

    // Progress<T> would post to the pool and mix up the order.
    private sealed class Relay<T>(Action<T> action) : IProgress<T>
    {
        public void Report(T value) => action(value);
    }
}
