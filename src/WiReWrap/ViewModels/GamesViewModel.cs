using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

public sealed class GamesViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly Lazy<GameScanner> _scanner = new(() => new GameScanner(GameDatabase.LoadEmbedded()));

    public ObservableCollection<GameViewModel> Games { get; } = [];
    public ICollectionView View { get; }

    public Job Job { get; }
    public ICommand Scan { get; }
    public ICommand Add { get; }
    public ICommand AddFolder { get; }
    public ICommand InstallAll { get; }
    public ICommand RemoveAll { get; }

    public GamesViewModel(MainViewModel main)
    {
        _main = main;
        Job = new Job(main);
        View = CollectionViewSource.GetDefaultView(Games);
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(GameViewModel.Group)));
        View.SortDescriptions.Add(new SortDescription(nameof(GameViewModel.GroupOrder), ListSortDirection.Ascending));
        View.SortDescriptions.Add(new SortDescription(nameof(GameViewModel.Title), ListSortDirection.Ascending));
        View.Filter = o => Filter.Length == 0 || ((GameViewModel)o).Title.Contains(Filter, StringComparison.CurrentCultureIgnoreCase);
        Scan = new Command(() => _ = ScanAsync(), () => Job.IsIdle);
        Add = new Command(() => _ = AddGameAsync(), () => Job.IsIdle);
        AddFolder = new Command(AddSearchFolder, () => Job.IsIdle);
        InstallAll = new Command(() => _ = InstallAllAsync(), () => Job.IsIdle && Pending.Any());
        RemoveAll = new Command(() => _ = RemoveAllAsync(), () => Job.IsIdle);
        // (a running game writes its log while this window is open)
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => { if (main.PageIndex == (int)Page.Games && Selected is { IsLooking: false } g) _ = g.LookAsync(); };
        timer.Start();
    }

    private string _filter = "";
    public string Filter { get => _filter; set { if (Set(ref _filter, value)) View.Refresh(); } }

    private GameViewModel? _selected;
    public GameViewModel? Selected { get => _selected; set { Set(ref _selected, value); Raise(nameof(HasSelection)); _ = value?.LookAsync(); } }
    public bool HasSelection => Selected is not null;

    public string Summary => Games.Count == 0 ? "" : Texts.N(Games.Count, "{0} game found, {1} set up", "{0} games found, {1} set up", Games.Count(g => g.IsInstalled));
    public bool HasInstalled => Games.Any(g => g.IsInstalled);
    private bool _isEmpty;
    public bool IsEmpty { get => _isEmpty; private set => Set(ref _isEmpty, value); }

    /// <summary>Games that can be set up without asking anything: not those that would need winmm.dll.</summary>
    private IEnumerable<GameViewModel> Pending => Games.Where(g => !g.IsInstalled && g.Analysis.Supported && !g.Analysis.Recommended.HasFlag(Engines.RealWinmm));

    /// <summary>Games that are still there keep their place, so the list can be used while this runs.</summary>
    public Task ScanAsync() => Job.RunAsync(Texts.T("Looking for games …"), async () =>
    {
        var s = _main.Settings;
        string[] extra = [.. s.ExtraFolders], manual = [.. s.ManualGames];
        var chosen = new Dictionary<string, string>(s.ChosenExe, s.ChosenExe.Comparer);
        var known = Games.ToList();
        var (progress, stop) = (Job.Reporter, Job.Stop);
        var found = await Task.Run(() =>
        {
            var list = _scanner.Value.Scan(extra, progress, stop).ToList();
            foreach (var exe in manual.Where(File.Exists))
                if (!list.Any(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))) list.Add(_scanner.Value.FromExe(exe));
            return list.AsParallel().AsOrdered().WithCancellation(stop)
                .Select(g => known.FirstOrDefault(k => k.IsFor(g)) ?? new GameViewModel(_main, g, chosen.GetValueOrDefault(g.Folder))).ToList();
        }, stop);
        Job.CanCancel = false;
        // (meanwhile a game may have been taken off the list)
        found.RemoveAll(g => g.IsManual && !IsManual(g.Exe));
        foreach (var g in Games.Where(g => !found.Contains(g) && g.Job.IsIdle).ToList()) Games.Remove(g);
        var kept = Games.ToList();
        foreach (var g in found.Where(g => !kept.Any(k => k.Exe.Equals(g.Exe, StringComparison.OrdinalIgnoreCase)))) Games.Add(g);
        await Task.WhenAll(kept.Where(g => g.Job.IsIdle).Select(g => g.RefreshAsync()));
        if (Selected is null || !Games.Contains(Selected)) Selected = View.Cast<GameViewModel>().FirstOrDefault();
        Update();
    }, canCancel: true);

    private bool IsManual(string exe) => _main.Settings.ManualGames.Contains(exe, StringComparer.OrdinalIgnoreCase);

    /// <summary>After a game's state has changed.</summary>
    public void Update()
    {
        var selected = Selected;
        View.Refresh();
        Selected = selected;
        IsEmpty = Games.Count == 0;
        Raise(nameof(Summary));
        Raise(nameof(HasInstalled));
        foreach (var p in _main.OptionPages) p.RefreshScopes();
        _main.Updates.Refresh();
    }

    public void RefreshTexts()
    {
        foreach (var g in Games) g.RefreshTexts();
        Update();
    }

    private async Task AddGameAsync()
    {
        var d = new OpenFileDialog { Title = Texts.T("Choose the program file of the game"), Filter = Texts.T("Programs|*.exe") };
        if (d.ShowDialog() == true) await AddAsync(d.FileName);
    }

    public async Task AddAsync(string exe)
    {
        var g = Games.FirstOrDefault(x => x.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase));
        if (g is null)
        {
            if (!await Job.RunAsync(Texts.F("Examining {0} …", Path.GetFileName(exe)), async () => g = await Task.Run(() => new GameViewModel(_main, _scanner.Value.FromExe(exe), null)))) return;
            Games.Add(g!);
            _main.Settings.ManualGames.Add(exe);
            _main.Settings.Save(_main.Paths);
        }
        Selected = g;
        Update();
    }

    private void AddSearchFolder()
    {
        var d = new OpenFolderDialog { Title = Texts.T("Choose a folder with games") };
        if (d.ShowDialog() == true) _ = SearchFoldersAsync([d.FolderName]);
    }

    private Task SearchFoldersAsync(IEnumerable<string> folders)
    {
        var known = _main.Settings.ExtraFolders;
        known.AddRange(folders.Except(known, StringComparer.OrdinalIgnoreCase).ToList());
        _main.Settings.Save(_main.Paths);
        return ScanAsync();
    }

    /// <summary>Takes programs, shortcuts to them and folders that were dragged into the window.</summary>
    public async Task DropAsync(IReadOnlyList<string> files)
    {
        if (Job.IsRunning) return;
        _main.PageIndex = (int)Page.Games;
        var (programs, folders, others) = await Task.Run(() =>
        {
            var targets = files.Select(f => (File: f, Target: Shortcut.TargetOf(f) ?? f)).ToList();
            return (targets.Where(t => File.Exists(t.Target) && Path.GetExtension(t.Target).Equals(".exe", StringComparison.OrdinalIgnoreCase)).Select(t => t.Target).ToList(),
                targets.Where(t => Directory.Exists(t.Target)).Select(t => t.Target).ToList(),
                targets.Where(t => !Directory.Exists(t.Target) && !(File.Exists(t.Target) && Path.GetExtension(t.Target).Equals(".exe", StringComparison.OrdinalIgnoreCase))).Select(t => Path.GetFileName(t.File)).ToList());
        });
        if (others.Count > 0) _main.Tell(Texts.F("Neither a program nor a folder: {0}. Please drag the program file of the game, a shortcut to it or its folder here.", string.Join(", ", others)), true);
        foreach (var exe in programs) await AddAsync(exe);
        if (folders.Count > 0) await SearchFoldersAsync(folders);
    }

    public void Forget(GameViewModel g)
    {
        _main.Settings.ManualGames.RemoveAll(x => x.Equals(g.Exe, StringComparison.OrdinalIgnoreCase));
        _main.Settings.Save(_main.Paths);
        Games.Remove(g);
        Selected = Games.FirstOrDefault();
        Update();
    }

    private async Task InstallAllAsync()
    {
        var games = Pending.ToList();
        var list = string.Join("\n", games.Take(15).Select(g => "• " + g.Title)) + (games.Count > 15 ? "\n…" : "");
        if (!_main.Ask(new(Texts.T("Set up all"),
                Texts.F("Set up these games with the recommended settings ({0})?\n\n{1}\n\nExisting DLLs are backed up. Where a known settings file of a game has EAX turned off, it is turned on.", games.Count, list),
                Texts.T("Set up"), Texts.T("Cancel")) { IsDoDefault = true })) return;
        await ApplyManyAsync(games.Select(g => (g, g.Analysis.Recommended)).ToList(), Job, n => Texts.N(n, "{0} game set up.", "{0} games set up."));
    }

    private async Task RemoveAllAsync()
    {
        var games = Games.Where(g => g.IsInstalled).ToList();
        var list = string.Join("\n", games.Take(15).Select(g => "• " + g.Title)) + (games.Count > 15 ? "\n…" : "");
        if (!_main.Ask(new(Texts.T("Reset all"),
                Texts.F("Bring back the original files in these games ({0})?\n\n{1}\n\nAfterwards no DLL of WiReWrap is left in their folders. Logs stay, and settings files as well if you keep them.", games.Count, list),
                Texts.T("Reset all"), Texts.T("Cancel")))) return;
        var own = games.Sum(g => g.OwnFiles().Count);
        var delete = own > 0 && _main.Ask(new(Texts.T("Reset all"),
                Texts.N(own, "Also delete the {0} settings file that WiReWrap has made for these games?", "Also delete the {0} settings files that WiReWrap has made for these games?"),
                Texts.T("Delete"), Texts.T("Keep")));
        await ApplyManyAsync(games.Select(g => (g, Engines.None)).ToList(), Job, n => Texts.N(n, "{0} game: the original files are back in place.", "{0} games: the original files are back in place."), delete);
    }

    /// <summary>Several games one after the other: one that fails does not stop the rest.</summary>
    /// <param name="delete">Also deletes the settings files WiReWrap has made for them.</param>
    public async Task ApplyManyAsync(IReadOnlyList<(GameViewModel Game, Engines Engines)> games, Job job, Func<int, string> done, bool delete = false)
    {
        var failed = new List<string>();
        var ok = 0;
        if (!await job.RunAsync(Texts.T("Setting up games …"), async () =>
        {
            for (var i = 0; i < games.Count && !job.Stop.IsCancellationRequested; i++)
            {
                var (g, engines) = games[i];
                job.Text = g.JobText(engines) + $" ({i + 1}/{games.Count})";
                job.Progress = (double)i / games.Count;
                try
                {
                    // (a download for the game ends with it; what is being changed is brought to its end)
                    using (job.Stop.Register(g.Job.Cancel)) await g.ApplyAsync(engines, delete);
                    ok++;
                }
                catch (OperationCanceledException) when (job.Stop.IsCancellationRequested) { }
                catch (Exception e)
                {
                    if (!Job.IsUsersWish(e)) ErrorLog.Write(_main.Paths, e, job.Text);
                    failed.Add($"{g.Title}: {e.Message}");
                }
            }
        }, canCancel: true)) return;
        Update();
        if (failed.Count > 0) _main.Tell(Texts.F("Done: {0}. Failed: {1}.", ok, failed.Count) + "\n" + string.Join("\n", failed), true);
        else _main.Tell(done(ok));
    }
}

/// <summary>One line on the last run of a game.</summary>
public sealed record CheckLine(string Text, bool IsGood = false, bool IsWarning = false)
{
    public override string ToString() => Text;
}

/// <summary>A log in the list of a game.</summary>
public sealed record LogLine(GameLog Log)
{
    public string Name => Path.GetFileName(Log.File);
    public override string ToString() => Name;
    public string Details => $"{(Log.Source is { } s ? ComponentStore.NameOf(s) : Texts.T("by the game itself"))} · {Math.Max(1, Log.Size / 1024):n0} KB · {Log.When:g}";
}

public sealed class GameViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly FoundGame _game;

    public GameViewModel(MainViewModel main, FoundGame game, string? chosen)
    {
        _main = main;
        _game = game;
        _exe = chosen is not null && game.Executables.Contains(chosen, StringComparer.OrdinalIgnoreCase) ? chosen : game.Exe;
        Analysis = GameAnalyzer.Analyze(_exe, game.Info);
        State = Installer.GetState(_exe);
        ResetChoice();
        Job = new Job(main);
        Recommended = new RecommendationViewModel(main, this, game.Info);
        Apply = new Command(() => _ = ApplyClickedAsync(), () => Job.IsIdle && (Choice != State.Engines || Recommended.IsPlanned) && (Choice != Engines.None || IsInstalled));
        Remove = new Command(() => _ = RunAsync(Engines.None), () => Job.IsIdle);
        Undo = new Command(() => _ = UndoAsync(), () => Job.IsIdle && CanUndo);
        MakeReport = new Command(async () => { if (await CreateReportAsync() is { } file) main.Open(file); }, () => Job.IsIdle);
        Start = new Command(() => _ = StartGameAsync(), () => Job.IsIdle);
        OpenFolder = new Command(() => main.Open(Path.GetDirectoryName(Exe)!));
        OpenWiki = new Command(() => main.Open("https://www.pcgamingwiki.com/w/index.php?search=" + Uri.EscapeDataString(Title)));
        // (the pages are not there yet while the window is being made: they are asked for on the click)
        Command Settings(Func<OptionsViewModel> options, Page page) => new(() => { options().Show(this); main.PageIndex = (int)page; });
        RealSettings = Settings(() => main.Real, Page.Real);
        AlsoftSettings = Settings(() => main.Alsoft, Page.Alsoft);
        DgVoodooSettings = Settings(() => main.DgVoodoo, Page.DgVoodoo);
        XidiSettings = Settings(() => main.Xidi, Page.Xidi);
        DxWndSettings = Settings(() => main.DxWnd, Page.DxWnd);
        DxWrapperSettings = Settings(() => main.DxWrapper, Page.DxWrapper);
        Forget = new Command(() => main.Games.Forget(this), () => Job.IsIdle);
        ShowLog = new Command(p => _ = ShowLogAsync(((LogLine)p!).Log.File == ShownLog ? null : ((LogLine)p).Log.File));
        OpenLog = new Command(() => main.Open(ShownLog!), () => ShownLog is not null);
        DeleteLog = new Command(p => _ = DeleteLogsAsync([((LogLine)p!).Log]));
        DeleteLogs = new Command(() => _ = DeleteLogsAsync([.. Logs.Select(l => l.Log).Where(l => l.Source is not null)]));
    }

    // ---------------------------------------------------------------- EAX in the game's own settings

    private EaxSwitch? _eax;
    public bool HasEaxSwitch => _eax is not null;
    public string EaxSwitchText => _eax is null ? "" : Texts.F("EAX turned on in {0}", Path.GetFileName(_eax.File));
    public string EaxFile => _eax?.File ?? "";

    public bool EaxOn
    {
        get => _eax?.IsOn ?? false;
        set => _ = TurnEaxAsync(value);
    }

    private async Task TurnEaxAsync(bool on)
    {
        if (_eax is not { } eax) return;
        var ok = await Job.RunAsync(Texts.T("Saving …"), () => _main.WriteAsync(() => eax.Turn(on)));
        if (ok)
        {
            // (the user has decided: nothing to put back later)
            if (_main.Settings.EaxBefore.Remove(eax.File)) _main.Settings.Save(_main.Paths);
            _main.Tell(on ? Texts.F("EAX is turned on in {0}.", eax.File) : Texts.F("EAX is turned off in {0}.", eax.File));
        }
        await LookAsync();
        Raise(nameof(EaxOn));
    }

    // ---------------------------------------------------------------- what the game's files say: EAX switch and last run

    private DateTime? _started;
    private int _look, _looking;
    public bool IsLooking => _looking > 0;
    private IReadOnlyList<CheckLine> _checks = [];
    public IReadOnlyList<CheckLine> Checks { get => _checks; private set { if (!_checks.SequenceEqual(value)) Set(ref _checks, value); } }

    /// <summary>Reads both anew. Where this is called again before it is done, the last call counts.</summary>
    public async Task LookAsync()
    {
        var id = ++_look;
        var (exe, info, engines, started, paths, probe) = (Exe, _game.Info, State.Engines, _started, _main.Paths, UseDxWnd && _canWrite is null);
        _looking++;
        try
        {
            var (eax, checks, canWrite, logs) = await Task.Run(() =>
            {
                var lines = new List<CheckLine>();
                if (engines.HasFlag(Engines.Real)) lines.Add(Describe(ComponentKind.Real, SoundLog.RealFile(exe), started));
                if (engines.HasFlag(Engines.OpenAlSoft)) lines.Add(Describe(ComponentKind.OpenAlSoft, SoundLog.AlsoftFile(paths, exe), started));
                return (EaxSwitch.Find(exe, info), lines, probe ? Installer.CanWrite(Path.GetDirectoryName(exe)!) : (bool?)null,
                    GameLogs.Find(paths, exe).OrderBy(l => l.Source is null).ThenByDescending(l => l.When).Select(l => new LogLine(l)).ToList());
            });
            if (id != _look) return;
            if (canWrite is not null)
            {
                _canWrite = canWrite;
                Raise(nameof(IsLocked));
            }
            var changed = eax?.File != _eax?.File || eax?.IsOn != _eax?.IsOn;
            _eax = eax;
            if (changed) RaiseAll(nameof(HasEaxSwitch), nameof(EaxSwitchText), nameof(EaxFile), nameof(EaxOn));
            Checks = checks;
            await Recommended.LookAsync();
            if (id != _look) return;
            if (logs.SequenceEqual(Logs)) return;
            Logs = logs;
            RaiseAll(nameof(Logs), nameof(HasLogs), nameof(LogsText), nameof(HasOwnLogs));
            await ShowLogAsync(logs.Any(l => l.Log.File == ShownLog) ? ShownLog : null);
        }
        finally { _looking--; }
    }

    // ---------------------------------------------------------------- its logs

    private const int ShownLines = 300;
    public IReadOnlyList<LogLine> Logs { get; private set; } = [];
    public bool HasLogs => Logs.Count > 0;
    /// <summary>Whether there are logs of what was set up here: only those go all at once.</summary>
    public bool HasOwnLogs => Logs.Count(l => l.Log.Source is not null) > 1;
    public string LogsText => Texts.F("Logs ({0})", Logs.Count);
    public string? ShownLog { get; private set; }
    public string? ShownLogName => Path.GetFileName(ShownLog);
    public string LogText { get; private set; } = "";
    public bool HasShownLog => ShownLog is not null;
    public ICommand ShowLog { get; }
    public ICommand OpenLog { get; }
    public ICommand DeleteLog { get; }
    public ICommand DeleteLogs { get; }

    private async Task ShowLogAsync(string? file)
    {
        ShownLog = file;
        var text = file is null ? "" : await Task.Run(() => GameLogs.Lines(file) switch
        {
            null => Texts.T("This file cannot be shown here."),
            { Length: > ShownLines } l => Texts.F("… the last {0} of {1} lines:", ShownLines, l.Length) + "\n" + string.Join("\n", l[^ShownLines..]),
            var l => string.Join("\n", l),
        });
        if (file != ShownLog) return;
        LogText = text;
        RaiseAll(nameof(ShownLogName), nameof(HasShownLog), nameof(LogText));
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task DeleteLogsAsync(IReadOnlyList<GameLog> logs)
    {
        if (await Job.RunAsync(Texts.T("Deleting logs …"), () => _main.WriteAsync(() => { foreach (var l in logs) GameLogs.Delete(l.File); })))
            _main.Tell(Texts.N(logs.Count, "{0} log is in the recycle bin.", "{0} logs are in the recycle bin."));
        await LookAsync();
    }

    private (string File, SoundCheck? Check)? _read;

    private SoundCheck? ReadLog(ComponentKind kind, string? file)
    {
        // (a log that nobody writes any more need not be read again every other second)
        if (file is null) return null;
        if (_read is { } r && r.File == file && r.Check is { } c && c.When == File.GetLastWriteTime(file) && DateTime.Now - c.When > TimeSpan.FromMinutes(1)) return c;
        var check = SoundLog.Read(kind, file);
        _read = (file, check);
        return check;
    }

    private CheckLine Describe(ComponentKind kind, string? file, DateTime? started)
    {
        var name = ComponentStore.NameOf(kind);
        var c = ReadLog(kind, file);
        if (started is { } start && (c is null || c.When < start))
            return DateTime.Now - start < TimeSpan.FromSeconds(30)
                ? new CheckLine(Texts.F("{0}: waiting for the game to open its sound …", name))
                : new CheckLine(Texts.F("{0}: no log since the start. Either it was not loaded, or a launcher has started the game anew.", name), IsWarning: true);
        return c is null ? new CheckLine(Texts.F("{0}: not checked yet. Start the game from here, play a moment and look here again.", name))
            : new CheckLine(c.State switch
            {
                SoundState.Eax when c.Eax > 0 => Texts.F("{0}: the game has used EAX {1} ({2:g}).", name, c.Eax, c.When),
                SoundState.Eax => Texts.F("{0}: the game has used EAX ({1:g}).", name, c.When),
                SoundState.A3d => Texts.F("{0}: the game has used A3D ({1:g}).", name, c.When),
                SoundState.Plain => Texts.F("{0} played the sound, but the game has not used EAX ({1:g}). Is EAX turned on in its audio options?", name, c.When),
                SoundState.DeviceFailed => Texts.F("{0} could not open the sound device ({1:g}).", name, c.When),
                _ => Texts.F("{0} was loaded, but the game has not opened any sound ({1:g}).", name, c.When),
            }, c.IsGood, !c.IsGood);
    }

    public Job Job { get; }
    public ICommand Apply { get; }
    public ICommand Remove { get; }
    public ICommand Start { get; }
    public ICommand Undo { get; }
    public ICommand MakeReport { get; }
    public ICommand OpenFolder { get; }
    public ICommand OpenWiki { get; }
    public ICommand RealSettings { get; }
    public ICommand AlsoftSettings { get; }
    public ICommand DgVoodooSettings { get; }
    public ICommand XidiSettings { get; }
    public ICommand DxWndSettings { get; }
    public ICommand DxWrapperSettings { get; }
    public ICommand Forget { get; }

    public string Title => _game.Title;
    public string Source => Texts.T(_game.Source);
    public bool IsManual => _game.Source == GameScanner.ByHand;
    public string Folder => Path.GetDirectoryName(Exe)!;
    public string Eax => _game.Info switch
    {
        null => Texts.T("Not in the game lists"),
        { Eax.Length: 0 } => Texts.T("EAX (version unknown)"),
        var i => "EAX " + string.Join(", ", i.Eax),
    };
    public string Note => Texts.T(_game.Info?.Note ?? "");
    public bool HasNote => Note.Length > 0;

    public GameAnalysis Analysis { get; private set; }
    public string Reason => Texts.T(Analysis.Reason);
    public InstallState State { get; private set; }
    public bool IsInstalled => State.Engines != Engines.None;
    public bool HasDgVoodoo => (State.Engines & Engines.DgVoodoo) != 0;
    public bool HasXidi => State.Engines.HasFlag(Engines.Xidi);
    public bool HasDxWrapper => (State.Engines & Engines.DxWrapper) != 0;
    public bool HasDxWnd => State.Engines.HasFlag(Engines.DxWnd);
    /// <summary>What replaces the sound leaves a log to look into; the wrappers do not.</summary>
    public bool HasLastRun => (State.Engines & Engines.Sound) != 0;
    public string Group => IsInstalled ? Texts.T("Already set up") : Analysis.Supported ? Texts.T("Found") : Texts.T("Not suitable");
    public int GroupOrder => IsInstalled ? 0 : Analysis.Supported ? 1 : 2;
    public string BitsText => Analysis.Bits switch { Bits.X86 => Texts.T("32-bit"), Bits.X64 => Texts.T("64-bit"), _ => Texts.T("unknown") };

    public string Status
    {
        get
        {
            var parts = new List<string>();
            if (State.RealVersion is { } r) parts.Add(State.Winmm ? Texts.F("{0} with winmm", RealName(r)) : RealName(r));
            if (State.OpenAlSoftVersion is { } a) parts.Add($"OpenAL Soft {a}");
            if (State.DgVoodooVersion is { } d) parts.Add($"dgVoodoo {d}");
            if (State.DInputTo8Version is not null) parts.Add("dinputto8");
            if (State.XidiVersion is { } x) parts.Add($"Xidi {x}");
            if (State.DxWndVersion is { } w) parts.Add($"DxWnd {w}");
            if (State.DxWrapperVersion is { } p) parts.Add($"dxwrapper {p}");
            if (State.Engines.HasFlag(Engines.D3drm)) parts.Add("D3DRM");
            if (State.Engines.HasFlag(Engines.LargeAddress)) parts.Add("4 GB");
            if (State.Engines.HasFlag(Engines.OneCore)) parts.Add(Texts.T("one core"));
            return parts.Count > 0 ? string.Join(" + ", parts) : Analysis.Supported ? Texts.F("{0} recommended", Name(Analysis.Recommended)) : BitsText;
        }
    }

    public string Foreign => State.ForeignDsound is { } f && UseReal ? Texts.F("The folder already contains another dsound.dll ({0}). It does not work as long as reAL is set up: it is backed up and put back when reAL is removed.", Texts.T(f)) : "";
    public bool HasForeign => Foreign.Length > 0;

    private static string RealName(string version) => "reAL " + (version.Length > 0 ? version : Texts.T("(old)"));
    private static string Name(Engines e) => e.HasFlag(Engines.Real) && e.HasFlag(Engines.OpenAlSoft) ? Texts.T("reAL and OpenAL Soft") : e.HasFlag(Engines.OpenAlSoft) ? "OpenAL Soft" : "reAL";

    // ---------------------------------------------------------------- which program

    public IReadOnlyList<string> Executables => _game.Executables;
    public bool HasSeveralExecutables => _game.Executables.Count > 1;
    private string _exe;
    public string Exe
    {
        get => _exe;
        set
        {
            if (value is null || !Set(ref _exe, value)) return;
            Failed = null;
            _canWrite = null;
            _main.Settings.ChosenExe[_game.Folder] = value;
            _main.Settings.Save(_main.Paths);
            _ = ExamineAsync(value);
        }
    }

    private async Task ExamineAsync(string exe)
    {
        await Job.RunAsync(Texts.F("Examining {0} …", Path.GetFileName(exe)), async () =>
        {
            var info = _game.Info;
            Analysis = await Task.Run(() => GameAnalyzer.Analyze(exe, info));
            await RefreshAsync(resetChoice: true);
        });
        _main.Games.Update();
    }

    /// <summary>Whether this is the same find of an earlier search.</summary>
    internal bool IsFor(FoundGame g) => g.Exe == _game.Exe && g.Title == _game.Title && g.Source == _game.Source && g.Info?.Name == _game.Info?.Name && g.Executables.SequenceEqual(_game.Executables);

    public RecommendationViewModel Recommended { get; }

    // ---------------------------------------------------------------- what is to be there

    private Engines _choice;
    public Engines Choice
    {
        get => _choice;
        internal set
        {
            _choice = value;
            if (UseDxWnd && _canWrite is null) _ = LookAsync();
            RaiseAll(nameof(IsLocked), nameof(UseReal), nameof(UseWinmm), nameof(UseOpenAl), nameof(ApplyText), nameof(UseDgVoodoo), nameof(UseDirectDraw), nameof(UseDirect3D8), nameof(UseDirect3D9), nameof(UseGlide), nameof(UseGlideSplash),
                nameof(UseD3drm), nameof(UseDInputTo8), nameof(UseXidi), nameof(UseDxWnd), nameof(UseDxWrapper), nameof(UseDxDirectDraw), nameof(UseDxDDrawCompat), nameof(UseDxDirect3D8), nameof(UseDxDirect3D9), nameof(UseLargeAddress), nameof(UseOneCore), nameof(Replaced), nameof(HasReplaced), nameof(Together), nameof(HasTogether), nameof(Foreign), nameof(HasForeign));
            CommandManager.InvalidateRequerySuggested();
        }
    }
    public bool CanUseOpenAl => Analysis.Bits is Bits.X86 or Bits.X64;
    public bool UseReal { get => Choice.HasFlag(Engines.Real); set => Choice = value ? Choice | Engines.Real : Choice & ~(Engines.Real | Engines.RealWinmm); }
    public bool UseWinmm { get => Choice.HasFlag(Engines.RealWinmm); set => Choice = value ? Choice | Engines.Real | Engines.RealWinmm : Choice & ~Engines.RealWinmm; }
    public bool UseOpenAl { get => Choice.HasFlag(Engines.OpenAlSoft); set => Choice = value ? Choice | Engines.OpenAlSoft : Choice & ~Engines.OpenAlSoft; }

    // ---------------------------------------------------------------- the other wrappers: only what the user ticks

    private bool Has(Engines e) => (Choice & e) != 0;
    private void Take(Engines e, bool on) => Choice = Wrappers.Adjust(on ? Choice | e : Choice & ~e, e);

    public bool UseDgVoodoo { get => Has(Engines.DgVoodoo); set { if (value != UseDgVoodoo) Choice = Wrappers.Adjust(value ? Choice | Wrappers.DgVoodooFor(Analysis) : Choice & ~Engines.DgVoodoo, Engines.DgVoodoo); } }
    public bool UseDirectDraw { get => Has(Engines.DgDirectDraw); set => Take(Engines.DgDirectDraw, value); }
    public bool UseDirect3D8 { get => Has(Engines.DgDirect3D8); set => Take(Engines.DgDirect3D8, value); }
    public bool UseDirect3D9 { get => Has(Engines.DgDirect3D9); set => Take(Engines.DgDirect3D9, value); }
    public bool UseGlide { get => Has(Engines.DgGlide); set => Take(Engines.DgGlide, value); }
    public bool UseGlideSplash { get => Has(Engines.GlideSplash); set => Take(Engines.GlideSplash, value); }
    public bool UseD3drm { get => Has(Engines.D3drm); set => Take(Engines.D3drm, value); }
    public bool UseDInputTo8 { get => Has(Engines.DInputTo8); set => Take(Engines.DInputTo8, value); }
    public bool UseXidi { get => Has(Engines.Xidi); set => Take(Engines.Xidi, value); }
    public bool UseDxWnd { get => Has(Engines.DxWnd); set => Take(Engines.DxWnd, value); }
    public bool UseDxWrapper { get => Has(Engines.DxWrapper); set { if (value != UseDxWrapper) Choice = Wrappers.Adjust(value ? Choice | Wrappers.DxWrapperFor(Analysis) : Choice & ~Engines.DxWrapper, Engines.DxWrapper); } }
    // (one of four: a button that goes out says nothing, the one that comes on does)
    public bool UseDxDirectDraw { get => Has(Engines.DxDirectDraw); set { if (value) Take(Engines.DxDirectDraw, true); } }
    public bool UseDxDDrawCompat { get => Has(Engines.DxDDrawCompat); set { if (value) Take(Engines.DxDDrawCompat, true); } }
    public bool UseDxDirect3D8 { get => Has(Engines.DxDirect3D8); set { if (value) Take(Engines.DxDirect3D8, true); } }
    public bool UseDxDirect3D9 { get => Has(Engines.DxDirect3D9); set { if (value) Take(Engines.DxDirect3D9, true); } }
    public bool UseLargeAddress { get => Has(Engines.LargeAddress); set => Take(Engines.LargeAddress, value); }
    public bool UseOneCore { get => Has(Engines.OneCore); set => Take(Engines.OneCore, value); }

    /// <summary>What only 32-bit games have: all but OpenAL Soft, Direct3D 9 and Xidi.</summary>
    public bool Is32Bit => Analysis.Bits == Bits.X86;
    public bool CanUseWrappers => Wrappers.Possible(Analysis.Bits) != Engines.None;
    public bool CanUseLargeAddress => Is32Bit && (!Analysis.LargeAddress || State.Engines.HasFlag(Engines.LargeAddress));
    /// <summary>The game came with the mark.</summary>
    public bool HasLargeAddress => Is32Bit && !CanUseLargeAddress;
    public bool CanUseOneCore => Is32Bit && (!Analysis.OneCore || State.Engines.HasFlag(Engines.OneCore));

    public string Seen
    {
        get
        {
            var (g, i) = (Analysis.Graphics, Analysis.Input);
            var names = new List<string>();
            if (g.HasFlag(Engines.DgGlide)) names.Add("Glide");
            if (g.HasFlag(Engines.DgDirectDraw)) names.Add("DirectDraw");
            if (g.HasFlag(Engines.DgDirect3D8)) names.Add("Direct3D 8");
            if (g.HasFlag(Engines.DgDirect3D9)) names.Add("Direct3D 9");
            if (g.HasFlag(Engines.D3drm)) names.Add("D3DRM");
            if (Analysis.OpenGl) names.Add("OpenGL");
            if (i.HasFlag(InputApis.DirectInput)) names.Add("DirectInput");
            if (i.HasFlag(InputApis.DirectInput8)) names.Add("DirectInput 8");
            if (i.HasFlag(InputApis.WinMm)) names.Add("WinMM");
            return Texts.T("Only tick something here if the game has a problem: a wrapper can also make a game that runs well worse.") + "\n"
                + (names.Count > 0 ? Texts.F("Recognised in the game: {0}.", string.Join(", ", names)) : Texts.T("The interfaces of the game could not be recognised."));
        }
    }

    /// <summary>Files of the game or of a mod that the choice would set aside.</summary>
    public string Replaced
    {
        get
        {
            var hit = Wrappers.Names(Choice, Analysis).Intersect(Parts(State.ForeignWrappers), StringComparer.OrdinalIgnoreCase).Except(BehindLoader, StringComparer.OrdinalIgnoreCase).ToList();
            if (hit.Count == 0) return "";
            // (only this way round: the mod gets what is left over by Xidi)
            var xidi = UseXidi ? hit.Where(n => n.StartsWith("dinput", StringComparison.OrdinalIgnoreCase)).ToList() : [];
            var loader = UseDxWrapper ? hit.Intersect(Parts(State.Loaders), StringComparer.OrdinalIgnoreCase).ToList() : [];
            var idle = hit.Except(xidi).Except(loader).ToList();
            var texts = new List<string>();
            if (idle.Count > 0) texts.Add(Texts.F("Already in the folder and not from WiReWrap: {0}. It may belong to a mod, which then does not work as long as the wrapper is set up. It is backed up and put back on removal.", string.Join(", ", idle)));
            if (xidi.Count > 0) texts.Add(Texts.F("Already in the folder and not from WiReWrap: {0}. Xidi takes its place and loads it itself, so that a mod can go on working. It is put back on removal.", string.Join(", ", xidi)));
            if (loader.Count > 0) texts.Add(Texts.F("A mod loader (Ultimate ASI Loader) is in the folder as {0}. dxwrapper takes its place and loads the mods (.asi files) itself. The loader is put back on removal.", string.Join(", ", loader)));
            if (State.ReShade && UseDgVoodoo) texts.Add(Texts.T("ReShade works together with dgVoodoo 2 if you install it for “Direct3D 10/11/12” instead: that is what dgVoodoo 2 draws with."));
            return string.Join("\n\n", texts);
        }
    }
    public bool HasReplaced => Replaced.Length > 0;

    private static string[] Parts(string names) => names.Split('|', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>What of the choice goes behind a mod loader, so that both work.</summary>
    private List<string> BehindLoader => [.. Wrappers.NamesBehindLoader(Choice, Analysis).Concat(UseReal && !UseWinmm ? ["dsound.dll"] : []).Intersect(Parts(State.Loaders), StringComparer.OrdinalIgnoreCase)];
    public string Together => BehindLoader is { Count: > 0 } names ? Texts.F("A mod loader (Ultimate ASI Loader) is in the folder as {0}. It stays: WiReWrap puts its file behind it, so the mods go on working.", string.Join(", ", names)) : "";
    public bool HasTogether => Together.Length > 0;

    private bool _showWrappers;
    public bool ShowWrappers { get => _showWrappers; set => Set(ref _showWrappers, value); }

    public string ApplyText => IsInstalled ? Texts.T("Apply changes") : Texts.T("Set up");

    private void ResetChoice()
    {
        Choice = IsInstalled ? State.Engines : Analysis.Recommended;
        if ((Choice & ~(Engines.Sound | Engines.Marks)) != 0) ShowWrappers = true;
    }

    private async Task ApplyClickedAsync()
    {
        if (Choice.HasFlag(Engines.RealWinmm) && !State.Winmm && !_main.Ask(new(Texts.T("winmm.dll from reAL"),
                Texts.T("Microsoft Defender has reported the winmm.dll of reAL 3.2.2 as “Trojan:Win32/Wacatac.H!ml”. That is a judgement made by machine learning. For this version the file was rebuilt from its source code and is identical except for the time stamp; a review of that source code found nothing harmful, and VirusTotal found no threat in December 2026. So this is most likely a false alarm.\n\nOnly games that play their sound through waveOut or A3D need this file. WiReWrap changes nothing about your antivirus software: if it blocks the file, the file is not installed.\n\nDownload it anyway?"),
                Texts.T("Download"), Texts.T("Cancel")) { IsWarning = true })) return;
        var bits = Analysis.Bits;
        if (Choice.HasFlag(Engines.Xidi) && !VcRuntime.IsInstalled(bits))
        {
            if (!_main.Ask(new(Texts.T("Visual C++ runtime"),
                Texts.T("Xidi needs the Visual C++ runtime by Microsoft, which is missing on this computer.\n\nDownload it from Microsoft now? Microsoft’s own setup then opens, shows the terms and asks for administrator rights."),
                Texts.T("Download"), Texts.T("Cancel")) { IsDoDefault = true })) return;
            var runtime = _main.Updates.Runtime;
            if (!await Job.RunAsync(runtime.JobText, () => Job.FollowAsync(runtime.Job, runtime.FetchAsync([bits])), canCancel: true)) return;
        }
        await RunAsync(Choice, wanted: await Recommended.AskAsync(Choice));
    }

    /// <summary>Settings files beside the game that would not be there without WiReWrap.</summary>
    internal List<string> OwnFiles() =>
        [.. OptionFile.Kinds.Select(k => OptionFile.PathOf(k, Exe)).Where(f => _main.Settings.IsOwn(f) && File.Exists(f))];

    private async Task RunAsync(Engines engines, bool undo = false, IReadOnlyList<RecommendedSetting>? wanted = null)
    {
        if (Job.IsRunning) return;
        List<string> delete = engines == Engines.None ? OwnFiles() : [];
        if (delete.Count > 0 && !_main.Ask(new(Title,
                Texts.F("Also delete the settings that WiReWrap has made for this game?\n\n{0}\n\nIf you keep them, they apply again as soon as you set up the game anew.", string.Join("\n", delete.Select(f => "• " + Path.GetFileName(f)))),
                Texts.T("Delete"), Texts.T("Keep")))) delete = [];
        var ok = await Job.RunAsync(JobText(engines), () => ApplyCoreAsync(engines, delete, undo, wanted), canCancel: true);
        _main.Games.Update();
        if (ok) _main.Tell(DoneText(engines));
    }

    private string DoneText(Engines engines)
    {
        if (engines == Engines.None) return Texts.F("{0}: The original files are back in place.", Title);
        if ((engines & Engines.Sound) == 0) return Texts.F("{0} is set up ({1}).", Title, Status);
        return _eax is { IsOn: true }
            ? Texts.F("{0} is set up ({1}). EAX is turned on in {2}.", Title, Status, Path.GetFileName(_eax.File))
            : Texts.F("{0} is set up ({1}). EAX often still has to be turned on in the audio options of the game.", Title, Status);
    }

    internal string JobText(Engines engines) => engines == Engines.None ? Texts.F("Restoring {0} …", Title) : Texts.F("Setting up {0} …", Title);

    /// <summary>Brings the game's folder to the given state, after what is under way for this game.</summary>
    public Task ApplyAsync(Engines engines, bool delete = false) => Job.RunOrThrowAsync(JobText(engines), () => ApplyCoreAsync(engines, delete ? OwnFiles() : []), canCancel: true);

    /// <summary>Uses the components kept here and fetches what is missing.</summary>
    private async Task ApplyCoreAsync(Engines engines, IReadOnlyList<string>? delete = null, bool undo = false, IReadOnlyList<RecommendedSetting>? wanted = null)
    {
        delete ??= [];
        if (engines.HasFlag(Engines.Real)) await _main.EnsureAsync(ComponentKind.Real, Job);
        if (engines.HasFlag(Engines.OpenAlSoft)) await _main.EnsureAsync(ComponentKind.OpenAlSoft, Job);
        if (engines.HasFlag(Engines.RealWinmm)) await _main.EnsureWinmmAsync(Job.Stop);
        var (store, bits, exe, info, analysis, old) = (_main.Store, Analysis.Bits, Exe, _game.Info, Analysis, State.Engines);
        engines &= Engines.Sound | Wrappers.Possible(bits);
        var (sound, hadSound) = ((engines & Engines.Sound) != 0, (old & Engines.Sound) != 0);
        if (engines.HasFlag(Engines.Xidi)) VcRuntime.Check(bits);
        foreach (var kind in Wrappers.Needed(engines, analysis)) await _main.EnsureAsync(kind, Job);
        foreach (var extra in Wrappers.NeededExtras(engines, analysis))
        {
            var (progress, stop) = (Job.Reporter, Job.Stop);
            await Task.Run(() => store.EnsureExtraAsync(extra, progress, stop), stop);
        }
        Job.Stop.ThrowIfCancellationRequested();
        Job.CanCancel = false;
        var before = _main.Settings.EaxBefore.ToDictionary(e => e.Key, e => e.Value);
        (string File, Dictionary<string, string>? Before)? eax = null;
        var made = new List<string>();
        try
        {
            await _main.WriteAsync(() =>
            {
                var files = Wrappers.Settings(exe, old, engines, store, wanted ?? []);
                var isNew = files.Where(f => !File.Exists(f.Path)).ToHashSet();
                Elevation.Install(new InstallRequest(exe,
                    engines.HasFlag(Engines.Real) ? SourceFile.Of(store.RealDsound) : null,
                    engines.HasFlag(Engines.RealWinmm) ? SourceFile.Of(store.RealWinmm) : null,
                    engines.HasFlag(Engines.OpenAlSoft) ? SourceFile.Of(store.OpenAlSoft(bits)) : null)
                {
                    Wrappers = Wrappers.Files(engines, analysis, store),
                    Marks = engines & Engines.Marks,
                }, files.FirstOrDefault(), [.. delete.Select(f => Path.GetFileName(f))]);
                foreach (var f in files)
                {
                    if (f != files[0]) f.Save();
                    if (isNew.Contains(f)) made.Add(f.Path);
                }
                if (EaxSwitch.Find(exe, info) is not { } s) return;
                if (!sound)
                {
                    if (!before.TryGetValue(s.File, out var values)) return;
                    s.Restore(values);
                    eax = (s.File, null);
                }
                // (only when it is set up: later on the user may have turned EAX off on purpose)
                else if (!hadSound && !s.IsOn) eax = (s.File, s.Turn(true));
            });
            foreach (var f in delete) _main.Settings.SetOwn(f, false);
            if (undo || engines == Engines.None) _main.Settings.Before.Remove(exe);
            else if (engines != old) _main.Settings.Before[exe] = old;
            Failed = null;
        }
        finally
        {
            foreach (var f in made) _main.Settings.SetOwn(f, true);
            if (eax is { } e)
            {
                if (e.Before is null) _main.Settings.EaxBefore.Remove(e.File);
                else _main.Settings.EaxBefore[e.File] = e.Before;
            }
            _main.Settings.Save(_main.Paths);
            await RefreshAsync(resetChoice: true);
        }
    }

    public void RefreshTexts()
    {
        Logs = [];
        Raise("");
        Recommended.Refresh();
        _ = LookAsync();
    }

    /// <summary>Reads anew what is in the game's folder. What the user has ticked stays, unless something else is installed now.</summary>
    public async Task RefreshAsync(bool resetChoice = false)
    {
        var exe = Exe;
        var state = await Task.Run(() => Installer.GetState(exe));
        if (exe != Exe) return;
        resetChoice |= state != State;
        State = state;
        _canWrite = null;
        if (resetChoice)
        {
            Recommended.Drop();
            ResetChoice();
        }
        RaiseAll(nameof(Analysis), nameof(Reason), nameof(State), nameof(IsInstalled), nameof(Group), nameof(GroupOrder), nameof(BitsText), nameof(Status), nameof(Foreign), nameof(HasForeign), nameof(Folder), nameof(CanUseOpenAl), nameof(HasLastRun), nameof(Is32Bit), nameof(CanUseWrappers), nameof(CanUseLargeAddress), nameof(HasLargeAddress), nameof(CanUseOneCore), nameof(Seen),
            nameof(Replaced), nameof(HasReplaced), nameof(Together), nameof(HasTogether), nameof(HasDgVoodoo), nameof(HasXidi), nameof(HasDxWnd), nameof(HasDxWrapper));
        Recommended.Refresh();
        await LookAsync();
    }

    // ---------------------------------------------------------------- a game that ends right after its start

    private int _starts;
    private TimeSpan? _failed;
    /// <summary>How long the game ran at its last start, if that was suspiciously short.</summary>
    private TimeSpan? Failed
    {
        get => _failed;
        set
        {
            _failed = value;
            RaiseAll(nameof(HasFailed), nameof(FailedText), nameof(CanUndo));
            CommandManager.InvalidateRequerySuggested();
        }
    }
    public bool HasFailed => Failed is not null;
    public bool CanUndo => _main.Settings.Before.ContainsKey(Exe);
    public string FailedText => Failed is not { } t ? "" : Texts.N(Math.Max(1, (int)t.TotalSeconds), "The game ended {0} second after its start.", "The game ended {0} seconds after its start.") + " " + (CanUndo
        ? Texts.T("If you did not quit it yourself, the last change here may be the reason.")
        : Texts.T("If you did not quit it yourself, try it without what is set up here: “Remove” brings back the original files."));

    private async Task UndoAsync()
    {
        if (_main.Settings.Before.TryGetValue(Exe, out var before)) await RunAsync(before, undo: true);
    }

    private async Task WatchAsync(Process game, int start)
    {
        using (game)
        {
            var lasted = await StartWatch.EndedEarlyAsync(game, _game.Folder, StartWatch.Early, StartWatch.Grace);
            if (start == _starts && IsInstalled) Failed = lasted;
        }
    }

    public Task<string?> CreateReportAsync() => _main.CreateReportAsync(Job, new Report.Game(Title, Exe, Analysis));

    // ---------------------------------------------------------------- a folder in which DxWnd cannot work

    private bool? _canWrite;
    public bool IsLocked => UseDxWnd && _canWrite == false;

    private static readonly Lock Starting = new();

    private async Task StartGameAsync()
    {
        var (paths, exe, folder, engines, title) = (_main.Paths, Exe, Folder, State.Engines, Title);
        _started = DateTime.Now;
        var start = ++_starts;
        Failed = null;
        Process? game = null;
        if (!await Job.RunAsync(Texts.F("Starting {0} …", title), () => Task.Run(() =>
        {
            // (the shell hands this program's variables on to the game; other ways to start it cannot ask for administrator's rights)
            lock (Starting)
            {
                var variables = SoundLog.Variables(paths, exe, engines);
                try
                {
                    foreach (var (name, value) in variables) Environment.SetEnvironmentVariable(name, value);
                    game = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = folder });
                }
                catch (Win32Exception e) { throw new UserException(Texts.F("{0} could not be started: {1}", title, MainViewModel.ReasonOf(e)), e); }
                finally
                {
                    foreach (var name in variables.Keys) Environment.SetEnvironmentVariable(name, null);
                }
            }
        }))) _started = null;
        if (game is not null) _ = WatchAsync(game, start);
        await LookAsync();
    }
}
