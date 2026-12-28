using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

public sealed class UpdatesViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    public ComponentViewModel Of(ComponentKind kind) => Components.First(c => c.Kind == kind);
    public IReadOnlyList<ComponentViewModel> Components { get; }
    public RuntimeViewModel Runtime { get; }
    public AppUpdateViewModel App { get; }
    public Job Job { get; }
    public Job GamesJob { get; }
    public ICommand Check { get; }
    public ICommand UpdateGames { get; }

    public UpdatesViewModel(MainViewModel main)
    {
        _main = main;
        Job = new Job(main);
        GamesJob = new Job(main);
        Components = [.. Enum.GetValues<ComponentKind>().Select(k => new ComponentViewModel(main, k))];
        Runtime = new RuntimeViewModel(main);
        App = new AppUpdateViewModel(main, AppInfo.Build);
        Check = new Command(() => _ = CheckAsync(quiet: false), () => Job.IsIdle);
        UpdateGames = new Command(() => _ = UpdateGamesAsync(), () => GamesJob.IsIdle && Outdated.Any());
    }

    public bool CheckOnStart
    {
        get => _main.Settings.CheckUpdatesOnStart;
        set
        {
            _main.Settings.CheckUpdatesOnStart = value;
            _main.Settings.Save(_main.Paths);
        }
    }

    public bool HasUpdate => App.HasUpdate || Components.Any(c => c.HasUpdate);
    /// <summary>What the dot in the side bar says.</summary>
    public string NewsText => HasUpdate ? Texts.T("There is a new version") : "";

    /// <summary>
    /// Nothing comes with the program, and nothing is fetched unasked: a project is downloaded when it is first set up
    /// for a game. At the start only those that are here already are looked after, and each is asked once a day at most:
    /// GitHub answers only 60 questions an hour.
    /// </summary>
    public Task StartAsync() => _main.Settings.CheckUpdatesOnStart ? CheckAsync(quiet: true) : Task.CompletedTask;

    public async Task CheckAsync(bool quiet)
    {
        var due = Components.Where(c => !quiet || c.Installed is not null && _main.Settings.IsDue(c.Name, DateTime.Now)).Select(c => (Func<Task>)(() => c.CheckAsync(Job.Stop))).ToList();
        if (App.IsOffered && (!quiet || _main.Settings.IsDue(AppUpdateViewModel.Name, DateTime.Now))) due.Add(() => App.CheckAsync(Job.Stop));
        if (due.Count == 0) return;
        await Job.RunAsync(Texts.T("Checking for updates …"), async () =>
        {
            try { await Task.WhenAll(due.Select(check => check())); }
            // (offline at the start is no reason to complain)
            catch (UserException) when (quiet) { }
            finally { _main.Settings.Save(_main.Paths); }
        }, canCancel: true);
        Refresh();
    }

    private IEnumerable<GameViewModel> Outdated => _main.Games.Games.Where(g => Components.Any(c =>
        g.State.VersionOf(c.Kind) is { } inGame && c.Installed is { } here && VersionComparer.Instance.Compare(inGame, here) < 0));

    public string OutdatedText => Outdated.Count() is var n and > 0 ? Texts.N(n, "{0} game still uses an older version.", "{0} games still use an older version.") : "";
    public bool HasOutdated => Outdated.Any();

    public Task UpdateGamesAsync() => _main.Games.ApplyManyAsync(Outdated.Select(g => (g, g.State.Engines)).ToList(), GamesJob, n => Texts.N(n, "{0} game updated.", "{0} games updated."));

    public void Refresh()
    {
        foreach (var c in Components) c.Refresh();
        Runtime.Refresh();
        App.Refresh();
        RaiseAll(nameof(HasUpdate), nameof(NewsText));
        Raise(nameof(OutdatedText));
        Raise(nameof(HasOutdated));
        CommandManager.InvalidateRequerySuggested();
    }
}

public sealed class ComponentViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    public ComponentKind Kind { get; }
    public Job Job { get; }
    public ICommand Download { get; }
    public ICommand OpenPage { get; }

    public ComponentViewModel(MainViewModel main, ComponentKind kind)
    {
        _main = main;
        Kind = kind;
        Job = new Job(main);
        Installed = main.Store.InstalledVersion(kind);
        if (Installed is not null) _latest = main.Settings.Checked.GetValueOrDefault(Name)?.Release;
        Download = new Command(() => _ = DownloadAsync(), () => Job.IsIdle && (HasUpdate || Installed is null));
        OpenPage = new Command(() => main.Open(Latest?.Page is { Length: > 0 } p ? p : "https://" + ComponentStore.Site(kind)));
    }

    public string Name => ComponentStore.NameOf(Kind);
    /// <summary>What screen readers call the entry in the list.</summary>
    public override string ToString() => Name;
    public string About => Kind switch
    {
        ComponentKind.Real => Texts.T("3D sound and EAX for games with DirectSound"),
        ComponentKind.OpenAlSoft => Texts.T("3D sound and EAX for games with OpenAL"),
        ComponentKind.DgVoodoo => Texts.T("Runs old graphics interfaces (Glide, DirectDraw, Direct3D up to 9) on Direct3D 11 and 12. Fetched unchanged from its author Dege, who does not allow passing it on inside other programs."),
        ComponentKind.DInputTo8 => Texts.T("Runs DirectInput 1 to 7 on DirectInput 8, against trouble with mouse, keyboard and controllers"),
        ComponentKind.DxWnd => Texts.T("Runs old fullscreen games in a window. Virus scanners report parts of its package: WiReWrap takes only the files a game needs, which none of them reported in version 2.06.16."),
        ComponentKind.DxWrapper => Texts.T("Runs DirectDraw and Direct3D up to 8 on Direct3D 9, or corrects DirectDraw with DDrawCompat. Single virus scanners report its files, so it is downloaded only after asking."),
        _ => Texts.T("Makes Xbox controllers work properly in games with DirectInput or WinMM"),
    };
    public string Repository => ComponentStore.Site(Kind);
    public string? Installed { get; private set; }

    private Release? _latest;
    /// <summary>Whether it was asked for since the program was started; otherwise it is what is remembered.</summary>
    private bool _isFresh;
    public Release? Latest { get => _latest; set { _isFresh = value is not null; Set(ref _latest, value); Refresh(); } }

    public async Task CheckAsync(CancellationToken stop)
    {
        Latest = await Task.Run(() => _main.Store.GetLatestAsync(Kind, stop), stop);
        _main.Settings.Remember(Name, Latest);
    }

    /// <summary>What is to be downloaded now. If the project cannot be asked, what is remembered will do.</summary>
    private async Task<Release> FindAsync()
    {
        if (_isFresh) return Latest!;
        try
        {
            await CheckAsync(Job.Stop);
            _main.Settings.Save(_main.Paths);
        }
        catch (UserException) when (Latest is not null) { }
        return Latest!;
    }

    private const string CheckedDxWnd = "2.06.16", CheckedDxWrapper = "1.10.8800.25";

    /// <summary>Virus scanners report parts of these two packages, so every version is downloaded only after asking.</summary>
    private bool MayFetch(string version) => Kind switch
    {
        ComponentKind.DxWnd => MayFetchDxWnd(version),
        ComponentKind.DxWrapper => MayFetchDxWrapper(version),
        _ => true,
    };

    private bool MayFetchDxWrapper(string version) => _main.Ask(new("dxwrapper", version == CheckedDxWrapper
        ? Texts.T("Single virus scanners report files of dxwrapper. For version 1.10.8800.25, VirusTotal showed in December 2026: 1 of 69 scanners for each of the DLLs that WiReWrap takes, and 2 of 68 for the whole package because of one of them.\n\nThis is probably a false alarm: dxwrapper hooks into the running game and passes for a DLL of Windows, as some malware also does. Its source is public. WiReWrap has not proved that the files are harmless, and it changes nothing about your antivirus software.\n\nDo not use dxwrapper for games with online anti-cheat.\n\nDownload it?")
        : Texts.F("Single virus scanners have reported files of dxwrapper before, probably by mistake: it hooks into the running game and passes for a DLL of Windows, as some malware also does.\n\nVersion {0} has not been looked at for WiReWrap. You can have the files checked at virustotal.com yourself. WiReWrap changes nothing about your antivirus software.\n\nDo not use dxwrapper for games with online anti-cheat.\n\nDownload this version?", version),
        Texts.T("Download"), Texts.T("Cancel")) { IsWarning = true });

    private bool MayFetchDxWnd(string version) => _main.Ask(new("DxWnd", version == CheckedDxWnd
        ? Texts.T("DxWnd hooks into the running game, as viruses also do. That is probably why SourceForge’s virus scan reports “multiple threats” in the package of version 2.06.16.\n\nWiReWrap takes only the files that a game needs from it: dxwnd.dll and the loaders for DirectDraw, Direct3D and OpenGL. For version 2.06.16, none of the roughly 70 scanners on VirusTotal reported these in December 2026. Two of them reported dxwnd.exe, which WiReWrap leaves out. WiReWrap changes nothing about your antivirus software.\n\nDo not use DxWnd for games with online anti-cheat.\n\nDownload it?")
        : Texts.F("DxWnd hooks into the running game, as viruses also do, and SourceForge’s virus scan has reported its package before.\n\nVersion {0} has not been checked for WiReWrap. Only version 2.06.16 was, and in it no scanner on VirusTotal reported the files that WiReWrap takes. You can have the new files checked at virustotal.com yourself. WiReWrap changes nothing about your antivirus software.\n\nDo not use DxWnd for games with online anti-cheat.\n\nDownload this version anyway?", version),
        Texts.T("Download"), Texts.T("Cancel")) { IsWarning = true });
    public bool HasUpdate => Latest is not null && Installed is not null && VersionComparer.Instance.Compare(Installed, Latest.Version) < 0;
    public string InstalledText => Installed is { } v ? Texts.F("Downloaded: {0}", v) : Texts.T("Not downloaded yet; this happens when you set it up for a game");
    public string LatestText => Describe(Latest, HasUpdate || Installed is null);
    internal static string Describe(Release? latest, bool isNew) => latest is null ? Texts.T("Not checked yet")
        : isNew ? Texts.F("Available: {0} of {1:d}", latest.Version, latest.Published.LocalDateTime) : Texts.F("Up to date (of {0:d})", latest.Published.LocalDateTime);
    public string ButtonText => Installed is null ? Texts.T("Download") : Texts.T("Update");
    public bool CanDownload => HasUpdate || Installed is null;
    public string Notes => Latest?.Notes.Replace("**", "").Trim() ?? "";
    public bool HasNotes => Notes.Length > 0;

    private Task? _fetch;

    /// <summary>Downloads the newest version. Whoever asks while that is under way gets the same download.</summary>
    public Task FetchAsync() => _fetch is { IsCompleted: false } running ? running : _fetch = Job.RunOrThrowAsync(Texts.F("Downloading {0} …", Name), async () =>
    {
        var (store, progress, stop) = (_main.Store, Job.Reporter, Job.Stop);
        var release = await FindAsync();
        if (!MayFetch(release.Version)) throw new DeclinedException(Texts.F("{0} was not downloaded.", Name));
        // (GitHub names one for every file uploaded since mid-2025)
        var unverified = release.Sha256 is null;
        if (unverified && !_main.Ask(new(Name,
                Texts.F("GitHub names no checksum for {0}. WiReWrap can therefore not verify that the file arrives unchanged.\n\nDownload it all the same? If you are not sure, wait for the next version.", release.AssetName),
                Texts.T("Download"), Texts.T("Cancel")) { IsWarning = true })) throw new DeclinedException(Texts.F("{0} was not downloaded.", Name));
        await Task.Run(() => store.DownloadAsync(Kind, release, progress, unverified, stop), stop);
        Job.CanCancel = false;
        Refresh();
        if (Kind == ComponentKind.Real) await _main.Real.RefreshSystemCopiesAsync();
        _ = _main.WriteAsync(store.RemoveOld);
    }, canCancel: true);

    private async Task DownloadAsync()
    {
        try { await FetchAsync(); }
        catch (Exception e) when (Job.IsUsersWish(e)) { return; }
        catch (Exception e)
        {
            _main.Fail(e, "Download of " + Name);
            return;
        }
        finally { _main.Updates.Refresh(); }
        _main.Tell((Texts.F("{0} {1} has been downloaded.", Name, Installed) + " " + _main.Updates.OutdatedText).TrimEnd());
    }

    public void Refresh()
    {
        Installed = _main.Store.InstalledVersion(Kind);
        RaiseAll(nameof(Installed), nameof(HasUpdate), nameof(InstalledText), nameof(LatestText), nameof(About), nameof(ButtonText), nameof(CanDownload), nameof(Notes), nameof(HasNotes));
    }
}

/// <summary>Microsoft's Visual C++ runtime, which belongs to Windows and not to a game's folder.</summary>
public sealed class RuntimeViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    public Job Job { get; }
    public ICommand Install { get; }
    public ICommand OpenPage { get; }

    public RuntimeViewModel(MainViewModel main)
    {
        _main = main;
        Job = new Job(main);
        Install = new Command(() => _ = InstallAsync(), () => Job.IsIdle);
        OpenPage = new Command(() => main.Open("https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"));
    }

    private static readonly Bits[] Both = [Bits.X86, Bits.X64];

    public string Text32 => Describe(Texts.T("For 32-bit games: {0}"), Bits.X86);
    public string Text64 => Describe(Texts.T("For 64-bit games: {0}"), Bits.X64);
    private static string Describe(string text, Bits bits) => Texts.F(text, VcRuntime.Version(bits) ?? Texts.T("not installed"));
    public bool IsMissing => Both.Any(b => !VcRuntime.IsInstalled(b));
    public bool IsComplete => !IsMissing;
    public string JobText => Texts.T("Downloading the Visual C++ runtime …");

    /// <summary>Downloads Microsoft's setup and runs it, once for each architecture.</summary>
    public Task FetchAsync(IReadOnlyList<Bits> wanted) => Job.RunOrThrowAsync(JobText, async () =>
    {
        var restart = false;
        try
        {
            foreach (var bits in wanted)
            {
                var (store, progress, stop) = (_main.Store, Job.Reporter, Job.Stop);
                (Job.Text, Job.Progress, Job.CanCancel) = (JobText, 0, true);
                var setup = await Task.Run(() => store.FetchRuntimeAsync(bits, progress, stop), stop);
                Job.CanCancel = false;
                (Job.Text, Job.Progress) = (Texts.T("Microsoft’s setup is running …"), 0);
                restart |= await Task.Run(() => VcRuntime.InstallAsync(bits, setup));
            }
        }
        finally { Refresh(); }
        _main.Tell(restart ? Texts.T("The Visual C++ runtime is installed. Please restart Windows before you play.") : Texts.T("The Visual C++ runtime is installed."));
    });

    private async Task InstallAsync()
    {
        // (what is there is brought up to date only if nothing is missing)
        var missing = Both.Where(b => !VcRuntime.IsInstalled(b)).ToList();
        try { await FetchAsync(missing.Count > 0 ? missing : Both); }
        catch (Exception e) when (Job.IsUsersWish(e)) { }
        catch (Exception e) { _main.Fail(e, JobText); }
    }

    public void Refresh()
    {
        RaiseAll(nameof(Text32), nameof(Text64), nameof(IsMissing), nameof(IsComplete));
    }
}

/// <summary>What this program is, as its build has noted it down.</summary>
public static class AppInfo
{
    public static AppBuild Build { get; } = new(Noted("GitHubRepository"), Noted("Standalone") == "true",
        typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0", Environment.ProcessPath ?? "");

    private static string Noted(string key) => typeof(AppInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value ?? "";
}

/// <summary>New versions of WiReWrap itself. Only a published build looks for them.</summary>
public sealed class AppUpdateViewModel : ObservableObject
{
    public const string Name = "WiReWrap";
    private readonly MainViewModel _main;
    private readonly AppBuild _build;
    private Release? _latest;

    public Job Job { get; }
    public ICommand Install { get; }
    public ICommand OpenPage { get; }

    public AppUpdateViewModel(MainViewModel main, AppBuild build)
    {
        (_main, _build) = (main, build);
        Job = new Job(main);
        IsOffered = build.CanUpdate;
        if (IsOffered) _latest = main.Settings.Checked.GetValueOrDefault(Name)?.Release;
        Install = new Command(() => _ = InstallAsync(), () => Job.IsIdle && HasUpdate);
        OpenPage = new Command(() => main.Open($"https://github.com/{_build.Repository}/releases"));
    }

    public bool IsOffered { get; }
    public bool HasUpdate => IsOffered && _latest is not null && VersionComparer.Instance.Compare(_build.Version, _latest.Version) < 0;
    public string VersionText => Texts.F("Version {0}", _build.Version);
    public string LatestText => ComponentViewModel.Describe(_latest, HasUpdate);

    public async Task CheckAsync(CancellationToken stop)
    {
        _latest = await Task.Run(() => _main.Store.GetLatestAsync(_build, stop), stop);
        _main.Settings.Remember(Name, _latest);
        Refresh();
    }

    private async Task InstallAsync()
    {
        if (_latest is not { } release) return;
        if (!await Job.RunAsync(Texts.F("Downloading {0} …", Name), async () =>
        {
            var (store, progress, stop) = (_main.Store, Job.Reporter, Job.Stop);
            var program = await Task.Run(() => store.FetchAppAsync(release, progress, stop), stop);
            Job.CanCancel = false;
            await _main.WriteAsync(() => SelfUpdate.Replace(_build.Exe, program));
            // (the new one would otherwise find this one still running, and end)
            WiReWrap.App.Release();
            Process.Start(new ProcessStartInfo(_build.Exe) { UseShellExecute = true })?.Dispose();
        }, canCancel: true)) return;
        Application.Current.MainWindow?.Close();
    }

    public void Refresh()
    {
        RaiseAll(nameof(HasUpdate), nameof(VersionText), nameof(LatestText));
    }
}

public sealed class AboutViewModel : ObservableObject
{
    public AboutViewModel(MainViewModel main)
    {
        Job = new Job(main);
        MakeReport = new Command(async () => { if (await main.CreateReportAsync(Job, null) is { } file) main.Open(file); }, () => Job.IsIdle);
        Open = new Command(p => main.Open((string)p!));
    }

    public Job Job { get; }
    public ICommand MakeReport { get; }
    public void RefreshTexts() => Raise("");
    public string Version => Texts.F("Version {0}", AppInfo.Build.Version);
    public ICommand Open { get; }
}
