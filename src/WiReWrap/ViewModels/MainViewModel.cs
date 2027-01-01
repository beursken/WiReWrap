using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

public enum Page { Games, Sound, Real, Alsoft, DgVoodoo, DxWnd, DxWrapper, DDrawCompat, Dxvk, SpecialK, Xidi, Computer, Updates, About }

public sealed class MainViewModel : ObservableObject
{
    public AppPaths Paths { get; }
    public AppSettings Settings { get; }
    public ComponentStore Store { get; }
    public SystemIntegration Registered { get; }
    public CompatibilityStore CompatibilityStore { get; }
    public OwnShortcuts Shortcuts { get; }

    public ComputerViewModel Computer { get; }
    public GamesViewModel Games { get; }
    public ProfilesViewModel Profiles { get; }
    public OptionsViewModel Real { get; }
    public OptionsViewModel Alsoft { get; }
    public OptionsViewModel DgVoodoo { get; }
    public OptionsViewModel Xidi { get; }
    public OptionsViewModel DxWnd { get; }
    public OptionsViewModel DxWrapper { get; }
    public OptionsViewModel DDrawCompat { get; }
    public OptionsViewModel Dxvk { get; }
    public OptionsViewModel SpecialK { get; }
    public IReadOnlyList<OptionsViewModel> OptionPages { get; }
    public UpdatesViewModel Updates { get; }
    public AboutViewModel About { get; }

    public MainViewModel(AppPaths paths, ComponentStore? store = null, SystemIntegration? registered = null, CompatibilityStore? compatibility = null)
    {
        Paths = paths;
        Settings = AppSettings.Load(paths);
        Texts.Current.Use(Settings.Language);
        Store = store ?? new ComponentStore(paths);
        Registered = registered ?? new SystemIntegration(paths);
        CompatibilityStore = compatibility ?? new CompatibilityStore();
        Shortcuts = new OwnShortcuts(paths, AppInfo.Build.Exe);
        Computer = new ComputerViewModel(this);
        Games = new GamesViewModel(this);
        Real = new OptionsViewModel(this, ComponentKind.Real);
        Alsoft = new OptionsViewModel(this, ComponentKind.OpenAlSoft);
        DgVoodoo = new OptionsViewModel(this, ComponentKind.DgVoodoo);
        Xidi = new OptionsViewModel(this, ComponentKind.Xidi);
        DxWnd = new OptionsViewModel(this, ComponentKind.DxWnd);
        DxWrapper = new OptionsViewModel(this, ComponentKind.DxWrapper);
        DDrawCompat = new OptionsViewModel(this, ComponentKind.DDrawCompat);
        Dxvk = new OptionsViewModel(this, ComponentKind.Dxvk);
        SpecialK = new OptionsViewModel(this, ComponentKind.SpecialK);
        OptionPages = [Real, Alsoft, DgVoodoo, DxWnd, DxWrapper, DDrawCompat, Dxvk, SpecialK, Xidi];
        Updates = new UpdatesViewModel(this);
        Profiles = new ProfilesViewModel(this);
        About = new AboutViewModel(this);
        AddToStartMenu = new Command(() => About.IsInStartMenu = true);
        CloseMessage = new Command(() => (Message, IsError) = (null, false));
        if (Settings.SetAside is { } file)
            Tell(Texts.F("The settings of WiReWrap were damaged, so it starts with the default ones. What is set up in your games stays. Games and folders that you added yourself have to be added again. The damaged file is kept as {0}.", file), true);
        else if (Settings.IsUnreadable)
            Tell(Texts.F("{0} cannot be read at the moment, so WiReWrap starts with the default settings and does not save any until it is started again.", paths.StateFile), true);
    }

    /// <summary>Once, and not together with the warning of a beta version.</summary>
    private void OfferStartMenu()
    {
        if (HasMessage || Settings.StartMenuOffered) return;
        Settings.StartMenuOffered = true;
        SaveSettings();
        if (About.IsInStartMenu) return;
        Tell(Texts.T("WiReWrap is not in the Start menu yet. You can change this later on the page “About”."));
        OffersStartMenu = true;
    }

    private bool _offersStartMenu;
    /// <summary>Whether the message on top has a button for it.</summary>
    public bool OffersStartMenu { get => _offersStartMenu; private set => Set(ref _offersStartMenu, value); }
    public ICommand AddToStartMenu { get; }

    /// <summary>Warns of a beta version, once for each.</summary>
    public void TellOfBeta(AppBuild build)
    {
        if (!build.IsBeta || Settings.BetaSeen == build.Version)
        {
            OfferStartMenu();
            return;
        }
        Tell(AppInfo.BetaText);
        Settings.BetaSeen = build.Version;
        SaveSettings();
    }

    public async Task StartAsync()
    {
        await Task.WhenAll(Computer.RefreshAsync(), Real.CheckSystemAsync(), Games.ScanAsync(), Updates.StartAsync());
        await WriteAsync(Store.RemoveOld);
    }

    public IReadOnlyList<Language> Languages => Texts.Languages;
    public Language? Language
    {
        get => Languages.First(l => l.Code == Texts.Current.Code);
        set
        {
            if (value is null || value.Code == Texts.Current.Code) return;
            Texts.Current.Use(value.Code);
            Settings.Language = value.Code;
            SaveSettings();
            DropMessage();
            foreach (var p in OptionPages) p.RefreshTexts();
            Games.RefreshTexts();
            Profiles.Refresh();
            Computer.RefreshTexts();
            About.RefreshTexts();
            Raise(nameof(Language));
        }
    }

    private int _pageIndex;
    public int PageIndex
    {
        get => _pageIndex;
        set
        {
            if (value < 0 || !Set(ref _pageIndex, value)) return;
            DropMessage();
            if (CurrentPage == Profiles) Profiles.Refresh();
            // (the page has to be in the side bar before it can be chosen there)
            RefreshSideBar();
            RaiseAll(nameof(CurrentPage), nameof(ShownPage));
            // (its settings may have been changed on another page)
            Games.LookAgain();
        }
    }

    /// <summary>The same for the side bar.</summary>
    public Page ShownPage { get => (Page)PageIndex; set => PageIndex = (int)value; }

    /// <summary>Whether the side bar has a wrapper for graphics to show.</summary>
    public bool OffersGraphics => new[] { DgVoodoo, DxWnd, DxWrapper, DDrawCompat, Dxvk, SpecialK }.Any(p => p.IsInSideBar);
    internal void RefreshSideBar()
    {
        foreach (var p in OptionPages) p.RefreshSideBar();
        Raise(nameof(OffersGraphics));
    }

    /// <summary>Goes to the options of a wrapper for one game.</summary>
    internal void ShowOptions(ComponentKind kind, GameViewModel game)
    {
        var page = OptionPages.First(p => p.Kind == kind);
        page.Show(game);
        ShownPage = PageOf(page);
    }

    private Page PageOf(OptionsViewModel p) => Page.Real + OptionPages.ToList().IndexOf(p);

    public object CurrentPage => (Page)PageIndex switch
    {
        Page.Sound => Profiles, Page.Real => Real, Page.Alsoft => Alsoft, Page.DgVoodoo => DgVoodoo, Page.Xidi => Xidi, Page.DxWnd => DxWnd, Page.DxWrapper => DxWrapper, Page.DDrawCompat => DDrawCompat, Page.Dxvk => Dxvk, Page.SpecialK => SpecialK, Page.Computer => Computer, Page.Updates => Updates, Page.About => About, _ => Games,
    };

    // ---------------------------------------------------------------- what came of it

    private string? _message;
    public string? Message { get => _message; private set { Set(ref _message, value); Raise(nameof(HasMessage)); OffersStartMenu = false; } }
    public bool HasMessage => Message is not null;
    private bool _isError;
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public ICommand CloseMessage { get; }

    /// <summary>Shows a result. Trouble stays until it is closed: jobs run side by side, and another's result must not hide it.</summary>
    public void Tell(string text, bool error = false)
    {
        if (IsError && Message is { } old) Message = old.Contains(text) ? old : old + "\n" + text;
        else
        {
            IsError = error;
            Message = text;
        }
    }

    /// <summary>Shows what went wrong and notes it down for a report.</summary>
    public void Fail(Exception e, string during)
    {
        ErrorLog.Write(Paths, e, during);
        Tell(TextOf(e), true);
    }

    public string TextOf(Exception e) => Trouble.TextOf(e, ErrorLog.FileOf(Paths));

    private void DropMessage()
    {
        if (!IsError) Message = null;
    }

    public bool CanDrop => Games.Job.IsIdle && Updates.Job.IsIdle;

    /// <summary>What was dragged into the window: wrappers on their page, or packages, which are no games anywhere.</summary>
    public Task DropAsync(IReadOnlyList<string> files)
    {
        if (ShownPage != Page.Updates && !files.All(ComponentStore.IsPackage)) return Games.DropAsync(files);
        ShownPage = Page.Updates;
        return Updates.TakeAsync(files);
    }

    public Func<Question, bool> Ask { get; set; } = QuestionWindow.Ask;
    /// <summary>The last crash of a program in a folder since some time.</summary>
    public Func<string, DateTime, Crash?> CrashIn { get; set; } = Crash.Last;

    /// <summary>The same with a way back: null if the user wants neither.</summary>
    public Func<Question, bool?> AskOrBack { get; set; } = QuestionWindow.AskOrBack;

    public bool HasUnsaved => OptionPages.Any(p => p.IsDirty);

    /// <summary>Before the program ends: asks what becomes of settings that are not saved. False if it is not to end.</summary>
    public async Task<bool> SettleOptionsAsync()
    {
        var open = OptionPages.Where(p => p.IsDirty).ToList();
        if (open.Count == 0) return true;
        if (AskOrBack(new(Texts.T("Save the settings?"),
                Texts.T("These settings are changed but not saved:") + "\n\n" + string.Join("\n", open.Select(p => $"• {p.Title} ({p.Scope?.Label})")),
                Texts.T("Save"), Texts.T("Do not save")) { IsDoDefault = true, Back = Texts.T("Cancel") }) is not { } save) return false;
        foreach (var p in open)
        {
            if (!save)
            {
                p.Load();
                await p.Loading;
            }
            else if (!await p.SaveAsync())
            {
                // (the page says at the value what is wrong with it)
                ShownPage = PageOf(p);
                return false;
            }
        }
        return true;
    }

    /// <summary>Lets the user fill in an entry. True if it is to be kept.</summary>
    public Func<FixEditorViewModel, bool> AskFix { get; set; } = e => new FixWindow(e).ShowDialog() == true;

    /// <summary>What Windows says about it. The exception's own text puts a long English sentence before that. Some of its texts have a gap for the name of the file.</summary>
    internal static string ReasonOf(Win32Exception e, string target) => new Win32Exception(e.NativeErrorCode).Message.Replace("%1", Path.GetFileName(target));

    /// <summary>Opens a page, file or folder. Windows can take its time for that.</summary>
    public async void Open(string target)
    {
        try { await Task.Run(() => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose()); }
        catch (Win32Exception e) when (e.NativeErrorCode == Elevation.Declined) { }
        catch (Win32Exception e) { Fail(new UserException(Texts.F("{0} could not be opened: {1}", target, ReasonOf(e, target)), e), "Opening"); }
    }

    // ---------------------------------------------------------------- shared by the jobs

    private readonly SemaphoreSlim _writing = new(1), _winmm = new(1);

    /// <summary>Changes to files and the registry: away from the window's thread, and one at a time.</summary>
    public async Task WriteAsync(Action work)
    {
        await _writing.WaitAsync();
        try { await Task.Run(work); }
        finally { _writing.Release(); }
    }

    private string? _unsaved;

    /// <summary>Saves what the program remembers, as it is now. The window does not wait for the disk.</summary>
    public async void SaveSettings()
    {
        _unsaved = Settings.ToJson();
        try
        {
            await WriteAsync(() =>
            {
                // (of several in a row, the first one writes what is newest)
                if (Interlocked.Exchange(ref _unsaved, null) is { } json) Settings.Write(Paths, json);
            });
        }
        catch (Exception e) { Fail(new UserException(Texts.F("The settings of WiReWrap could not be saved. {0}", TextOf(e)), e), "Saving the settings"); }
    }

    public bool IsWriting => _writing.CurrentCount == 0;

    /// <summary>Fetches a component that is not here yet. The job shows the download, which may have begun elsewhere.</summary>
    public async Task EnsureAsync(ComponentKind kind, Job job)
    {
        var c = Updates.Of(kind);
        c.Refresh();
        if (c.Installed is null) await job.FollowAsync(c.Job, c.FetchAsync());
    }

    /// <summary>Writes the report for a bug report, about one game or none, and returns its file.</summary>
    public async Task<string?> CreateReportAsync(Job job, Report.Game? game)
    {
        var file = Path.Combine(Paths.LogsDir, "WiReWrap-report.txt");
        if (!await job.RunAsync(Texts.T("Writing the report …"), () => Task.Run(() =>
        {
            var text = Report.Create(Paths, Store, AppInfo.Build.Version, game);
            Directory.CreateDirectory(Paths.LogsDir);
            File.WriteAllText(file, text);
        }))) return null;
        Tell(Texts.F("The report is in {0}. Nothing has been sent. Folders, user name and computer name are taken out; please read it through all the same before you pass it on.", file));
        return file;
    }

    public async Task EnsureWinmmAsync(CancellationToken stop)
    {
        await _winmm.WaitAsync(stop);
        try { await Task.Run(() => Store.EnsureWinmmAsync(stop), stop); }
        finally { _winmm.Release(); }
    }
}
