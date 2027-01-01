using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

public enum GamePart { SetUp, Settings, Logs }

/// <summary>One line of the list that tells which games are shown.</summary>
public sealed class FilterChoice(GameFilter kind, Func<string> name) : ObservableObject
{
    public GameFilter Kind => kind;
    public int Count { get; private set; }
    public string Label => $"{name()} ({Count})";
    public void Refresh(int count)
    {
        Count = count;
        Raise(nameof(Label));
    }
}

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
    public ICommand RemoveFolder { get; }

    public GamesViewModel(MainViewModel main)
    {
        _main = main;
        Job = new Job(main);
        View = CollectionViewSource.GetDefaultView(Games);
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(GameViewModel.Group)));
        View.SortDescriptions.Add(new SortDescription(nameof(GameViewModel.GroupOrder), ListSortDirection.Ascending));
        View.SortDescriptions.Add(new SortDescription(nameof(GameViewModel.Title), ListSortDirection.Ascending));
        View.Filter = o => (Show.Kind == GameFilter.All || o == _keptInView || ((GameViewModel)o).IsShownFor(Show.Kind)) && (Filter.Length == 0 || ((GameViewModel)o).Title.Contains(Filter, StringComparison.CurrentCultureIgnoreCase));
        _show = Choices.FirstOrDefault(c => c.Kind == main.Settings.Show) ?? Choices[0];
        Scan = new Command(() => ScanAsync().Go(), () => Job.IsIdle);
        Add = new Command(() => AddGameAsync().Go(), () => Job.IsIdle);
        AddFolder = new Command(AddSearchFolder, () => Job.IsIdle);
        InstallAll = new Command(() => InstallAllAsync().Go(), () => Job.IsIdle && Pending.Any());
        RemoveAll = new Command(() => RemoveAllAsync().Go(), () => Job.IsIdle);
        RemoveFolder = new Command(p => RemoveFolderAsync((string)p!).Go(), () => Job.IsIdle);
        // (what comes of a start shows by itself; later on, the disk is left to the game until the user is back)
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => { if (Selected is { IsJustStarted: true }) LookAgain(isRepeat: true); };
        timer.Start();
    }

    /// <summary>A store may have updated or repaired the shown game while another window was in front.</summary>
    public void LookForUpdate()
    {
        if (Selected is { Job.IsIdle: true } g && !_main.IsWriting) g.RefreshAsync(isGlance: true).Go();
    }

    internal async void LookAgain(bool isRepeat = false)
    {
        if (_main.ShownPage != Page.Games || Selected is not { IsLooking: false } g || System.Windows.Application.Current.MainWindow is { WindowState: System.Windows.WindowState.Minimized }) return;
        try { await g.LookAsync(isRepeat); }
        // (nobody has asked for it, and there will be other occasions)
        catch (Exception e) { ErrorLog.Note(e, "Looking at " + g.Title); }
    }

    private string _filter = "";
    public string Filter
    {
        get => _filter;
        set
        {
            var last = Selected ?? _hidden;
            if (!Set(ref _filter, value)) return;
            Raise(nameof(HasFilter));
            RefreshView(last);
        }
    }
    public bool HasFilter => Filter.Length > 0;

    public IReadOnlyList<FilterChoice> Choices { get; } =
    [
        new(GameFilter.All, () => Texts.T("All games")),
        new(GameFilter.Eax, () => Texts.T("Games with EAX")),
        new(GameFilter.Sound, () => Texts.T("Sound wrappers suit")),
        new(GameFilter.Graphics, () => Texts.T("Graphics wrappers suit")),
        new(GameFilter.Other, () => Texts.T("Other wrappers suit")),
        new(GameFilter.SetUp, () => Texts.T("Already set up")),
    ];
    private FilterChoice _show;
    public FilterChoice Show
    {
        get => _show;
        set
        {
            var last = Selected ?? _hidden;
            if (value is null || !Set(ref _show, value)) return;
            _keptInView = null;
            foreach (var g in Games) g.RefreshCaption();
            RefreshView(last);
            _main.Settings.Show = value.Kind;
            _main.SaveSettings();
        }
    }

    private GameViewModel? _keptInView;
    /// <summary>A game that is being changed stays in the list until another kind is chosen, even if it is no longer of the kind shown.</summary>
    internal void KeepInView(GameViewModel game) => _keptInView = game;

    private void RefreshView(GameViewModel? last)
    {
        View.Refresh();
        // (the list drops a game that it no longer shows: it is chosen again as soon as it is back)
        if (last is not null && View.Contains(last)) (Selected, _hidden) = (last, null);
        else (Selected, _hidden) = (null, last);
        Raise(nameof(HasNoMatch));
    }
    /// <summary>The game that was selected before the filter hid it.</summary>
    private GameViewModel? _hidden;
    public bool HasNoMatch => Games.Count > 0 && View.IsEmpty;

    private GamePart _part;
    /// <summary>Which part of the selected game is shown. It stays the same from game to game.</summary>
    public GamePart Part { get => _part; set => Set(ref _part, value); }

    private GameViewModel? _selected;
    private bool _isSorting;
    public GameViewModel? Selected
    {
        get => _selected;
        set
        {
            if (value == _selected) return;
            // (the list lets go of the game for a moment while it is sorted anew)
            if (!_isSorting) Leaving?.Invoke();
            if (value is not null) _hidden = null;
            _selected = value;
            Raise();
            Raise(nameof(HasSelection));
            if (!_isSorting && value is not null) LookSoonAsync(value).Go();
        }
    }
    private long _chosenAt = long.MinValue / 2;

    /// <summary>Whoever passes through the list with an arrow key wants to see the last game and not have all of them read from the disk.</summary>
    private async Task LookSoonAsync(GameViewModel g)
    {
        var isPassing = Environment.TickCount64 - _chosenAt < 250;
        _chosenAt = Environment.TickCount64;
        if (isPassing) await Task.Delay(150);
        if (g == Selected) await g.LookAsync();
    }
    /// <summary>Before another game is shown: what is still being written belongs to the one shown now.</summary>
    public event Action? Leaving;
    public bool HasSelection => Selected is not null;

    public string Summary => Games.Count == 0 ? "" : Texts.N(Games.Count, "{0} game found, {1} set up", "{0} games found, {1} set up", Games.Count(g => g.IsInstalled));
    /// <summary>Whether anything is set up, in a game or for all of Windows.</summary>
    public bool CanRestoreAll => Games.Any(g => g.IsInstalled) || _main.Real.ForAllOfWindows.Count > 0;
    internal void RefreshRestoreAll() => Raise(nameof(CanRestoreAll));

    /// <summary>Folders of the user's own that are searched as well.</summary>
    public IReadOnlyList<string> Folders => [.. _main.Settings.ExtraFolders];
    public bool HasFolders => Folders.Count > 0;
    public string FoldersText => Texts.F("Own folders ({0})", Folders.Count);
    private void RefreshFolders() => RaiseAll(nameof(Folders), nameof(HasFolders), nameof(FoldersText));
    private bool _isEmpty;
    public bool IsEmpty { get => _isEmpty; private set => Set(ref _isEmpty, value); }

    /// <summary>Games that can be set up without asking anything: not those that would need winmm.dll.</summary>
    private IEnumerable<GameViewModel> Pending => Games.Where(g => !g.IsDecided && !g.IsUnlisted && g.Analysis.Supported && !g.Analysis.Recommended.HasFlag(Engines.RealWinmm));

    private Task _scan = Task.CompletedTask;

    /// <summary>Games that are still there keep their place, so the list can be used while this runs.</summary>
    public Task ScanAsync() => _scan = Job.RunAsync(Texts.T("Looking for games …"), async () =>
    {
        var s = _main.Settings;
        string[] extra = [.. s.ExtraFolders], manual = [.. s.ManualGames];
        var titles = new Dictionary<string, string>(s.ManualTitles, s.ManualTitles.Comparer);
        // (what belongs to one program alone)
        var own = s.Fixes.Select(f => f.Exe).Concat(s.Compatibility.Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var chosen = new Dictionary<string, string>(s.ChosenExe, s.ChosenExe.Comparer);
        var known = Games.ToList();
        var (progress, stop) = (Job.Reporter, Job.Stop);
        var failed = new ConcurrentQueue<string>();
        GameViewModel? Make(FoundGame g)
        {
            try { return new GameViewModel(_main, g, chosen.GetValueOrDefault(g.Folder)); }
            // (one game that cannot be examined must not end the search for all)
            catch (Exception e)
            {
                ErrorLog.Note(e, "Examining " + g.Exe);
                failed.Enqueue($"{g.Title}: {_main.TextOf(e)}");
                return null;
            }
        }
        // (four at once: each reads whole programs into memory, and the disk is the limit)
        const int AtOnce = 4;
        var chosenBefore = Selected?.Exe;
        var found = await Task.Run(() =>
        {
            var list = _scanner.Value.Scan(extra, progress, stop).ToList();
            foreach (var exe in manual.Where(File.Exists))
                if (list.Find(g => Covers(chosen.GetValueOrDefault(g.Folder) ?? g.Exe, g.Executables, exe)) is not { } same) list.Add(_scanner.Value.FromExe(exe, titles.GetValueOrDefault(exe)));
                // (what is set up for that program has to stay in view)
                else if (!chosen.TryAdd(same.Folder, exe) && !exe.Equals(chosen[same.Folder], StringComparison.OrdinalIgnoreCase) && HasOwn(exe, own)) list.Add(_scanner.Value.FromExe(exe, titles.GetValueOrDefault(exe)));
            list.AddRange(LeftBeside(list, chosen));
            return list.AsParallel().AsOrdered().WithDegreeOfParallelism(AtOnce).WithCancellation(stop)
                .Select(g => known.FirstOrDefault(k => k.IsFor(g)) ?? Make(g)).OfType<GameViewModel>().ToList();
        // (a drive that does not answer cannot be interrupted, but nobody has to wait for it)
        }, stop).WaitAsync(stop);
        Job.CanCancel = false;
        // (meanwhile a game may have been taken off the list, or added to it)
        bool IsNew(GameViewModel g) => g.IsManual && IsManual(g.Exe) && !manual.Contains(g.Exe, StringComparer.OrdinalIgnoreCase);
        found.RemoveAll(g => g.IsManual && !IsManual(g.Exe));
        foreach (var g in Games.Where(g => !found.Contains(g) && g.Job.IsIdle && !IsNew(g)).ToList()) Games.Remove(g);
        var kept = Games.ToList();
        foreach (var g in found.Where(g => !kept.Any(k => k.Exe.Equals(g.Exe, StringComparison.OrdinalIgnoreCase)))) Games.Add(g);
        using (var turns = new SemaphoreSlim(AtOnce))
            await Task.WhenAll(kept.Where(g => g.Job.IsIdle).Select(async g =>
            {
                await turns.WaitAsync();
                try { await g.RefreshAsync(); }
                finally { turns.Release(); }
            }));
        if (Selected is null || !Games.Contains(Selected)) Selected = View.Cast<GameViewModel>().FirstOrDefault(g => g.Exe.Equals(chosenBefore, StringComparison.OrdinalIgnoreCase)) ?? View.Cast<GameViewModel>().FirstOrDefault();
        Update();
        if (!failed.IsEmpty) _main.Tell(Texts.T("These games could not be examined:") + "\n" + string.Join("\n", failed), true);
    }, canCancel: true);

    /// <summary>
    /// Programs in other folders of the games found in which something is set up: the search may take another program for
    /// the game than it did before, and nobody could restore what is there.
    /// </summary>
    private static List<FoundGame> LeftBeside(List<FoundGame> list, Dictionary<string, string> chosen)
    {
        var shown = list.Select(g => Path.GetDirectoryName(chosen.GetValueOrDefault(g.Folder) ?? g.Exe)!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. from g in list
                   from exe in g.Executables
                   let dir = Path.GetDirectoryName(exe)!
                   where !shown.Contains(dir) && File.Exists(Path.Combine(dir, Installer.ManifestName)) && shown.Add(dir)
                   select g with { Folder = dir, Exe = exe, Executables = [exe] }];
    }

    /// <summary>Whether an entry stands for this program as well: it can be chosen there and lies in the same folder.</summary>
    private static bool Covers(string chosen, IReadOnlyList<string> executables, string exe) => exe.Equals(chosen, StringComparison.OrdinalIgnoreCase)
        || executables.Contains(exe, StringComparer.OrdinalIgnoreCase) && string.Equals(Path.GetDirectoryName(exe), Path.GetDirectoryName(chosen), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether something is set up for this very program, and not for all in its folder.</summary>
    private static bool HasOwn(string exe, IReadOnlySet<string> own) =>
        own.Contains(exe) || (Installer.GetState(exe).Engines & Engines.Marks) != 0;

    /// <summary>What is set up for a program gets an entry of its own when another one is chosen, or nobody could restore it.</summary>
    internal async Task KeepAsync(string exe, string title)
    {
        AddFound(exe, title);
        _main.SaveSettings();
        if (Games.Any(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase))) return;
        Games.Add(await Task.Run(() => new GameViewModel(_main, _scanner.Value.FromExe(exe, title), null)));
    }

    /// <summary>The other way round: an entry that was kept goes when its program is chosen in the game's own again.</summary>
    internal void DropDouble(GameViewModel game)
    {
        if (Games.FirstOrDefault(g => g != game && g.IsManual && g.Job.IsIdle && g.Exe.Equals(game.Exe, StringComparison.OrdinalIgnoreCase)) is not { } same) return;
        Games.Remove(same);
        // (or it would be back once another program is chosen, with nothing set up)
        RemoveManual(game.Exe);
        _main.SaveSettings();
    }

    /// <summary>Puts a game that a search has found on the list of those that stay without one.</summary>
    private void AddFound(string exe, string title)
    {
        if (IsManual(exe)) return;
        _main.Settings.ManualGames.Add(exe);
        _main.Settings.ManualTitles[exe] = title;
    }

    private void RemoveManual(string exe)
    {
        bool IsIt(string x) => x.Equals(exe, StringComparison.OrdinalIgnoreCase);
        _main.Settings.ManualGames.RemoveAll(IsIt);
        foreach (var x in _main.Settings.ManualTitles.Keys.Where(IsIt).ToList()) _main.Settings.ManualTitles.Remove(x);
    }

    private bool IsManual(string exe) => _main.Settings.ManualGames.Contains(exe, StringComparer.OrdinalIgnoreCase);

    /// <summary>After a game's state has changed.</summary>
    public void Update()
    {
        var selected = Selected;
        foreach (var g in Games) g.RefreshLabel();
        foreach (var c in Choices) c.Refresh(Games.Count(g => g.IsShownFor(c.Kind)));
        _isSorting = true;
        try
        {
            View.Refresh();
            Selected = selected;
        }
        finally { _isSorting = false; }
        IsEmpty = Games.Count == 0;
        Raise(nameof(HasNoMatch));
        Raise(nameof(Summary));
        RefreshRestoreAll();
        foreach (var p in _main.OptionPages) p.RefreshScopes();
        _main.RefreshSideBar();
        _main.Updates.Refresh();
    }

    public void RefreshTexts()
    {
        foreach (var g in Games) g.RefreshTexts();
        RefreshFolders();
        Update();
    }

    private async Task AddGameAsync()
    {
        var d = new OpenFileDialog { Title = Texts.T("Choose the program file of the game"), Filter = Texts.T("Programs|*.exe") };
        if (d.ShowDialog() == true) await AddAsync(d.FileName);
    }

    public async Task AddAsync(string exe)
    {
        var g = Games.FirstOrDefault(x => x.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)) ?? Games.FirstOrDefault(x => Covers(x.Exe, x.Executables, exe));
        if (g is null)
        {
            if (!await Job.RunAsync(Texts.F("Examining {0} …", Path.GetFileName(exe)), async () => g = await Task.Run(() => new GameViewModel(_main, _scanner.Value.FromExe(exe), null)))) return;
            Games.Add(g!);
            _main.Settings.ManualGames.Add(exe);
            _main.SaveSettings();
        }
        else if (g.Job.IsIdle) g.Exe = g.Executables.First(x => x.Equals(exe, StringComparison.OrdinalIgnoreCase));
        Select(g!);
        Update();
    }

    /// <summary>Takes away what hides it in the list.</summary>
    private void Select(GameViewModel g)
    {
        if (!View.Contains(g)) Filter = "";
        if (!View.Contains(g)) Show = Choices[0];
        Selected = g;
    }

    /// <summary>Starts a game for which there is a shortcut, as soon as it is found.</summary>
    public async Task PlayAsync(string exe)
    {
        GameViewModel? Find() => Games.FirstOrDefault(g => g.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase)) ?? Games.FirstOrDefault(g => g.Executables.Contains(exe, StringComparer.OrdinalIgnoreCase));
        if (Find() is null) await _scan;
        if (Find() is not { } game)
        {
            _main.Tell(Texts.F("{0} is not among the games found. Add the game again and make a new shortcut.", exe), true);
            return;
        }
        _main.PageIndex = (int)Page.Games;
        Select(game);
        // (it may still be looked at, or be set up)
        while (game.Job.IsRunning) await game.Job.Ended;
        game.Start.Execute(null);
    }

    private void AddSearchFolder()
    {
        var d = new OpenFolderDialog { Title = Texts.T("Choose a folder with games") };
        if (d.ShowDialog() == true) SearchFoldersAsync([d.FolderName]).Go();
    }

    private Task SearchFoldersAsync(IEnumerable<string> folders)
    {
        var known = _main.Settings.ExtraFolders;
        known.AddRange(folders.Except(known, StringComparer.OrdinalIgnoreCase).ToList());
        _main.SaveSettings();
        RefreshFolders();
        return ScanAsync();
    }

    /// <summary>The folder is not searched any more. Games that are set up there stay in the list, or nobody could restore them.</summary>
    private Task RemoveFolderAsync(string folder)
    {
        foreach (var g in Games.Where(g => g.IsInstalled && GameScanner.IsIn(g.Exe, folder))) AddFound(g.Exe, g.Title);
        _main.Settings.ExtraFolders.Remove(folder);
        _main.SaveSettings();
        RefreshFolders();
        return ScanAsync();
    }

    /// <summary>Takes programs, shortcuts to them and folders that were dragged into the window.</summary>
    public async Task DropAsync(IReadOnlyList<string> files)
    {
        if (Job.IsRunning) return;
        _main.PageIndex = (int)Page.Games;
        var (programs, folders, others) = await Task.Run(() =>
        {
            var targets = files.Select(f => Shortcut.TargetOf(f) is var (target, isOfStore) ? (File: f, Target: target ?? f, IsOfStore: isOfStore) : default).ToList();
            static bool IsProgram(string file) => File.Exists(file) && Path.GetExtension(file).Equals(".exe", StringComparison.OrdinalIgnoreCase);
            return (targets.Where(t => IsProgram(t.Target)).Select(t => (t.Target, t.IsOfStore)).ToList(),
                targets.Where(t => Directory.Exists(t.Target)).Select(t => t.Target).ToList(),
                targets.Where(t => !Directory.Exists(t.Target) && !IsProgram(t.Target)).Select(t => Path.GetFileName(t.File)).ToList());
        });
        if (others.Count > 0) _main.Tell(Texts.F("Neither a program nor a folder: {0}. Please drag the program file of the game, a shortcut to it or its folder here.", string.Join(", ", others)), true);
        foreach (var (exe, isOfStore) in programs)
            // (a store's shortcut means the game, whichever of its programs is chosen here)
            await AddAsync(isOfStore && Games.FirstOrDefault(g => g.Executables.Contains(exe, StringComparer.OrdinalIgnoreCase)) is { } g ? g.Exe : exe);
        if (folders.Count > 0) await SearchFoldersAsync(folders);
    }

    public async Task ForgetAsync(GameViewModel g)
    {
        if (g.IsInstalled)
        {
            if (_main.AskOrBack(new(g.Title,
                    Texts.T("This game is still set up. Bring back its original files and settings first?\n\nIf not, its folder stays as it is now, and “Restore all” no longer covers this game."),
                    Texts.T("Restore"), Texts.T("Leave as it is")) { IsDoDefault = true, Back = Texts.T("Cancel") }) is not { } restore) return;
            if (restore)
            {
                await g.RestoreAsync();
                if (g.IsInstalled) return;
            }
        }
        RemoveManual(g.Exe);
        _main.SaveSettings();
        Games.Remove(g);
        Selected = View.Cast<GameViewModel>().FirstOrDefault();
        _forgotten = Environment.TickCount64;
        Update();
        _main.Tell(Texts.F("{0} is off the list. Nothing was deleted.", g.Title));
    }

    private long _forgotten = long.MinValue / 2;
    /// <summary>Not at once after another one: the next game has the same button under the mouse.</summary>
    public bool CanForget => Environment.TickCount64 - _forgotten > 1000;

    private static string Titles(List<GameViewModel> games) => string.Join("\n", games.Take(15).Select(g => "• " + g.Label)) + (games.Count > 15 ? "\n…" : "");

    private async Task InstallAllAsync()
    {
        var games = Pending.ToList();
        if (!_main.Ask(new(Texts.T("Set up all"),
                Texts.F("Set up these games with the recommended settings ({0})?\n\n{1}\n\nExisting DLLs are backed up. Where a known settings file of a game has EAX turned off, it is turned on.", games.Count, Titles(games)),
                Texts.T("Set up"), Texts.T("Cancel")) { IsDoDefault = true })) return;
        await ApplyManyAsync(games.Select(g => (g, g.Analysis.Recommended)).ToList(), Job, n => Texts.N(n, "{0} game set up.", "{0} games set up."));
    }

    private async Task RemoveAllAsync()
    {
        var games = Games.Where(g => g.IsInstalled).ToList();
        var windows = _main.Real.ForAllOfWindows;
        var parts = new List<string>();
        if (games.Count > 0) parts.Add(Texts.F("Bring back the original files and settings in these games ({0})?\n\n{1}\n\nAfterwards no DLL of WiReWrap is left in their folders. Logs stay, and settings files as well if you keep them.", games.Count, Titles(games)));
        if (windows.Count > 0) parts.Add(Texts.T("This is turned off again for all of Windows:") + "\n\n" + string.Join("\n", windows.Select(w => "• " + w)));
        if (!_main.Ask(new(Texts.T("Restore all"), string.Join("\n\n", parts), Texts.T("Restore all"), Texts.T("Cancel")))) return;
        var own = games.Sum(g => g.OwnFiles().Count);
        var delete = own > 0 && _main.Ask(new(Texts.T("Restore all"),
                Texts.N(own, "Also delete the {0} settings file that WiReWrap has made for these games?", "Also delete the {0} settings files that WiReWrap has made for these games?"),
                Texts.T("Delete"), Texts.T("Keep")));
        var isDone = windows.Count == 0 || await Job.RunAsync(Texts.T("Adjusting Windows …"), _main.Real.RestoreSystemAsync);
        if (games.Count > 0) await ApplyManyAsync(games.Select(g => (g, Engines.None)).ToList(), Job, n => Texts.N(n, "{0} game: the original files are back in place.", "{0} games: the original files are back in place."), delete);
        else if (isDone) _main.Tell(Texts.T("What was set for all of Windows is turned off again."));
    }

    /// <summary>Several games one after the other: one that fails does not stop the rest.</summary>
    /// <param name="delete">Also deletes the settings files WiReWrap has made for them.</param>
    public async Task ApplyManyAsync(IReadOnlyList<(GameViewModel Game, Engines Engines)> games, Job job, Func<int, string> done, bool delete = false)
    {
        var end = new TaskCompletionSource();
        _many.Add((job, end.Task));
        try { await GoThroughAsync(games, job, done, delete); }
        finally
        {
            _many.RemoveAll(m => m.End == end.Task);
            end.SetResult();
        }
    }

    private readonly List<(Job Job, Task End)> _many = [];
    /// <summary>Whether several games are being changed one after the other.</summary>
    public bool IsChangingMany => _many.Count > 0;
    public Task ManyEnded => Task.WhenAll(_many.Select(m => m.End));
    /// <summary>The game that is being changed is finished, the others stay as they are.</summary>
    public Task StopManyAsync()
    {
        foreach (var (job, _) in _many) job.Cancel();
        return ManyEnded;
    }

    private async Task GoThroughAsync(IReadOnlyList<(GameViewModel Game, Engines Engines)> games, Job job, Func<int, string> done, bool delete)
    {
        var failed = new List<string>();
        var ok = 0;
        var wanted = games.Select(g => g.Game.State.Wanted).ToList();
        var hadReal = games.Where(g => g.Game.State.Engines.HasFlag(Engines.Real)).Select(g => g.Game).ToList();
        if (!await job.RunAsync(Texts.T("Setting up games …"), async () =>
        {
            for (var i = 0; i < games.Count && !job.Stop.IsCancellationRequested; i++)
            {
                var (g, engines) = games[i];
                job.Text = g.JobText(engines) + $" ({i + 1}/{games.Count})";
                job.Progress = (double)i / games.Count;
                while (g.Job.IsRunning) await g.Job.Ended;
                // (the user has decided otherwise for it meanwhile)
                if (engines != Engines.None && g.State.Wanted != wanted[i]) continue;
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
                    failed.Add($"{g.Title}: {(Job.IsUsersWish(e) ? e.Message : _main.TextOf(e))}");
                }
            }
        }, canCancel: true)) return;
        Update();
        // (one game alone is asked about this at once)
        var lacking = games.Select(g => g.Game).Where(g => g.CanTurnReDmOn && !hadReal.Contains(g)).ToList();
        var hint = lacking.Count > 0 ? "\n" + Texts.F("In these games reAL most likely has no effect until you choose “Turn on reDM” there: {0}.", string.Join(", ", lacking.Select(g => g.Label))) : "";
        if (failed.Count > 0) _main.Tell(Texts.F("Done: {0}. Failed: {1}.", ok, failed.Count) + "\n" + string.Join("\n", failed) + hint, true);
        else _main.Tell(done(ok) + hint);
    }
}
