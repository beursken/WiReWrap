using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>One line on the last run of a game.</summary>
public sealed record CheckLine(string Text, bool IsGood = false, bool IsWarning = false)
{
    public override string ToString() => Text;
}

/// <summary>A log in the list of a game.</summary>
public sealed class LogLine(GameLog log) : ObservableObject
{
    public GameLog Log
    {
        get => log;
        internal set { if (Set(ref log, value)) Raise(nameof(Details)); }
    }
    public string Name => Path.GetFileName(Log.File);
    public override string ToString() => Name;
    public string Details => $"{(Log.IsMusic ? Texts.T("reAL, music") : Log.Source is { } s ? ComponentStore.NameOf(s) : Texts.T("by the game itself"))} · {Math.Max(1, Log.Size / 1024):n0} KB · {Log.When:g}";
}

/// <summary>A wrapper of a game, and what is set for it otherwise than usual.</summary>
public sealed record WrapperLine(string Name, string Changes, ICommand Edit)
{
    public override string ToString() => Name;
}

/// <summary>Something by others for a game, with its address.</summary>
public sealed record LinkLine(string Text, ICommand Open)
{
    public override string ToString() => Text;
}

/// <summary>A game: what it is, how it is started and what its files and logs say. What is set up for it is in GameViewModel.SetUp.cs.</summary>
public sealed partial class GameViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly FoundGame _game;

    public GameViewModel(MainViewModel main, FoundGame game, string? chosen)
    {
        _main = main;
        _game = game;
        _exe = chosen is not null && game.Executables.Contains(chosen, StringComparer.OrdinalIgnoreCase) ? chosen : game.Exe;
        Analysis = GameAnalyzer.Analyze(_exe, game.Info);
        _likeliest = _exe == game.Exe ? Analysis : GameAnalyzer.Analyze(game.Exe, game.Info);
        State = Installer.GetState(_exe);
        Fixes = new FixesViewModel(main, this, game.Info);
        Intros = new IntrosViewModel(main, this, game);
        Compatibility = new CompatibilityViewModel(main, this);
        Parts = new PartsViewModel(main, this);
        Problems = new ProblemViewModel(main, this);
        (_choice, _showWrappers) = (Usual, NeedsWrappers(Usual));
        Job = new Job(main);
        Recommended = new RecommendationViewModel(main, this, game.Info);
        Apply = new Command(() => ApplyClickedAsync().Go(), () => Job.IsIdle && HasChanges && !HasLimitError);
        Remove = new Command(() => RestoreAsync().Go(), () => Job.IsIdle);
        Repair = new Command(() => RunAsync(State.Wanted, FixPlan.None).Go(), () => Job.IsIdle && HasLost);
        TurnReDmOn = new Command(() => TurnReDmOnAsync().Go(), () => Job.IsIdle);
        Undo = new Command(() => UndoAsync().Go(), () => Job.IsIdle && CanUndo);
        TryWithout = new Command(LeaveOutCulprit);
        MakeReport = new Command(async () => { if (await CreateReportAsync() is { } file) main.Open(file); }, () => Job.IsIdle);
        Start = new Command(() => StartGameAsync().Go(), () => Job.IsIdle && !_isStarting);
        OpenSavesBackup = new Command(() => main.Open(SavesBackup));
        OpenFolder = new Command(() => main.Open(Path.GetDirectoryName(Exe)!));
        MakeShortcut = new Command(() => MakeShortcutAsync().Go(), () => Job.IsIdle);
        OpenWiki = new Command(() => main.Open("https://www.pcgamingwiki.com/w/index.php?search=" + Uri.EscapeDataString(Title)));
        _editWrapper = OptionFile.Kinds.ToDictionary(k => k, k => (ICommand)new Command(() => main.ShowOptions(k, this)));
        Forget = new Command(() => main.Games.ForgetAsync(this).Go(), () => Job.IsIdle && main.Games.CanForget);
        ShowLog = new Command(p => ShowLogAsync(((LogLine)p!).Log.File == ShownLog ? null : ((LogLine)p).Log.File).Go());
        OpenLog = new Command(() => main.Open(ShownLog!), () => ShownLog is not null);
        DeleteLog = new Command(p => DeleteLogsAsync([((LogLine)p!).Log]).Go(), () => Job.IsIdle);
        DeleteLogs = new Command(() => DeleteLogsAsync([.. Logs.Select(l => l.Log).Where(l => l.Source is not null)]).Go(), () => Job.IsIdle);
    }

    // ---------------------------------------------------------------- EAX in the game's own settings

    private EaxSwitch? _eax;
    public bool HasEaxSwitch => _eax is not null;
    public string EaxSwitchText => _eax is null ? "" : Texts.F("EAX in {0}", Path.GetFileName(_eax.File));
    public string EaxFile => _eax?.File ?? "";

    public bool EaxOn
    {
        get => _eax?.IsOn ?? false;
        set => TurnEaxAsync(value).Go();
    }

    private async Task TurnEaxAsync(bool on)
    {
        if (_eax is not { } eax) return;
        var ok = await Job.RunAsync(Texts.T("Saving …"), () => _main.WriteAsync(() => eax.Turn(on)));
        if (ok)
        {
            // (the user has decided: nothing to put back later)
            if (_main.Settings.EaxBefore.Remove(eax.File)) _main.SaveSettings();
            _main.Tell(on ? Texts.F("EAX is turned on in {0}.", eax.File) : Texts.F("EAX is turned off in {0}.", eax.File));
        }
        await LookAsync();
        Raise(nameof(EaxOn));
    }

    // ---------------------------------------------------------------- what the game's files say: EAX switch and last run

    internal DateTime? _started;
    /// <summary>Whether it was started from here less than a minute ago. By then its sound is mostly open, or there is no log to wait for.</summary>
    internal bool IsJustStarted => DateTime.Now - _started < TimeSpan.FromMinutes(1);
    private int _look, _looking;
    public bool IsLooking => _looking > 0;
    private IReadOnlyList<CheckLine> _checks = [];
    public IReadOnlyList<CheckLine> Checks { get => _checks; private set { if (!_checks.SequenceEqual(value) && Set(ref _checks, value)) RaiseAll(nameof(HasLastRun), nameof(HasNoLogs)); } }

    /// <summary>Reads them again, and the logs. Where this is called again before it is done, the last call counts.</summary>
    /// <param name="isRepeat">While the game is starting: only what a start changes, and not what the whole folder is read for.</param>
    public async Task LookAsync(bool isRepeat = false, bool isGlance = false)
    {
        var id = ++_look;
        var real = _main.Store.InstalledVersion(ComponentKind.Real);
        var (exe, folder, info, engines, started, paths, probe, wasInstalling) = (Exe, _game.Folder, _game.Info, State.Engines, _started, _main.Paths, UseDxWnd && _canWrite is null, IsInstalling);
        _looking++;
        try
        {
            var fixes = Fixes.LookAsync();
            var (eax, checks, canWrite, logs, wrappers, limits, lacksReDm, isAdmin, loses, store, complete, crash, culprit) = await Task.Run(() =>
            {
                var installing = GameScanner.InstallingStore(exe);
                var lines = new List<CheckLine>();
                var isAdminGame = engines.HasFlag(Engines.Real) && Gothic.OpensMusicFirst(exe) && AdminStart.IsUsual(exe);
                var lacks = engines.HasFlag(Engines.Real) && NeedsReDm(exe, isAdminGame);
                var log = engines.HasFlag(Engines.Real) ? SoundLog.RealFile(paths, exe) : null;
                if (engines.HasFlag(Engines.Real)) lines.Add(Describe(ComponentKind.Real, log, started, "reAL", () =>
                    lacks ? WhyNoLog.MusicFirst : SoundLog.HasRealLog(paths, exe) ? WhyNoLog.Unknown : WhyNotPassedOn(exe)));
                if (engines.HasFlag(Engines.Real) && HasReDm(exe) && SoundLog.LacksInstruments(paths, exe)) lines.Add(new CheckLine(Texts.T("reDM: reAL could not load some instruments, so they are missing in the music."), IsWarning: true));
                // (DSOAL plays through an OpenAL Soft of its own, and the log does not say which of the two has written it)
                var openAl = new[] { ComponentKind.Dsoal, ComponentKind.OpenAlSoft }.Where(k => engines.HasFlag(k == ComponentKind.Dsoal ? Engines.Dsoal : Engines.OpenAlSoft)).Select(ComponentStore.NameOf).ToList();
                if (openAl.Count > 0) lines.Add(Describe(ComponentKind.OpenAlSoft, SoundLog.AlsoftFile(paths, exe), started, string.Join(" / ", openAl), () =>
                    engines.HasFlag(Engines.Dsoal) && Gothic.OpensMusicFirst(exe) ? WhyNoLog.MusicFirst : WhyNotPassedOn(exe)));
                var written = GameLogs.Find(paths, exe);
                lines.AddRange(WrapperCheck.All(exe, engines, written).Select(w => Describe(w.Kind, w.Check, started)).OfType<CheckLine>());
                var last = CrashSince(exe, started) is { } since ? _main.CrashIn(folder, since) : null;
                var engine = last is null ? Engines.None : Installer.EngineOf(exe, last.Module) & engines;
                if (last is not null) lines.Add(new CheckLine(Describe(last, engine), IsWarning: true));
                return (EaxSwitch.Find(exe, info), lines, probe ? Installer.CanWrite(Path.GetDirectoryName(exe)!) : (bool?)null,
                    written.OrderBy(l => l.Source is null).ThenByDescending(l => l.When).ToList(),
                    OptionFile.Kinds.Where(k => (engines & Wrappers.EnginesOf(k)) != 0).Select(k => new WrapperLine(ComponentStore.NameOf(k), ChangesOf(k, exe), _editWrapper[k])).ToList(),
                    LimitsOf(exe),
                    lacks && !SoundLog.ShowsRealAlone(log, started), isAdminGame, lacks && !isAdminGame && Gothic.LosesInstruments(exe, real),
                    installing, wasInstalling && installing is null ? GameAnalyzer.Analyze(exe, info) : null, last, engine);
            });
            await Compatibility.LookAsync();
            var show = await fixes;
            if (id != _look) return;
            show();
            if (store != _installingStore)
            {
                _installingStore = store;
                RaiseAll(nameof(IsInstalling), nameof(InstallingText));
            }
            // (only now can be told what the game uses)
            if (complete is not null && complete != Analysis)
            {
                var untouched = !HasChanges;
                Analysis = complete;
                if (untouched) ResetChoice();
                Raise("");
                _main.Games.Update();
            }
            if (canWrite is not null)
            {
                _canWrite = canWrite;
                Raise(nameof(IsLocked));
            }
            var changed = eax?.File != _eax?.File || eax?.IsOn != _eax?.IsOn;
            _eax = eax;
            if (changed) RaiseAll(nameof(HasEaxSwitch), nameof(EaxSwitchText), nameof(EaxFile), nameof(EaxOn));
            if (isAdmin != _isAdminGame || loses != _losesInstruments)
            {
                (_isAdminGame, _losesInstruments) = (isAdmin, loses);
                RaiseAll(nameof(CanTurnReDmOn), nameof(LacksReDmText));
            }
            (Checks, LacksReDm) = (checks, lacksReDm);
            if (crash != _crash || culprit != _culprit)
            {
                (_crash, _culprit) = (crash, culprit);
                RaiseFailure();
            }
            if (!wrappers.SequenceEqual(WrapperLines))
            {
                WrapperLines = wrappers;
                RaiseAll(nameof(WrapperLines), nameof(HasNoWrappers));
            }
            if (!limits.SequenceEqual(_limits))
            {
                _limits = limits;
                RefreshLimit();
                Problems.Refresh();
            }
            await Recommended.LookAsync();
            if (!isRepeat) await Intros.LookAsync(isGlance);
            if (id != _look) return;
            if (!logs.SequenceEqual(Logs.Select(l => l.Log)))
            {
                var shown = logs.Find(l => l.File == ShownLog);
                var isOld = shown is null || !Logs.Any(l => l.Log == shown);
                // (lines made anew would lose the keyboard focus, and a log grows while the game runs)
                if (logs.Select(l => l.File).SequenceEqual(Logs.Select(l => l.Log.File)))
                    foreach (var (line, log) in Logs.Zip(logs)) line.Log = log;
                else
                {
                    Logs = [.. logs.Select(l => new LogLine(l))];
                    RaiseAll(nameof(Logs), nameof(HasLogs), nameof(HasNoLogs), nameof(LogsText), nameof(HasOwnLogs));
                }
                if (isOld) await ShowLogAsync(shown?.File);
            }
            await LookForAntiCheatAsync(exe);
            if (!isRepeat) await Parts.LookAsync();
        }
        finally { _looking--; }
    }

    // ---------------------------------------------------------------- the options of its wrappers

    private const int ShownChanges = 4;
    private readonly IReadOnlyDictionary<ComponentKind, ICommand> _editWrapper;
    public IReadOnlyList<WrapperLine> WrapperLines { get; private set; } = [];
    public bool HasNoWrappers => WrapperLines.Count == 0;

    private static string ChangesOf(ComponentKind kind, string exe)
    {
        OptionFile file;
        try { file = OptionFile.ForGame(kind, exe); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Texts.T("The settings cannot be read at the moment."); }
        var changes = OptionFile.OptionsOf(kind).Select(o => (Option: o, Value: file.Get(o))).Where(c => c.Value is not null && (OptionFile.HasGlobal(kind) || !c.Option.Same(c.Value, c.Option.Default))).Select(c => $"{Texts.T(c.Option.Title)}: {Short(c.Option, c.Value!)}").ToList();
        if (changes.Count == 0) return OptionFile.HasGlobal(kind) ? Texts.T("As for all games") : Texts.T("Nothing changed");
        var rest = changes.Count - ShownChanges;
        return string.Join(" · ", changes.Take(ShownChanges)) + (rest > 0 ? " · " + Texts.F("{0} more", rest) : "");
    }

    private static string Short(Option option, string value) => option.LabelOf(value) switch
    {
        "" => Texts.T("empty"),
        var l when option.Type is OptionType.File or OptionType.Folder && Path.IsPathRooted(l) => Path.GetFileName(Path.TrimEndingDirectorySeparator(l)),
        var l => l,
    };

    // ---------------------------------------------------------------- its logs

    private const int ShownLines = 300;
    public IReadOnlyList<LogLine> Logs { get; private set; } = [];
    public bool HasLogs => Logs.Count > 0;
    /// <summary>Whether there are logs of what was set up here: only those go all at once.</summary>
    public bool HasOwnLogs => Logs.Count(l => l.Log.Source is not null) > 1;
    public string LogsText => HasLogs ? Texts.F("Logs ({0})", Logs.Count) : Texts.T("Logs");
    public bool HasNoLogs => !HasLogs && !HasLastRun;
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
        {
            // (its log is not missing: it was thrown away)
            _started = null;
            _main.Tell(Texts.N(logs.Count, "{0} log is in the recycle bin.", "{0} logs are in the recycle bin."));
        }
        await LookAsync();
    }

    private (string File, SoundCheck? Check)? _read;

    private SoundCheck? ReadLog(ComponentKind kind, string? file)
    {
        // (a log that nobody writes any more need not be read again)
        if (file is null) return null;
        if (_read is { } r && r.File == file && r.Check is { } c && c.When == File.GetLastWriteTime(file) && DateTime.Now - c.When > TimeSpan.FromMinutes(1)) return c;
        var check = SoundLog.Read(kind, file);
        _read = (file, check);
        return check;
    }

    private enum WhyNoLog { Unknown, MusicFirst, Admin, Store }

    /// <summary>Why a game does not learn that it shall write a log.</summary>
    private static WhyNoLog WhyNotPassedOn(string exe) => GameScanner.StoreStart(exe) is not null ? WhyNoLog.Store : AdminStart.IsNeeded(exe) ? WhyNoLog.Admin : WhyNoLog.Unknown;

    private CheckLine Describe(ComponentKind kind, string? file, DateTime? started, string name, Func<WhyNoLog> why)
    {
        var c = ReadLog(kind, file);
        if (started is { } start && (c is null || c.When < start))
            return DateTime.Now - start < TimeSpan.FromSeconds(30)
                ? new CheckLine(Texts.F("{0}: waiting for the game to open its sound …", name))
                : why() switch
                {
                    WhyNoLog.MusicFirst => new CheckLine(Texts.F("{0} was most likely not loaded: this game opens DirectMusic first, and Windows then loads its own DirectSound. It helps to use reAL with reDM.", name), IsWarning: true),
                    WhyNoLog.Admin => new CheckLine(Texts.F("{0}: no log since the start. Windows starts this game with administrator rights and then does not pass on the request for a log. The sound may work all the same.", name)),
                    WhyNoLog.Store => new CheckLine(Texts.F("{0}: no log since the start. {1} starts this game and does not pass on the request for a log. The sound may work all the same.", name, GameScanner.StoreStart(Exe)?.Store)),
                    _ => new CheckLine(Texts.F("{0}: no log since the start. Either it was not loaded, or a launcher has started the game anew.", name), IsWarning: true),
                };
        return c is null ? new CheckLine(Texts.F("{0}: not checked yet. Start the game from here, play a moment and look here again.", name))
            : new CheckLine(c.State switch
            {
                SoundState.Eax when c.Eax > 0 => Texts.F("{0}: the game has used EAX {1} ({2:g}).", name, c.Eax, c.When),
                SoundState.Eax => Texts.F("{0}: the game has used EAX ({1:g}).", name, c.When),
                SoundState.A3d => Texts.F("{0}: the game has used A3D ({1:g}).", name, c.When),
                // (the note says why, or what to do for it)
                SoundState.Plain when _game.Info?.Note?.Contains("EAX") == true => Texts.F("{0} played the sound, but the game has not used EAX ({1:g}). See the note under “Set up”.", name, c.When),
                SoundState.Plain => Texts.F("{0} played the sound, but the game has not used EAX ({1:g}). Is EAX turned on in its audio options?", name, c.When),
                SoundState.DeviceFailed => Texts.F("{0} could not open the sound device ({1:g}).", name, c.When),
                _ => Texts.F("{0} was loaded, but the game has not opened any sound ({1:g}).", name, c.When),
            }, c.IsGood, !c.IsGood);
    }

    /// <summary>From when on a crash says something about the game as it is set up now: since its start here, or else since the last change, but no longer than a week ago.</summary>
    private static DateTime? CrashSince(string exe, DateTime? started)
    {
        if (started is not null) return started;
        var noted = Path.Combine(Path.GetDirectoryName(exe)!, Installer.ManifestName);
        if (!File.Exists(noted)) return null;
        var (changed, weekAgo) = (File.GetLastWriteTime(noted), DateTime.Now.AddDays(-7));
        return changed > weekAgo ? changed : weekAgo;
    }

    private static string Describe(Crash crash, Engines culprit) =>
        culprit != Engines.None ? Texts.F("The game crashed in {0}, which belongs to {1} ({2:g}).", crash.Name, NameOf(culprit), crash.When)
        : crash.IsInDriver ? Texts.F("The game crashed in {0}, a part of a driver ({1:g}). Mostly that is the one of the graphics card: a newer one may help, or another wrapper for graphics.", crash.Name, crash.When)
        : crash.IsInProgram ? Texts.F("The game crashed in its own program ({0:g}). The reason cannot be told from that.", crash.When)
        : Texts.F("The game crashed in {0} ({1:g}).", crash.Name, crash.When);

    private static string NameOf(Engines engine) => Wrappers.KindOf(engine) is { } kind ? ComponentStore.NameOf(kind) : "D3DRM";

    /// <summary>The same for a wrapper that is not about sound. Null where there is nothing to say.</summary>
    private static CheckLine? Describe(ComponentKind kind, WrapperCheck? check, DateTime? started)
    {
        var name = ComponentStore.NameOf(kind);
        if (started is { } start && (check is null || check.When < start))
            return (WrapperCheck.AlwaysLogged & Wrappers.EnginesOf(kind)) == 0 ? null
                : DateTime.Now - start < TimeSpan.FromSeconds(30) ? new CheckLine(Texts.F("{0}: waiting for the game …", name))
                : new CheckLine(Texts.F("{0}: no log since the start. Either it was not loaded, or a launcher has started the game anew.", name));
        return check is null ? new CheckLine(Texts.F("{0}: not checked yet. Start the game from here, play a moment and look here again.", name))
            : check.LacksVulkan ? new CheckLine(Texts.F("{0} has found no graphics card with the Vulkan version that it needs ({1:g}). A newer graphics driver may help, or else dgVoodoo 2 instead.", name, check.When), IsWarning: true)
            : new CheckLine(Texts.F("{0} was loaded ({1:g}).", name, check.When), IsGood: true);
    }

    public Job Job { get; }
    public ICommand Apply { get; }
    public ICommand Remove { get; }
    public ICommand Start { get; }
    public ICommand Undo { get; }
    public ICommand Repair { get; }
    public ICommand MakeReport { get; }
    public ICommand OpenFolder { get; }
    public ICommand MakeShortcut { get; }
    public ICommand OpenSavesBackup { get; }
    /// <summary>What others have made for this game, without the extension that is already there and the renderer that can be ticked above.</summary>
    private IEnumerable<GameLink> Others => (GameExtras.For(_game.Info)?.Links ?? []).Where(l => (l.Kind != LinkKind.Extension || !Gothic.HasUnion(Folder)) && (l.Url != UnrealEngine.OpenGlDrvPage || UnrealEngine.OpenGlDrvFor(Analysis.UnrealPackage) is null));
    public IReadOnlyList<LinkLine> Links => [.. Others.Select(l => new LinkLine(l.Kind switch
    {
        LinkKind.Widescreen => Texts.F("Widescreen fix: {0}", l.Name),
        LinkKind.Engine => Texts.F("New engine: {0}", l.Name),
        LinkKind.Extension => Texts.F("Extension: {0}", l.Name),
        LinkKind.NormalMaps => Texts.F("Normal maps for {0}", l.Name),
        LinkKind.Renderer => Texts.F("Alternative renderer: {0}", l.Name),
        LinkKind.ModManager => Texts.F("Mod manager: {0}", l.Name),
        _ => Texts.F("Fan patch: {0}", l.Name),
    }, new Command(() => _main.Open(l.Url))))];
    public bool HasLinks => Others.Any();
    public bool HasRenderers => Others.Any(l => l.Kind == LinkKind.Renderer);
    public ICommand OpenWiki { get; }
    public ICommand Forget { get; }

    public string Title => _game.Title;
    /// <summary>The title, and which one it is where several entries bear it.</summary>
    public string Label
    {
        get
        {
            var others = _main.Games.Games.Where(g => g != this && g.Title == Title).ToList();
            var name = Path.GetFileName(Exe);
            return others.Count == 0 ? Title : $"{Title} ({(others.Any(g => Path.GetFileName(g.Exe).Equals(name, StringComparison.OrdinalIgnoreCase)) ? Exe : name)})";
        }
    }
    internal void RefreshLabel() => Raise(nameof(Label));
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
    /// <summary>The same for the likeliest program. Where the game stands in the list does not depend on which one is chosen.</summary>
    private readonly GameAnalysis _likeliest;
    /// <summary>What speaks for this choice, beyond what was recognised.</summary>
    public string Reason => Texts.T(Analysis.Reason);
    public bool HasReason => Reason.Length > 0;
    public InstallState State { get; private set; }
    public bool IsInstalled => State.Wanted != Engines.None || Fixes.Applied.Count > 0 || Intros.Skipped.Count > 0 || Compatibility.IsChanged;
    internal void RefreshInstalled()
    {
        Raise("");
        _main.Games.Update();
    }
    /// <summary>Whether there is something to pass on.</summary>
    public bool CanShare => State.Wanted != Engines.None || Fixes.Applied.Count > 0 || Fixes.HasOwn;
    public bool HasSpecialK => State.Engines.HasFlag(Engines.SpecialK);
    public bool HasXLiveLessNess => State.Engines.HasFlag(Engines.XLiveLessNess);
    /// <summary>Whether XLiveLessNess is a matter for this game at all.</summary>
    public bool IsLive => Is32Bit && Analysis.Live || ((Choice | State.Wanted) & Engines.XLiveLessNess) != 0;
    /// <summary>The copies made before Games for Windows LIVE was replaced.</summary>
    private string SavesBackup => LiveGames.BackupsOf(Title, _main.Paths);
    public bool HasSavesBackup => Directory.Exists(SavesBackup);
    /// <summary>What replaces the sound leaves a log to look into; the wrappers do not.</summary>
    public bool HasLastRun => (State.Engines & (Engines.Sound | WrapperCheck.AlwaysLogged)) != 0 || Checks.Count > 0;
    /// <summary>A store has installed it, and it is in no list: nothing is set up there unasked.</summary>
    internal bool IsUnlisted => _game.Info is null && !IsManual;
    public string Group => IsInstalled ? Texts.T("Already set up") : IsUnlisted ? Texts.T("Other installed games") : IsUsable ? Texts.T("Found") : Texts.T("Not suitable");
    public int GroupOrder => IsInstalled ? 0 : IsUnlisted ? 3 : IsUsable ? 1 : 2;
    private bool IsUsable => Analysis.Supported || _likeliest.Supported;
    internal bool IsShownFor(GameFilter kind) => kind == GameFilter.SetUp ? IsInstalled : new[] { Analysis, _likeliest }.Any(a => Suitability.IsFor(kind, a, _game.Info, Recommended.Advised));
    /// <summary>What stands below the name in the list: which wrappers are meant, where it is limited to games that some suit.</summary>
    public string Caption => FittingFor(_main.Games.Show.Kind) is { Length: > 0 } names ? Texts.F("Suitable: {0}", names) : Status;
    internal void RefreshCaption() => Raise(nameof(Caption));
    private string FittingFor(GameFilter kind) => string.Join(", ", RecommendationViewModel.NamesOf(Suitability.Fitting(kind, Analysis, Recommended.Advised)));
    /// <summary>The same for the page of the game, whatever the list is limited to.</summary>
    public string Fitting => string.Join("\n", new[]
    {
        FittingFor(GameFilter.Graphics) is { Length: > 0 } drawing ? Texts.F("Suitable for graphics: {0}", drawing) : null,
        FittingFor(GameFilter.Other) is { Length: > 0 } others ? Texts.F("Other suitable wrappers: {0}", others) : null,
    }.OfType<string>());
    public bool HasFitting => Fitting.Length > 0;
    public string BitsText => Analysis.Bits switch { Bits.X86 => Texts.T("32-bit"), Bits.X64 => Texts.T("64-bit"), _ => Texts.T("unknown") };

    public string Status
    {
        get
        {
            var parts = new List<string>();
            if (State.RealVersion is { } r) parts.Add(State.Winmm ? Texts.F("{0} with winmm", RealName(r)) : RealName(r));
            if (State.DsoalVersion is { } o) parts.Add($"DSOAL {o}");
            if (State.OpenAlSoftVersion is { } a) parts.Add($"OpenAL Soft {a}");
            if (State.DgVoodooVersion is { } d) parts.Add($"dgVoodoo {d}");
            if (State.DInputTo8Version is not null) parts.Add("dinputto8");
            if (State.XidiVersion is { } x) parts.Add($"Xidi {x}");
            if (State.DxWndVersion is { } w) parts.Add($"DxWnd {w}");
            if (State.DxWrapperVersion is { } p) parts.Add($"dxwrapper {p}");
            if (State.DDrawCompatVersion is { } c) parts.Add($"DDrawCompat {c}");
            if (State.Gd3d11Version is { } g) parts.Add($"GD3D11 {g}");
            if (State.AltRendererVersion is { } l) parts.Add($"LegacyAltRenderer {l}");
            if (State.UnrealVersion is { } u) parts.Add($"{ComponentStore.NameOf(ComponentKind.UnrealRenderers)} {u}");
            if (State.Engines.HasFlag(Engines.UnrealOpenGlDrv)) parts.Add("OpenGLDrv");
            if (State.D2dxVersion is { } j) parts.Add($"D2DX {j}");
            if (State.D2glVersion is { } b) parts.Add($"D2GL {b}");
            if (State.DxvkVersion is { } v) parts.Add($"DXVK {v}");
            if (State.SpecialKVersion is { } k) parts.Add($"Special K {k}");
            if (State.XLiveLessNessVersion is { } z) parts.Add($"XLiveLessNess {z}");
            if (State.Engines.HasFlag(Engines.D3drm)) parts.Add("D3DRM");
            if (State.Engines.HasFlag(Engines.LargeAddress)) parts.Add("4 GB");
            if (State.Engines.HasFlag(Engines.OneCore)) parts.Add(Texts.T("one core"));
            if (Fixes.Applied.Count is > 0 and var n) parts.Add(Texts.N(n, "{0} setting", "{0} settings"));
            if (Intros.Skipped.Count is > 0 and var skipped) parts.Add(Texts.N(skipped, "{0} video skipped", "{0} videos skipped"));
            if (Compatibility.IsChanged) parts.Add(Texts.T("compatibility settings"));
            if (HasLost) parts.Add(Texts.T("incomplete"));
            return parts.Count > 0 ? string.Join(" + ", parts) : Analysis.Supported ? Texts.F("{0} recommended", Name(Analysis.Recommended)) : BitsText;
        }
    }

    public bool HasLost => State.Lost != Engines.None;
    public string LostText => Texts.F("These files of WiReWrap are gone or were replaced: {0}. An update or a repair of the game can do that, or a virus scanner.", string.Join(", ", Names(State.LostFiles)));

    public string Foreign => State.ForeignDsound is { } f && (UseReal || UseDsoal) && (State.Lost & (Engines.Real | Engines.Dsoal)) == 0 ? Texts.F("The folder already contains another dsound.dll ({0}). It does not work as long as {1} is set up: it is backed up and put back when you restore the original.", Texts.T(f), UseReal ? "reAL" : "DSOAL") : "";
    public bool HasForeign => Foreign.Length > 0;

    private static string RealName(string version) => "reAL " + (version.Length > 0 ? version : Texts.T("(old)"));
    private static string Name(Engines e) => e.HasFlag(Engines.Real) && e.HasFlag(Engines.OpenAlSoft) ? Texts.T("reAL and OpenAL Soft") : e.HasFlag(Engines.OpenAlSoft) ? "OpenAL Soft" : "reAL";

    // ---------------------------------------------------------------- which program

    /// <param name="Name">Below the folder of the game.</param>
    public sealed record ProgramChoice(string Exe, string Name)
    {
        public override string ToString() => Name;
    }

    public IReadOnlyList<string> Executables => _game.Executables;
    /// <summary>The likeliest comes first.</summary>
    public IReadOnlyList<ProgramChoice> Programs => [.. _game.Executables.Select((exe, i) => (Exe: exe, Name: Path.GetRelativePath(_game.Folder, exe), IsFirst: i == 0))
        .Select(p => new ProgramChoice(p.Exe, p.IsFirst ? Texts.F("{0} (most likely the game)", p.Name) : p.Name))];
    /// <summary>The store's own starter, as long as no other program than the likeliest is chosen.</summary>
    private string? Starter => _exe == _game.Exe ? _game.Starter : null;
    public string ProgramNote => Starter is { } starter ? Texts.F("WiReWrap sets up this program and starts the game with {0}, as {1} does.", Path.GetFileName(starter), _game.Source)
        : Texts.T("WiReWrap judges by the store, the name, size and place, and by what the program uses. If this is not the game, choose another one.");
    public bool HasSeveralExecutables => _game.Executables.Count > 1;
    private string _exe;
    public string Exe
    {
        get => _exe;
        set
        {
            if (value is not null && value != _exe) ChooseAsync(value).Go();
        }
    }

    /// <summary>What is set up for one program is not in view with another one: the files lie in its folder, marks and settings belong to it alone.</summary>
    private async Task ChooseAsync(string exe)
    {
        string? kept = null;
        if (IsInstalled && (!Folder.Equals(Path.GetDirectoryName(exe), StringComparison.OrdinalIgnoreCase) || (State.Engines & Engines.Marks) != 0 || Fixes.Applied.Count > 0 || Compatibility.IsChanged))
        {
            // (the list closes first)
            await System.Windows.Threading.Dispatcher.Yield();
            var restore = _main.AskOrBack(new(Title,
                Texts.F("This game is set up for {0}. Bring back the original files and settings there first?\n\nIf not, {0} gets an entry of its own in the list, where you can restore it later.", Path.GetFileName(Exe)),
                Texts.T("Restore"), Texts.T("Leave as it is")) { IsDoDefault = true, Back = Texts.T("Cancel") });
            if (restore == true) await RestoreAsync();
            if (restore is null || restore == true && IsInstalled)
            {
                Raise(nameof(Exe));
                return;
            }
            if (restore == false) kept = Exe;
        }
        _exe = exe;
        RaiseAll(nameof(Exe), nameof(ProgramNote));
        _main.Games.KeepInView(this);
        // (what was started is another program)
        _starts++;
        _started = null;
        Failed = null;
        _canWrite = null;
        _main.Settings.ChosenExe[_game.Folder] = exe;
        _main.SaveSettings();
        await Job.RunAsync(Texts.F("Examining {0} …", Path.GetFileName(exe)), async () =>
        {
            var info = _game.Info;
            Analysis = await Task.Run(() => GameAnalyzer.Analyze(exe, info));
            await RefreshAsync(resetChoice: true);
            if (kept is not null) await _main.Games.KeepAsync(kept, Title);
        });
        _main.Games.DropDouble(this);
        _main.Games.Update();
    }

    /// <summary>Whether this is the same find of an earlier search.</summary>
    internal bool IsFor(FoundGame g) => g.Exe == _game.Exe && g.Title == _game.Title && g.Source == _game.Source && g.Starter == _game.Starter && g.Info?.Name == _game.Info?.Name && g.Executables.SequenceEqual(_game.Executables);

    public RecommendationViewModel Recommended { get; }
    public FixesViewModel Fixes { get; }
    public IntrosViewModel Intros { get; }
    public CompatibilityViewModel Compatibility { get; }
    public PartsViewModel Parts { get; }

    public void RefreshTexts()
    {
        Logs = [];
        Raise("");
        Fixes.Refresh();
        Intros.Refresh();
        Compatibility.Refresh();
        Parts.Refresh();
        Recommended.Refresh();
        Problems.Refresh();
        // (the others are looked at once they are chosen)
        if (_main.Games.Selected == this) LookAsync().Go();
    }

    private readonly SemaphoreSlim _refreshing = new(1);

    /// <summary>Reads anew what is in the game's folder. What the user has ticked stays, unless something else is installed now.</summary>
    /// <param name="isGlance">The window has only come to the front again: what takes long is not repeated at once.</param>
    public async Task RefreshAsync(bool resetChoice = false, bool isGlance = false)
    {
        // (one after the other, or an older look could come last)
        await _refreshing.WaitAsync();
        try
        {
            var exe = Exe;
            var state = await Task.Run(() => Installer.GetState(exe));
            if (exe != Exe) return;
            resetChoice |= state != State;
            State = state;
        }
        finally { _refreshing.Release(); }
        _canWrite = null;
        if (resetChoice)
        {
            _main.RefreshSideBar();
            Recommended.Drop();
            Fixes.Drop();
            ResetChoice();
        }
        Raise("");
        Fixes.Refresh();
        Recommended.Refresh();
        await LookAsync(isGlance: isGlance);
        Problems.Refresh();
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
            RaiseFailure();
        }
    }
    private Crash? _crash;
    /// <summary>The wrapper in whose code the game crashed.</summary>
    private Engines _culprit;

    private void RaiseFailure()
    {
        RaiseAll(nameof(HasFailed), nameof(FailedText), nameof(OffersUndo), nameof(CanTryWithout), nameof(TryWithoutText));
        CommandManager.InvalidateRequerySuggested();
    }

    public bool HasFailed => Failed is not null || _culprit != Engines.None;
    public bool CanUndo => _main.Settings.Before.ContainsKey(Exe);
    public bool OffersUndo => Failed is not null && CanUndo;
    public bool CanTryWithout => (_culprit & Choice) != 0;
    public string TryWithoutText => CanTryWithout ? Texts.F("Untick {0}", NameOf(_culprit)) : "";
    public ICommand TryWithout { get; }

    /// <summary>Only unticks it: whether the game is changed is up to the user.</summary>
    private void LeaveOutCulprit()
    {
        Take(Wrappers.KindOf(_culprit) is { } kind ? Wrappers.EnginesOf(kind) & Choice : _culprit, false);
        _main.Games.Part = GamePart.SetUp;
    }

    public string FailedText => string.Join(" ", new[] { EndedText, _crash is null ? null : Describe(_crash, _culprit), Failed is not null && _crash is null ? WhatToDo : null }.OfType<string>());
    private string? EndedText => Failed is not { } t ? null : Texts.N(Math.Max(1, (int)t.TotalSeconds), "The game ended {0} second after its start.", "The game ended {0} seconds after its start.");
    private string WhatToDo => CanUndo
        ? Texts.T("If you did not quit it yourself, the last change here may be the reason.")
        : Texts.T("If you did not quit it yourself, try it without what is set up here: “Restore original” brings back the original files.");

    /// <summary>After a change that is made at once, the one before it is no longer the last.</summary>
    internal void ForgetUndo(string exe)
    {
        if (_main.Settings.Before.Remove(exe)) RaiseFailure();
    }

    private async Task UndoAsync()
    {
        if (_main.Settings.Before.TryGetValue(Exe, out var before)) await RunAsync(before, Fixes.Undoing, undo: true);
    }

    private async Task WatchAsync(Process game, int start)
    {
        using (game)
        {
            var lasted = await StartWatch.EndedEarlyAsync(game, _game.Folder, StartWatch.Early, StartWatch.Grace);
            if (start != _starts || lasted is null) return;
            if (IsInstalled) Failed = lasted;
            await LookAsync(isRepeat: true);
        }
    }

    public Task<string?> CreateReportAsync() => _main.CreateReportAsync(Job, new Report.Game(Title, Exe, Analysis) { Fixes = Fixes.Applied, Compatibility = Compatibility.Line });

    // ---------------------------------------------------------------- a game that is not complete yet

    private string? _installingStore;
    public bool IsInstalling => _installingStore is not null;
    public string InstallingText => InstallingTextOf(_installingStore);
    private static string InstallingTextOf(string? store) => store is null ? "" : Texts.F("{0} has not finished installing or updating this game. Set it up and start it only when {0} is done.", store);

    private static async Task CheckCompleteAsync(string exe)
    {
        if (await Task.Run(() => GameScanner.InstallingStore(exe)) is { } store) throw new UserException(InstallingTextOf(store));
    }

    // ---------------------------------------------------------------- a folder in which DxWnd cannot work

    private bool? _canWrite;
    public bool IsLocked => UseDxWnd && _canWrite == false;

    private static readonly Lock Starting = new();

    internal async Task LogByFileAsync(string exe, Engines engines)
    {
        var (paths, isNew, isOn) = (_main.Paths, false, false);
        if (!engines.HasFlag(Engines.Real)) return;
        var why = await Task.Run(() => SoundLog.HasRealLog(paths, exe) ? WhyNoLog.Unknown : WhyNotPassedOn(exe));
        if (why == WhyNoLog.Unknown) return;
        try
        {
            await _main.WriteAsync(() =>
            {
                isNew = !File.Exists(OptionFile.PathOf(ComponentKind.Real, exe));
                SoundLog.TurnRealLogOn(exe);
                isOn = true;
            });
        }
        // (the game starts without a log as well, and the last run says why there is none)
        catch (Exception e) when (e is UserException or IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Turning on the log of reAL"); }
        if (!isOn) return;
        if (isNew) SetOwnRealIni(exe);
        _main.Games.Update();
        _main.Tell(why == WhyNoLog.Store ? Texts.F("Only {1} can start {0}. So that reAL still writes a log, “Log” is now turned on in its settings for this game.", Title, GameScanner.StoreStart(exe)?.Store)
            : Texts.F("Windows starts {0} with administrator rights. So that reAL still writes a log, “Log” is now turned on in its settings for this game.", Title));
    }

    private async Task MakeShortcutAsync()
    {
        var name = "";
        if (await Job.RunAsync(Texts.T("Creating the shortcut …"), () => Task.Run(() => name = _main.Shortcuts.AddToDesktop(Title, Exe))))
            _main.Tell(Texts.F("“{0}” is on the desktop. It starts the game through WiReWrap, so that “Last run” shows what came of it.", name));
    }

    private static readonly TimeSpan UntilWindow = TimeSpan.FromSeconds(3);
    /// <summary>A game takes a moment to show its window. Until then, a second click would start it twice.</summary>
    private bool _isStarting;

    private async Task FreeStartAsync(TimeSpan wait)
    {
        await Task.Delay(wait);
        _isStarting = false;
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task StartGameAsync()
    {
        if (_isStarting) return;
        _isStarting = true;
        var (paths, exe, starter, engines, title) = (_main.Paths, Exe, Starter, State.Engines, Title);
        _started = DateTime.Now;
        var start = ++_starts;
        Failed = null;
        Process? game = null;
        string? store = null;
        if (!await Job.RunAsync(Texts.F("Starting {0} …", title), async () =>
        {
            await CheckCompleteAsync(exe);
            await LogByFileAsync(exe, engines);
            await Task.Run(() =>
            {
                store = GameScanner.StoreStart(exe)?.Address;
                if (store is not null)
                {
                    try { Process.Start(new ProcessStartInfo(store) { UseShellExecute = true })?.Dispose(); }
                    catch (Win32Exception e) { throw new UserException(Texts.F("{0} could not be started: {1}", title, MainViewModel.ReasonOf(e, exe)), e); }
                    return;
                }
                var program = starter is not null && File.Exists(starter) ? starter : FileMarks.StarterOf(exe) ?? exe;
                var arguments = program == exe ? FileMarks.StartArguments(exe, engines) : "";
                // (the shell hands this program's variables on to the game; other ways to start it cannot ask for administrator's rights)
                lock (Starting)
                {
                    var variables = SoundLog.Variables(paths, exe, engines);
                    if (engines.HasFlag(Engines.Real) && _main.Registered.IsReDmHere) SoundLog.StartAfresh(paths, exe);
                    try
                    {
                        foreach (var (name, value) in variables) Environment.SetEnvironmentVariable(name, value);
                        game = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(program) });
                    }
                    catch (Win32Exception e) when (e.NativeErrorCode == Elevation.Declined) { throw new OperationCanceledException(); }
                    catch (Win32Exception e) { throw new UserException(Texts.F("{0} could not be started: {1}", title, MainViewModel.ReasonOf(e, exe)), e); }
                    finally
                    {
                        foreach (var name in variables.Keys) Environment.SetEnvironmentVariable(name, null);
                    }
                }
            });
        })) _started = null;
        FreeStartAsync(_started is null ? TimeSpan.Zero : UntilWindow).Go();
        // (how long the store takes until the game runs is not known)
        if (game is not null) WatchAsync(game, start).Go();
        // (what came of it is what counts when the user comes back)
        if (_started is not null && HasLastRun && _main.Games.Selected == this && (game ?? (object?)store) is not null) _main.Games.Part = GamePart.Logs;
        await LookAsync();
    }
}
