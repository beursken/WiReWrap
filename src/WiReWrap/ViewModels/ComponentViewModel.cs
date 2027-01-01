using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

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
        Download = new Command(() => DownloadAsync().Go(), () => Job.IsIdle && CanDownload);
        OpenPage = new Command(() => main.Open(Latest?.Page is { Length: > 0 } p ? p : "https://" + ComponentStore.Site(kind)));
    }

    public string Name => ComponentStore.NameOf(Kind);
    /// <summary>What screen readers call the entry in the list.</summary>
    public override string ToString() => Name;
    public string About => Kind switch
    {
        ComponentKind.Real => Texts.T("3D sound and EAX for games with DirectSound"),
        ComponentKind.Dsoal => Texts.T("The same another way, through OpenAL Soft, if reAL does not help or the game is 64-bit"),
        ComponentKind.OpenAlSoft => Texts.T("3D sound and EAX for games with OpenAL"),
        ComponentKind.DgVoodoo => Texts.T("Runs old graphics interfaces (Glide, DirectDraw, Direct3D up to 9) on Direct3D 11 and 12. Fetched unchanged from its author Dege, who does not allow passing it on inside other programs."),
        ComponentKind.DInputTo8 => Texts.T("Runs DirectInput 1 to 7 on DirectInput 8, against trouble with mouse, keyboard and controllers"),
        ComponentKind.DxWnd => Texts.T("Runs old fullscreen games in a window. Virus scanners report parts of its package: WiReWrap takes only the files a game needs, which none of them reported in version 2.06.16."),
        ComponentKind.DxWrapper => Texts.T("Runs DirectDraw and Direct3D up to 8 on Direct3D 9, or corrects DirectDraw with DDrawCompat. Single virus scanners report its files, so it is downloaded only after asking."),
        ComponentKind.DDrawCompat => Texts.T("Corrects DirectDraw and Direct3D 1 to 7 of Windows instead of replacing them. Its author marks every version as a preview."),
        ComponentKind.Gd3d11 => Texts.T("Draws Gothic 1 and 2 with Direct3D 11: a wider view, shadows, reflections and more. Press F11 in the game for its settings."),
        ComponentKind.AltRenderer => Texts.T("Draws Gothic 1 and 2 as they always looked, but through Direct3D 9 or 12, Vulkan or OpenGL, for graphics cards on which the games no longer start"),
        ComponentKind.UnrealRenderers => Texts.T("Draws Unreal, Unreal Tournament, Deus Ex and a few other games with Unreal Engine 1 through Direct3D 9, Direct3D 10 or OpenGL. Each game gets the package made for its version."),
        ComponentKind.D2dx => Texts.T("Draws Diablo II with Direct3D 11: a wider view, more frames per second and smoother edges. Not for Battle.net."),
        ComponentKind.D2gl => Texts.T("Draws Diablo II with OpenGL: sharp text, shaders and a menu of its own in the game (Ctrl+O). Not for Battle.net."),
        ComponentKind.Dxvk => Texts.T("Runs Direct3D 8 and 9 on Vulkan, for graphics cards whose driver has Vulkan 1.4. It is made for Linux; its authors do not support it on Windows."),
        ComponentKind.SpecialK => Texts.T("Adds HDR, a steadier frame rate and a window without a frame to games. Keeps files of its own in the folder “My Mods” in your documents. Not for multiplayer."),
        ComponentKind.XLiveLessNess => Texts.T("Stands in for Games for Windows LIVE, for games that do not start or save without this service. Its additions for single games are left out."),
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
            _main.SaveSettings();
        }
        catch (UserException e) when (Latest is not null) { ErrorLog.Note(e, "Checking " + Name); }
        return Latest!;
    }

    private const string CheckedDxWnd = "2.06.16", CheckedDxWrapper = "1.10.8800.25";

    /// <summary>Virus scanners report parts of these two packages, so every version is taken only after asking.</summary>
    private string? DoubtsAbout(string version) => (Kind, version) switch
    {
        (ComponentKind.DxWnd, CheckedDxWnd) => Texts.T("DxWnd hooks into the running game, as viruses also do. That is probably why SourceForge’s virus scan reports “multiple threats” in the package of version 2.06.16.\n\nWiReWrap takes only the files that a game needs from it: dxwnd.dll and the loaders for DirectDraw, Direct3D and OpenGL. For version 2.06.16, none of the roughly 70 scanners on VirusTotal reported these in December 2026. Two of them reported dxwnd.exe, which WiReWrap leaves out. WiReWrap changes nothing about your antivirus software.\n\nDo not use DxWnd for games with online anti-cheat."),
        (ComponentKind.DxWnd, _) => Texts.F("DxWnd hooks into the running game, as viruses also do, and SourceForge’s virus scan has reported its package before.\n\nVersion {0} has not been checked for WiReWrap. Only version 2.06.16 was, and in it no scanner on VirusTotal reported the files that WiReWrap takes. You can have the new files checked at virustotal.com yourself. WiReWrap changes nothing about your antivirus software.\n\nDo not use DxWnd for games with online anti-cheat.", version),
        (ComponentKind.DxWrapper, CheckedDxWrapper) => Texts.T("Single virus scanners report files of dxwrapper. For version 1.10.8800.25, VirusTotal showed in December 2026: 1 of 69 scanners for each of the DLLs that WiReWrap takes, and 2 of 68 for the whole package because of one of them.\n\nThis is probably a false alarm: dxwrapper hooks into the running game and passes for a DLL of Windows, as some malware also does. Its source is public. WiReWrap has not proved that the files are harmless, and it changes nothing about your antivirus software.\n\nDo not use dxwrapper for games with online anti-cheat."),
        (ComponentKind.DxWrapper, _) => Texts.F("Single virus scanners have reported files of dxwrapper before, probably by mistake: it hooks into the running game and passes for a DLL of Windows, as some malware also does.\n\nVersion {0} has not been looked at for WiReWrap. You can have the files checked at virustotal.com yourself. WiReWrap changes nothing about your antivirus software.\n\nDo not use dxwrapper for games with online anti-cheat.", version),
        _ => null,
    };

    private void AskToDownload(string warning)
    {
        if (!_main.Ask(new(Name, warning + "\n\n" + Texts.T("Download it all the same?"), Texts.T("Download"), Texts.T("Cancel")) { IsWarning = true })) throw new DeclinedException(Texts.F("{0} was not downloaded.", Name));
    }

    public bool HasUpdate => Latest is not null && Installed is not null && VersionComparer.Instance.Compare(Installed, Latest.Version) < 0;
    public string InstalledText => Installed is { } v ? Texts.F("Version here: {0}", v) : Texts.T("Not downloaded yet");
    /// <summary>That it was not checked either says nothing more about what is not there.</summary>
    public bool HasLatestText => Latest is not null || Installed is not null;
    public string LatestText => Describe(Latest, CanDownload);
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
        if (DoubtsAbout(release.Version) is { } doubts) AskToDownload(doubts);
        // (GitHub names one for every file uploaded since mid-2025)
        var unverified = release.Sha256 is null;
        if (unverified) AskToDownload(Texts.F("GitHub names no checksum for {0}. WiReWrap can therefore not verify that the file arrives unchanged. If you are not sure, wait for the next version.", release.AssetName));
        await Task.Run(() => store.DownloadAsync(Kind, release, progress, unverified, stop), stop);
        Job.CanCancel = false;
        await ArrivedAsync();
    }, canCancel: true);

    private async Task ArrivedAsync()
    {
        Refresh();
        if (Kind == ComponentKind.Real) await _main.Real.RefreshSystemCopiesAsync();
        _main.WriteAsync(_main.Store.RemoveOld).Go();
    }

    /// <summary>Takes what the user already has instead of a download, and says what came of it.</summary>
    public async Task<string> TakeAsync(LocalPackage package, CancellationToken stop)
    {
        var store = _main.Store;
        if (NotNeeded(package.Version) is { } known) return known;
        var origin = new Origin(package.Sha256 is { } sha && sha.Equals(Latest?.Sha256, StringComparison.OrdinalIgnoreCase) ? Latest : null);
        if (origin.Release is null)
        {
            try { origin = await Task.Run(() => store.FindOriginAsync(package, stop), stop); }
            catch (UserException e) { ErrorLog.Note(e, "Checking a package of " + Name); }
        }
        var (release, isChanged) = origin;
        // (without a version it cannot be kept, which is said there)
        if ((release?.Version ?? package.Version) is { } version)
        {
            if (NotNeeded(version) is { } late) return late;
            var warnings = new List<string>();
            if (DoubtsAbout(version) is { } doubts) warnings.Add(doubts);
            if (isChanged) warnings.Add(Texts.F("{0} is not the package that the project offers as version {1}: the checksum is another one. Either somebody has packed it anew, or it has been changed.", package.Source, version));
            else if (release is null) warnings.Add(Texts.F("WiReWrap cannot verify that {0} is unchanged: the project names no checksum for it. Only use it if it comes from the project itself.", package.Source));
            if (warnings.Count > 0 && !_main.Ask(new($"{Name} {version}", string.Join("\n\n", warnings) + "\n\n" + Texts.T("Use it all the same?"), Texts.T("Use"), Texts.T("Cancel")) { IsWarning = true }))
                return Texts.F("{0} {1} was not taken over.", Name, version);
        }
        await Task.Run(() => store.KeepAsync(package, release, stop), stop);
        await ArrivedAsync();
        return Texts.F("{0} {1} was taken over from {2}.", Name, Installed, package.Source);
    }

    private string? NotNeeded(string? version) => version is not null && _main.Store.InstalledVersion(Kind) is { } here && VersionComparer.Instance.Compare(here, version) >= 0
        ? Texts.F("{0} {1} is not needed: version {2} is already here.", Name, version, here) : null;

    private async Task DownloadAsync()
    {
        try { await Job.WantAsync(FetchAsync()); }
        catch (Exception e) when (Job.IsUsersWish(e)) { return; }
        catch (Exception e)
        {
            _main.Fail(e, "Download of " + Name);
            return;
        }
        finally { _main.Updates.Refresh(); }
        _main.Tell(Texts.F("{0} {1} has been downloaded.", Name, Installed));
    }

    public void Refresh()
    {
        Installed = _main.Store.InstalledVersion(Kind);
        RaiseAll(nameof(HasUpdate), nameof(InstalledText), nameof(LatestText), nameof(HasLatestText), nameof(About), nameof(ButtonText), nameof(CanDownload), nameof(Notes), nameof(HasNotes));
    }
}
