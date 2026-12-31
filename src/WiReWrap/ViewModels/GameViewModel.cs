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
        Fixes = new FixesViewModel(main, this, game.Info);
        Intros = new IntrosViewModel(main, this, game);
        Compatibility = new CompatibilityViewModel(main, this);
        Parts = new PartsViewModel(main, this);
        (_choice, _showWrappers) = (Usual, NeedsWrappers(Usual));
        Job = new Job(main);
        Recommended = new RecommendationViewModel(main, this, game.Info);
        Apply = new Command(() => ApplyClickedAsync().Go(), () => Job.IsIdle && HasChanges && !HasLimitError);
        Remove = new Command(() => RestoreAsync().Go(), () => Job.IsIdle);
        Repair = new Command(() => RunAsync(State.Wanted, FixPlan.None).Go(), () => Job.IsIdle && HasLost);
        TurnReDmOn = new Command(() => TurnReDmOnAsync().Go(), () => Job.IsIdle);
        Undo = new Command(() => UndoAsync().Go(), () => Job.IsIdle && CanUndo);
        MakeReport = new Command(async () => { if (await CreateReportAsync() is { } file) main.Open(file); }, () => Job.IsIdle);
        Start = new Command(() => StartGameAsync().Go(), () => Job.IsIdle);
        OpenSavesBackup = new Command(() => main.Open(SavesBackup));
        OpenFolder = new Command(() => main.Open(Path.GetDirectoryName(Exe)!));
        OpenWiki = new Command(() => main.Open("https://www.pcgamingwiki.com/w/index.php?search=" + Uri.EscapeDataString(Title)));
        _editWrapper = OptionFile.Kinds.ToDictionary(k => k, k => (ICommand)new Command(() => main.ShowOptions(k, this)));
        Forget = new Command(() => main.Games.ForgetAsync(this).Go(), () => Job.IsIdle);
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
    public IReadOnlyList<CheckLine> Checks { get => _checks; private set { if (!_checks.SequenceEqual(value)) Set(ref _checks, value); } }

    /// <summary>Reads them again, and the logs. Where this is called again before it is done, the last call counts.</summary>
    /// <param name="isRepeat">While the game is starting: only what a start changes, and not what the whole folder is read for.</param>
    public async Task LookAsync(bool isRepeat = false)
    {
        var id = ++_look;
        var real = _main.Store.InstalledVersion(ComponentKind.Real);
        var (exe, info, engines, started, paths, probe, wasInstalling) = (Exe, _game.Info, State.Engines, _started, _main.Paths, UseDxWnd && _canWrite is null, IsInstalling);
        _looking++;
        try
        {
            var fixes = Fixes.LookAsync();
            var (eax, checks, canWrite, logs, wrappers, limits, lacksReDm, isAdmin, loses, store, complete) = await Task.Run(() =>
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
                return (EaxSwitch.Find(exe, info), lines, probe ? Installer.CanWrite(Path.GetDirectoryName(exe)!) : (bool?)null,
                    GameLogs.Find(paths, exe).OrderBy(l => l.Source is null).ThenByDescending(l => l.When).ToList(),
                    OptionFile.Kinds.Where(k => (engines & Wrappers.EnginesOf(k)) != 0).Select(k => new WrapperLine(ComponentStore.NameOf(k), ChangesOf(k, exe), _editWrapper[k])).ToList(),
                    LimitsOf(exe),
                    lacks && !SoundLog.ShowsRealAlone(log, started), isAdminGame, lacks && !isAdminGame && Gothic.LosesInstruments(exe, real),
                    installing, wasInstalling && installing is null ? GameAnalyzer.Analyze(exe, info) : null);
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
            if (!wrappers.SequenceEqual(WrapperLines))
            {
                WrapperLines = wrappers;
                RaiseAll(nameof(WrapperLines), nameof(HasNoWrappers));
            }
            if (!limits.SequenceEqual(_limits))
            {
                _limits = limits;
                RefreshLimit();
            }
            await Recommended.LookAsync();
            if (!isRepeat) await Intros.LookAsync();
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

    public Job Job { get; }
    public ICommand Apply { get; }
    public ICommand Remove { get; }
    public ICommand Start { get; }
    public ICommand Undo { get; }
    public ICommand Repair { get; }
    public ICommand MakeReport { get; }
    public ICommand OpenFolder { get; }
    public ICommand OpenSavesBackup { get; }
    /// <summary>What others have made for this game, without the extension that is already there.</summary>
    private IEnumerable<GameLink> Others => (GameExtras.For(_game.Info)?.Links ?? []).Where(l => l.Kind != LinkKind.Extension || !Gothic.HasUnion(Folder));
    public IReadOnlyList<LinkLine> Links => [.. Others.Select(l => new LinkLine(l.Kind switch
    {
        LinkKind.Widescreen => Texts.F("Widescreen fix: {0}", l.Name),
        LinkKind.Engine => Texts.F("New engine: {0}", l.Name),
        LinkKind.Extension => Texts.F("Extension: {0}", l.Name),
        LinkKind.NormalMaps => Texts.F("Normal maps for {0}", l.Name),
        LinkKind.ModManager => Texts.F("Mod manager: {0}", l.Name),
        _ => Texts.F("Fan patch: {0}", l.Name),
    }, new Command(() => _main.Open(l.Url))))];
    public bool HasLinks => Others.Any();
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
    public bool HasDgVoodoo => (State.Engines & Engines.DgVoodoo) != 0;
    public bool HasXidi => State.Engines.HasFlag(Engines.Xidi);
    public bool HasDxWrapper => (State.Engines & Engines.DxWrapper) != 0;
    public bool HasDDrawCompat => State.Engines.HasFlag(Engines.DDrawCompat);
    public bool HasGd3d11 => State.Engines.HasFlag(Engines.Gd3d11);
    public bool HasDxvk => State.Engines.HasFlag(Engines.Dxvk);
    public bool HasSpecialK => State.Engines.HasFlag(Engines.SpecialK);
    public bool HasXLiveLessNess => State.Engines.HasFlag(Engines.XLiveLessNess);
    /// <summary>Whether XLiveLessNess is a matter for this game at all.</summary>
    public bool IsLive => Is32Bit && Analysis.Live || ((Choice | State.Wanted) & Engines.XLiveLessNess) != 0;
    /// <summary>The copies made before Games for Windows LIVE was replaced.</summary>
    private string SavesBackup => LiveGames.BackupsOf(Title, _main.Paths);
    public bool HasSavesBackup => Directory.Exists(SavesBackup);
    public bool HasDxWnd => State.Engines.HasFlag(Engines.DxWnd);
    /// <summary>What replaces the sound leaves a log to look into; the wrappers do not.</summary>
    public bool HasLastRun => (State.Engines & Engines.Sound) != 0;
    /// <summary>A store has installed it, and it is in no list: nothing is set up there unasked.</summary>
    internal bool IsUnlisted => _game.Info is null && !IsManual;
    public string Group => IsInstalled ? Texts.T("Already set up") : IsUnlisted ? Texts.T("Other installed games") : Analysis.Supported ? Texts.T("Found") : Texts.T("Not suitable");
    public int GroupOrder => IsInstalled ? 0 : IsUnlisted ? 3 : Analysis.Supported ? 1 : 2;
    internal bool IsShownFor(GameFilter kind) => kind == GameFilter.SetUp ? IsInstalled : Suitability.IsFor(kind, Analysis, _game.Info, Recommended.Advised);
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

    public IReadOnlyList<string> Executables => _game.Executables;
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
        Raise(nameof(Exe));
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
    internal bool IsFor(FoundGame g) => g.Exe == _game.Exe && g.Title == _game.Title && g.Source == _game.Source && g.Info?.Name == _game.Info?.Name && g.Executables.SequenceEqual(_game.Executables);

    public RecommendationViewModel Recommended { get; }
    public FixesViewModel Fixes { get; }
    public IntrosViewModel Intros { get; }
    public CompatibilityViewModel Compatibility { get; }
    public PartsViewModel Parts { get; }

    // ---------------------------------------------------------------- what is to be there

    private Engines _choice;
    public Engines Choice
    {
        get => _choice;
        internal set
        {
            _choice = value;
            if (Limiter is null) ForgetLimit();
            if (UseDxWnd && _canWrite is null) LookAsync().Go();
            RaiseAll(nameof(IsLocked), nameof(Offers), nameof(HasWrapperOffers), nameof(HasMarkOffers), nameof(ShowAllText), nameof(CanShowAll), nameof(UseReal), nameof(UseWinmm), nameof(UseDsoal), nameof(UseOpenAl), nameof(ApplyText), nameof(UseDgVoodoo), nameof(UseDirectDraw), nameof(UseDirect3D8), nameof(UseDirect3D9), nameof(UseGlide), nameof(UseGlideSplash),
                nameof(UseD3drm), nameof(UseDInputTo8), nameof(UseXidi), nameof(UseDxWnd), nameof(UseDxWrapper), nameof(UseDxDirectDraw), nameof(UseDxDDrawCompat), nameof(UseDxDirect3D8), nameof(UseDxDirect3D9), nameof(UseDDrawCompat), nameof(UseGd3d11), nameof(UseAltRenderer), nameof(UseDxvk), nameof(UseSpecialK), nameof(UseXLiveLessNess), nameof(IsLive), nameof(UseLargeAddress), nameof(UseOneCore), nameof(Replaced), nameof(HasReplaced), nameof(Together), nameof(HasTogether), nameof(Foreign), nameof(HasForeign));
            RefreshLimit();
            Recommended.RefreshPlan();
        }
    }
    public bool UseReal { get => Choice.HasFlag(Engines.Real); set => Take(Engines.Real, value); }
    public bool UseWinmm { get => Choice.HasFlag(Engines.RealWinmm); set => Choice = value ? Wrappers.Adjust(Choice | Engines.Real | Engines.RealWinmm, Engines.Real, Analysis) : Choice & ~Engines.RealWinmm; }
    public bool UseDsoal { get => Choice.HasFlag(Engines.Dsoal); set => Take(Engines.Dsoal, value); }
    public bool UseOpenAl { get => Choice.HasFlag(Engines.OpenAlSoft); set => Choice = value ? Choice | Engines.OpenAlSoft : Choice & ~Engines.OpenAlSoft; }

    // ---------------------------------------------------------------- the other wrappers: only what the user ticks

    private bool Has(Engines e) => (Choice & e) != 0;
    private void Take(Engines e, bool on) => Choice = Wrappers.Adjust(on ? Choice | e : Choice & ~e, e, Analysis);

    public bool UseDgVoodoo { get => Has(Engines.DgVoodoo); set { if (value != UseDgVoodoo) Choice = Wrappers.Adjust(value ? Choice | Wrappers.DgVoodooFor(Analysis) : Choice & ~Engines.DgVoodoo, Engines.DgVoodoo, Analysis); } }
    public bool UseDirectDraw { get => Has(Engines.DgDirectDraw); set => Take(Engines.DgDirectDraw, value); }
    public bool UseDirect3D8 { get => Has(Engines.DgDirect3D8); set => Take(Engines.DgDirect3D8, value); }
    public bool UseDirect3D9 { get => Has(Engines.DgDirect3D9); set => Take(Engines.DgDirect3D9, value); }
    public bool UseGlide { get => Has(Engines.DgGlide); set => Take(Engines.DgGlide, value); }
    public bool UseGlideSplash { get => Has(Engines.GlideSplash); set => Take(Engines.GlideSplash, value); }
    public bool UseD3drm { get => Has(Engines.D3drm); set => Take(Engines.D3drm, value); }
    public bool UseDInputTo8 { get => Has(Engines.DInputTo8); set => Take(Engines.DInputTo8, value); }
    public bool UseXidi { get => Has(Engines.Xidi); set => Take(Engines.Xidi, value); }
    public bool UseDxWnd { get => Has(Engines.DxWnd); set => Take(Engines.DxWnd, value); }
    public bool UseDxWrapper { get => Has(Engines.DxWrapper); set { if (value != UseDxWrapper) Choice = Wrappers.Adjust(value ? Choice | Wrappers.DxWrapperFor(Analysis) : Choice & ~Engines.DxWrapper, Engines.DxWrapper, Analysis); } }
    public bool CanUseOpenAl => Analysis.Bits is Bits.X86 or Bits.X64;
    public bool UseDDrawCompat { get => Has(Engines.DDrawCompat); set => Take(Engines.DDrawCompat, value); }
    public bool UseGd3d11 { get => Has(Engines.Gd3d11); set => Take(Engines.Gd3d11, value); }
    public bool UseAltRenderer { get => Has(Engines.AltRenderer); set => Take(Engines.AltRenderer, value); }
    public bool UseDxvk { get => Has(Engines.Dxvk); set => Take(Engines.Dxvk, value); }
    public bool UseSpecialK { get => Has(Engines.SpecialK); set => Take(Engines.SpecialK, value); }
    public bool UseXLiveLessNess { get => Has(Engines.XLiveLessNess); set => Take(Engines.XLiveLessNess, value); }
    // (one of four: a button that goes out says nothing, the one that comes on does)
    public bool UseDxDirectDraw { get => Has(Engines.DxDirectDraw); set { if (value) Take(Engines.DxDirectDraw, true); } }
    public bool UseDxDDrawCompat { get => Has(Engines.DxDDrawCompat); set { if (value) Take(Engines.DxDDrawCompat, true); } }
    public bool UseDxDirect3D8 { get => Has(Engines.DxDirect3D8); set { if (value) Take(Engines.DxDirect3D8, true); } }
    public bool UseDxDirect3D9 { get => Has(Engines.DxDirect3D9); set { if (value) Take(Engines.DxDirect3D9, true); } }
    public bool UseLargeAddress { get => Has(Engines.LargeAddress); set => Take(Engines.LargeAddress, value); }
    public bool UseOneCore { get => Has(Engines.OneCore); set => Take(Engines.OneCore, value); }

    // ---------------------------------------------------------------- the frame rate, held down by whichever wrapper is ticked

    public static IReadOnlyList<string> UsualLimits { get; } = ["30", "60", "120"];
    private const string NoLimit = "0", FirstLimit = "60";

    /// <summary>What stands in the files beside the game.</summary>
    private IReadOnlyList<(ComponentKind Kind, string Value)> _limits = [];
    // (what the user has entered and that is not carried out yet)
    private bool? _limitOn;
    private string? _limitText;
    /// <summary>What was ticked only for the limit, and goes with it.</summary>
    private Engines _tickedForLimit;
    private void ForgetLimit() => (_limitOn, _limitText, _tickedForLimit) = (null, null, Engines.None);

    private (ComponentKind Kind, Option Option)? Limiter => Wrappers.FrameLimitOf(Choice);
    private string LimitNow => Limiter is not { } l ? NoLimit
        : Recommended.SettingsFor(Choice).FirstOrDefault(s => s.Option == l.Option)?.Value ?? _limits.FirstOrDefault(x => x.Kind == l.Kind).Value ?? NoLimit;
    private string LimitWanted => IsLimited ? LimitText.Trim() : NoLimit;
    private bool HasNewLimit => Limiter is not null && (_limitOn is not null || _limitText is not null) && LimitWanted != LimitNow;

    public bool CanLimit => Limiter is not null || (Choice & (Engines.DxWnd | Engines.DxWrapper | Engines.ForGothic)) == 0 && Wrappers.FrameLimiterFor(Analysis) != Engines.None;
    public bool IsLimited
    {
        get => _limitOn ?? LimitNow != NoLimit;
        set
        {
            if (value == IsLimited) return;
            _limitOn = value;
            if (value && Limiter is null)
            {
                _tickedForLimit = Wrappers.FrameLimiterFor(Analysis);
                ShowWrappers = true;
                Choice |= _tickedForLimit;
            }
            else if (!value && _tickedForLimit != Engines.None && (Choice & Engines.DgVoodoo) == _tickedForLimit && !UseSpecialK)
            {
                Take(_tickedForLimit, false);
            }
            else RefreshLimit();
        }
    }
    public string LimitText
    {
        get => _limitText ?? (LimitNow == NoLimit ? FirstLimit : LimitNow);
        set
        {
            if (value is null || value == LimitText) return;
            _limitText = value;
            RefreshLimit();
        }
    }
    // (a value that already stands there may be one that only the wrapper itself knows)
    public bool HasLimitError => IsLimited && LimitWanted != LimitNow && !(int.TryParse(LimitWanted, out var n) && n >= LimitRange.Least && n <= LimitRange.Most);
    private (int Least, int Most) LimitRange => Limiter is { } l ? (Math.Max(1, (int)l.Option.Least), (int)l.Option.Max) : (1, 1000);
    public string LimitHint
    {
        get
        {
            if (UseGd3d11) return Texts.T("GD3D11 does this itself: press F11 in the game.");
            if (!CanLimit) return Texts.T("No wrapper can do this for the game as it is ticked here. Set the highest frame rate in the settings of the graphics driver instead.");
            if (HasLimitError) return Texts.F("Please enter a whole number from {0} to {1}.", LimitRange.Least, LimitRange.Most);
            var text = Limiter is { } l && IsLimited ? Texts.F("{0} does this.", ComponentStore.NameOf(l.Kind)) : Texts.T("For games that run too fast, or whose mouse does.");
            return Analysis.OpenGl ? text + " " + Texts.T("It has no effect while the game draws through OpenGL.") : text;
        }
    }

    internal void RefreshLimit()
    {
        RaiseAll(nameof(CanLimit), nameof(IsLimited), nameof(LimitText), nameof(HasLimitError), nameof(LimitHint));
        RefreshChanges();
        CommandManager.InvalidateRequerySuggested();
    }

    private static List<(ComponentKind, string)> LimitsOf(string exe)
    {
        var found = new List<(ComponentKind, string)>();
        foreach (var e in new[] { Engines.DgVoodoo, Engines.DxWnd, Engines.DxDirect3D9, Engines.DDrawCompat, Engines.Dxvk, Engines.SpecialK })
        {
            var (kind, option) = Wrappers.FrameLimitOf(e)!.Value;
            try { if (File.Exists(OptionFile.PathOf(kind, exe)) && OptionFile.ForGame(kind, exe).Get(option) is { } value) found.Add((kind, value)); }
            // (the list of the wrappers says so)
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
        return found;
    }

    // ---------------------------------------------------------------- what makes sense here

    private (string Exe, IReadOnlyList<string> Found)? _antiCheat;
    private IReadOnlyList<string> AntiCheats => _antiCheat is { } a && a.Exe == Exe ? a.Found : [];

    /// <summary>The whole folder is read for this, so only for the game in view and once.</summary>
    private async Task LookForAntiCheatAsync(string exe)
    {
        if (_antiCheat?.Exe == exe || _main.Games.Selected != this) return;
        var folder = _game.Folder;
        var found = await Task.Run(() => AntiCheat.Find(exe, folder));
        if (exe != Exe) return;
        _antiCheat = (exe, found);
        if (found.Count > 0) RefreshOffers();
    }

    /// <summary>What the page offers for a part, by its name in the view.</summary>
    public OfferList Offers => new(this);

    internal Offer OfferOf(Engines part)
    {
        var obstacle = ObstacleTo(part);
        // (what is ticked or set up can always be taken back)
        var isThere = ((Choice | State.Engines) & part) != 0;
        return new(isThere || !IsHidden(part) || ShowAll, isThere || obstacle is not { IsCertain: true }, obstacle?.Text);
    }

    private Obstacle? ObstacleTo(Engines part) => Suitability.Of(part, Analysis, _main.Computer.Info, AntiCheats);

    /// <summary>What does not suit the game is only in the way. What this computer lacks is shown with the reason: that can change.</summary>
    private bool IsHidden(Engines part) => ((Choice | State.Engines) & part) == 0 && Suitability.Of(part, Analysis, null, AntiCheats) is { CanChange: false };

    private static readonly Engines[] WrapperParts = [Engines.Gd3d11, Engines.AltRenderer, Engines.DgVoodoo, Engines.DxWnd, Engines.DxWrapper, Engines.DDrawCompat, Engines.Dxvk, Engines.SpecialK, Engines.D3drm, Engines.DInputTo8, Engines.Xidi];
    private static readonly Engines[] SubParts = [Engines.DgDirectDraw, Engines.DgDirect3D8, Engines.DgDirect3D9, Engines.DgGlide];
    private int HiddenCount => WrapperParts.Concat([Engines.Real, Engines.Dsoal, Engines.OpenAlSoft]).Concat(Is32Bit ? [Engines.LargeAddress, Engines.OneCore] : []).Concat(UseDgVoodoo ? SubParts : []).Count(IsHidden);

    public bool HasWrapperOffers => CanUseWrappers && (ShowAll || !WrapperParts.All(IsHidden));
    public bool HasMarkOffers => Is32Bit && (ShowAll || !IsHidden(Engines.LargeAddress) || !IsHidden(Engines.OneCore));
    private bool _showAll;
    public bool ShowAll { get => _showAll; set { if (Set(ref _showAll, value)) RefreshOffers(); } }
    public bool CanShowAll => ShowAll || HiddenCount > 0;
    public string ShowAllText => HiddenCount is > 0 and var n ? Texts.F("Also show what does not suit this game ({0})", n) : Texts.T("Also show what does not suit this game");

    internal void RefreshOffers() => RaiseAll(nameof(Offers), nameof(HasWrapperOffers), nameof(HasMarkOffers), nameof(CanShowAll), nameof(ShowAllText));

    /// <summary>Copy protection that Windows itself no longer lets run.</summary>
    public bool HasSafeDisc => Analysis.Protection == "SafeDisc";

    /// <summary>What only 32-bit games have: all but OpenAL Soft, DSOAL, DXVK, Special K, Direct3D 9 and Xidi.</summary>
    public bool Is32Bit => Analysis.Bits == Bits.X86;
    public bool CanUseWrappers => Wrappers.Possible(Analysis.Bits) != Engines.None;
    public bool CanUseLargeAddress => Is32Bit && (!Analysis.LargeAddress || State.Engines.HasFlag(Engines.LargeAddress));
    /// <summary>The game came with the mark.</summary>
    public bool HasLargeAddress => Is32Bit && !CanUseLargeAddress;
    public bool CanUseOneCore => Is32Bit && (!Analysis.OneCore || State.Engines.HasFlag(Engines.OneCore));

    /// <summary>The interfaces that the game's files ask for or name.</summary>
    public string Recognised
    {
        get
        {
            var (g, i, n) = (Analysis.Graphics, Analysis.Input, Analysis.Newer);
            var names = new List<string>();
            if (Analysis.DirectSound) names.Add("DirectSound");
            if (Analysis.OpenAl) names.Add("OpenAL");
            if (Analysis.Eax is > 0 and var eax) names.Add(eax == 1 ? "EAX 1" : Texts.F("EAX up to {0}", eax));
            if (g.HasFlag(Engines.DgGlide)) names.Add("Glide");
            if (g.HasFlag(Engines.DgDirectDraw)) names.Add("DirectDraw");
            if (g.HasFlag(Engines.DgDirect3D8)) names.Add("Direct3D 8");
            if (g.HasFlag(Engines.DgDirect3D9)) names.Add("Direct3D 9");
            if (n.HasFlag(NewDirect3D.Direct3D10)) names.Add("Direct3D 10");
            if (n.HasFlag(NewDirect3D.Direct3D11)) names.Add("Direct3D 11");
            if (n.HasFlag(NewDirect3D.Direct3D12)) names.Add("Direct3D 12");
            if (g.HasFlag(Engines.D3drm)) names.Add("D3DRM");
            if (Analysis.OpenGl) names.Add("OpenGL");
            if (Analysis.Live) names.Add("Games for Windows LIVE");
            if (i.HasFlag(InputApis.DirectInput)) names.Add("DirectInput");
            if (i.HasFlag(InputApis.DirectInput8)) names.Add("DirectInput 8");
            if (i.HasFlag(InputApis.WinMm)) names.Add("WinMM");
            return names.Count > 0 ? Texts.F("Recognised in the game: {0}", string.Join(", ", names)) : Texts.T("The interfaces of the game could not be recognised.");
        }
    }

    /// <summary>Files of the game or of a mod that the choice would set aside.</summary>
    public string Replaced
    {
        get
        {
            var hit = Wrappers.Names(Choice & ~Engines.Dsoal, Analysis).Intersect(Names(State.ForeignWrappers), StringComparer.OrdinalIgnoreCase).Except(Names(State.LostFiles), StringComparer.OrdinalIgnoreCase).Except(BehindLoader, StringComparer.OrdinalIgnoreCase).ToList();
            if (hit.Count == 0) return "";
            // (only this way round: the mod gets what is left over by Xidi)
            var xidi = UseXidi ? hit.Where(n => n.StartsWith("dinput", StringComparison.OrdinalIgnoreCase)).ToList() : [];
            var loader = UseDxWrapper ? hit.Intersect(Names(State.Loaders), StringComparer.OrdinalIgnoreCase).ToList() : [];
            var idle = hit.Except(xidi).Except(loader).ToList();
            var texts = new List<string>();
            if (idle.Count > 0) texts.Add(Texts.F("Already in the folder and not from WiReWrap: {0}. It may belong to a mod, which then does not work as long as the wrapper is set up. It is backed up and put back when you restore the original.", string.Join(", ", idle)));
            if (xidi.Count > 0) texts.Add(Texts.F("Already in the folder and not from WiReWrap: {0}. Xidi takes its place and loads it itself, so that a mod can go on working. It is put back when you restore the original.", string.Join(", ", xidi)));
            if (loader.Count > 0) texts.Add(Texts.F("A mod loader (Ultimate ASI Loader) is in the folder as {0}. dxwrapper takes its place and loads the mods (.asi files) itself. The loader is put back when you restore the original.", string.Join(", ", loader)));
            if (State.ReShade && UseDgVoodoo && !UseSpecialK) texts.Add(Texts.T("ReShade works together with dgVoodoo 2 if you install it for “Direct3D 10/11/12” instead: that is what dgVoodoo 2 draws with."));
            return string.Join("\n\n", texts);
        }
    }
    public bool HasReplaced => Replaced.Length > 0;

    private static string[] Names(string names) => names.Split('|', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>What of the choice goes behind a mod loader, so that both work.</summary>
    private List<string> BehindLoader => [.. Wrappers.NamesBehindLoader(Choice, Analysis).Concat(UseReal && !UseWinmm ? ["dsound.dll"] : []).Intersect(Names(State.Loaders), StringComparer.OrdinalIgnoreCase)];
    public string Together => BehindLoader is { Count: > 0 } names ? Texts.F("A mod loader (Ultimate ASI Loader) is in the folder as {0}. It stays: WiReWrap puts its file behind it, so the mods go on working.", string.Join(", ", names)) : "";
    public bool HasTogether => Together.Length > 0;

    private bool _showWrappers;
    public bool ShowWrappers { get => _showWrappers; set => Set(ref _showWrappers, value); }

    /// <summary>Whether something is ticked that is not carried out yet. Until then that is the main button, afterwards the one that starts the game.</summary>
    public bool HasChanges => Fixes.HasChanges || (Choice != State.Engines || Recommended.IsPlanned || HasNewLimit) && (Choice != Engines.None || State.Wanted != Engines.None);
    public bool HasNoChanges => !HasChanges;
    internal void RefreshChanges() => RaiseAll(nameof(HasChanges), nameof(HasNoChanges), nameof(CanShare));

    public string ApplyText => IsInstalled ? Texts.T("Apply changes") : Texts.T("Set up");

    /// <summary>Whether the user has already decided what is set up here. Films and compatibility settings, which are changed at once, say nothing about that.</summary>
    internal bool IsDecided => State.Wanted != Engines.None || Fixes.Applied.Count > 0;
    private Engines Usual => IsDecided ? State.Wanted : Analysis.Recommended;
    internal static bool NeedsWrappers(Engines e) => (e & ~(Engines.Sound | Engines.Marks | Engines.XLiveLessNess)) != 0;

    private void ResetChoice()
    {
        ForgetLimit();
        Choice = Usual;
        if (NeedsWrappers(Choice)) ShowWrappers = true;
    }

    private async Task ApplyClickedAsync()
    {
        if (Choice.HasFlag(Engines.RealWinmm) && !State.Winmm && !_main.Store.HasRealWinmm && !_main.Ask(new(Texts.T("winmm.dll from reAL"),
                Texts.T("Microsoft Defender reported the winmm.dll of reAL 3.2.2 as “Trojan:Win32/Wacatac.H!ml” on 28 December 2026, a judgement made by machine learning. One day later it reported neither that file nor the one of 3.3.0. Both were rebuilt from their source code and are identical except for the time stamp; a review of that source code found nothing harmful. So this was most likely a false alarm.\n\nOnly games that play their sound through waveOut or A3D need this file. WiReWrap changes nothing about your antivirus software: if it blocks the file, the file is not installed.\n\nDownload it anyway?"),
                Texts.T("Download"), Texts.T("Cancel")) { IsWarning = true })) return;
        var bits = Analysis.Bits;
        if (VcRuntime.LackedBy(Choice, bits) is { } lacking)
        {
            if (!_main.Ask(new(Texts.T("Visual C++ runtime"),
                Texts.F("{0} needs the Visual C++ runtime by Microsoft, which is missing or too old on this computer.\n\nDownload it from Microsoft now? Microsoft’s own setup then opens, shows the terms and asks for administrator rights.", lacking),
                Texts.T("Download"), Texts.T("Cancel")) { IsDoDefault = true })) return;
            var runtime = _main.Updates.Runtime;
            if (!await Job.RunAsync(runtime.JobText, () => Job.FollowAsync(runtime.Job, runtime.FetchAsync([bits])), canCancel: true)) return;
        }
        if (UseSpecialK && !HasSpecialK && !await AllowsSpecialKAsync()) return;
        if (UseXLiveLessNess && !HasXLiveLessNess && !AllowsXLiveLessNess()) return;
        var hadReal = State.Engines.HasFlag(Engines.Real);
        // (what was entered here goes before what is recommended)
        RecommendedSetting? limit = HasNewLimit && Limiter is { } l ? new(l.Kind, l.Option, LimitWanted) : null;
        var wanted = await Recommended.AskAsync(Choice, except: limit?.Option);
        await RunAsync(Choice, Fixes.Plan(), wanted: limit is null ? wanted : [.. wanted, limit]);
        if (CanTurnReDmOn && !hadReal && _main.Ask(new(Texts.T("Turn on reDM?"),
                Texts.T("This game opens its music through DirectMusic first. Windows then loads its own DirectSound, and reAL most likely stays without effect.\n\nWith reDM, reAL plays the music too and is loaded in time. For this, Windows is told to use it as DirectMusic for your user account. Only games with reDM turned on use it.") + MissingInstruments,
                Texts.T("Turn on reDM"), Texts.T("Continue without")) { IsDoDefault = !_losesInstruments, IsWarning = _losesInstruments })) await TurnReDmOnAsync();
    }

    /// <summary>Asks before a game with protection against cheating gets something that may count as such.</summary>
    private async Task<bool> AllowsSpecialKAsync()
    {
        var (exe, folder) = (Exe, _game.Folder);
        IReadOnlyList<string> found = [];
        if (!await Job.RunAsync(Texts.F("Examining {0} …", Path.GetFileName(exe)), async () => found = await Task.Run(() => AntiCheat.Find(exe, folder)))) return false;
        return found.Count == 0 || _main.Ask(new("Special K",
            Texts.F("This game has protection against cheating: {0}. It can take Special K for a cheat and ban you from playing online, even if you only want a better picture.\n\nSet up Special K all the same? Then play only alone or in your own network.", string.Join(", ", found)),
            Texts.T("Set up"), Texts.T("Cancel")) { IsWarning = true });
    }

    /// <summary>Tells beforehand what becomes of the saves, and what the project says about the game.</summary>
    private bool AllowsXLiveLessNess()
    {
        var saves = LiveGames.SavesOf(Title, _game.Folder, _main.Paths);
        var text = Texts.T("XLiveLessNess takes the place of Games for Windows LIVE. If that service has encrypted the saves of the game, they cannot be loaded any more, and saves made with XLiveLessNess cannot be loaded once you restore the original. Achievements, friends and online play through Microsoft’s service are gone as well.") + "\n\n"
            + (saves.Count > 0 ? Texts.F("WiReWrap copies the saves first, from: {0}", string.Join(", ", saves)) : Texts.T("WiReWrap has not found the saves of this game. Please back them up yourself if you want to keep them.")) + "\n\n"
            + LiveGames.StateOf(Title) switch
            {
                LiveState.Works => Texts.T("The project lists this game as working."),
                LiveState.LosesProgress => Texts.T("According to the project, this game does not keep your progress in single-player mode with it."),
                _ => Texts.T("The project does not list this game: it may not start, or only partly work."),
            };
        return _main.Ask(new("XLiveLessNess", text, Texts.T("Set up"), Texts.T("Cancel")) { IsWarning = true });
    }

    // ---------------------------------------------------------------- a game that opens its music before its sound

    private bool _needsReDm;
    /// <summary>Whether reAL is set up, but most likely never loaded.</summary>
    public bool LacksReDm { get => _needsReDm; private set { if (Set(ref _needsReDm, value)) RaiseAll(nameof(CanTurnReDmOn), nameof(LacksReDmText)); } }
    private bool _isAdminGame, _losesInstruments;
    private string MissingInstruments => _losesInstruments ? "\n\n" + Texts.T("But instruments will be missing in the music: this game has compressed ones, which reAL cannot play yet. It is better to install the extension Union or SystemPack and to set reAL up anew, since it is then loaded without reDM.") : "";
    /// <summary>With administrator's rights, Windows passes over what is registered for the user alone.</summary>
    public bool CanTurnReDmOn => LacksReDm && !_isAdminGame;
    public string LacksReDmText => _isAdminGame
        ? Texts.T("reAL most likely stays without effect here: this game opens DirectMusic first, and Windows then loads its own DirectSound. reDM could help, but Windows starts this game with administrator rights and then ignores reDM. In the properties of the program file, turn off “Run this program as an administrator” and the compatibility mode if they are turned on.")
        : Texts.T("reAL most likely stays without effect here: this game opens DirectMusic first, and Windows then loads its own DirectSound. With reDM, reAL plays the music too and is loaded in time.") + MissingInstruments;
    public ICommand TurnReDmOn { get; }

    private bool NeedsReDm(string exe, bool isAdminGame) => Gothic.OpensMusicFirst(exe) && (isAdminGame || !HasReDm(exe));
    private bool HasReDm(string exe) => _main.Real.HasReDmServer && IsReDmOn(exe);
    private bool IsReDmOn(string exe) => RealOptions.ValueFor(RealOptions.ReDm, _main.Paths, exe) is { } on && Option.IsTrue(on);

    private async Task TurnReDmOnAsync()
    {
        var (exe, isNew) = (Exe, false);
        var ok = await Job.RunAsync(Texts.T("Turning on reDM …"), async () =>
        {
            if (!_main.Real.HasReDmServer) await _main.Real.RegisterReDmAsync(Job);
            await _main.WriteAsync(() =>
            {
                var file = OptionFile.ForGame(ComponentKind.Real, exe);
                isNew = !File.Exists(file.Path);
                file.Set(RealOptions.ReDm, "true");
                file.Save();
            });
        });
        if (ok && isNew) SetOwnRealIni(exe);
        _main.Games.Update();
        await LookAsync();
        if (ok) _main.Tell(Texts.F("reDM is turned on for {0}. Choose “Creative EAX 2” as the sound provider in the game.", Title));
    }

    private bool UsesReDm => State.Engines.HasFlag(Engines.Real) && IsReDmOn(Exe);

    /// <summary>After the last game with reDM: Windows would go on loading it for every program that plays music through DirectMusic.</summary>
    private async Task OfferReDmOffAsync()
    {
        if (!_main.Registered.IsReDmHere || _main.Games.Games.Any(g => g.UsesReDm)) return;
        if (_main.Ask(new(Texts.T("Turn off reDM for Windows too?"),
                Texts.T("No game that is set up here uses reDM any more, but it is still registered as DirectMusic for your user account. That does no harm: it passes everything on to Windows. Only keep it if a game that is not in the list uses it."),
                Texts.T("Turn off"), Texts.T("Keep")) { IsDoDefault = true })) await Job.RunAsync(Texts.T("Adjusting Windows …"), _main.Real.UnregisterReDmAsync);
    }

    private void SetOwnRealIni(string exe)
    {
        _main.Settings.SetOwn(OptionFile.PathOf(ComponentKind.Real, exe), true);
        _main.SaveSettings();
    }

    /// <summary>Settings files beside the game that would not be there without WiReWrap.</summary>
    internal List<string> OwnFiles() =>
        [.. OptionFile.Kinds.Select(k => OptionFile.PathOf(k, Exe)).Where(f => _main.Settings.IsOwn(f) && File.Exists(f))];

    /// <summary>For the original state: everything is taken back.</summary>
    private FixPlan All => new([], Fixes.Applied) { Videos = Intros.BringingBack, Compatibility = true };

    internal Task RestoreAsync() => RunAsync(Engines.None, All);

    private async Task RunAsync(Engines engines, FixPlan fixes, bool undo = false, IReadOnlyList<RecommendedSetting>? wanted = null)
    {
        if (Job.IsRunning) return;
        List<string> delete = engines == Engines.None && (State.Wanted != Engines.None || fixes.On.Count == 0) ? OwnFiles() : [];
        if (delete.Count > 0 && !_main.Ask(new(Title,
                Texts.F("Also delete the settings that WiReWrap has made for this game?\n\n{0}\n\nIf you keep them, they apply again as soon as you set up the game anew.", string.Join("\n", delete.Select(f => "• " + Path.GetFileName(f)))),
                Texts.T("Delete"), Texts.T("Keep")))) delete = [];
        var hadReDm = !engines.HasFlag(Engines.Real) && UsesReDm;
        var ok = await Job.RunAsync(JobText(engines), () => ApplyCoreAsync(engines, fixes, delete, undo, wanted), canCancel: true);
        _main.Games.Update();
        if (ok && hadReDm) await OfferReDmOffAsync();
        if (ok) _main.Tell(DoneText(engines));
    }

    private string DoneText(Engines engines)
    {
        if (!IsInstalled) return Texts.F("{0}: The original files are back in place.", Title);
        if ((engines & Engines.Sound) == 0) return Texts.F("{0} is set up ({1}).", Title, Status);
        return _eax is { IsOn: true }
            ? Texts.F("{0} is set up ({1}). EAX is turned on in {2}.", Title, Status, Path.GetFileName(_eax.File))
            : Texts.F("{0} is set up ({1}). EAX often still has to be turned on in the audio options of the game.", Title, Status);
    }

    internal string JobText(Engines engines) => engines == Engines.None ? Texts.F("Restoring {0} …", Title) : Texts.F("Setting up {0} …", Title);

    /// <summary>Brings the game's folder to the given state, after what is under way for this game.</summary>
    public Task ApplyAsync(Engines engines, bool delete = false) => Job.RunOrThrowAsync(JobText(engines), () => ApplyCoreAsync(engines, engines == Engines.None ? All : FixPlan.None, delete ? OwnFiles() : []), canCancel: true);

    /// <summary>Uses the components kept here and fetches what is missing.</summary>
    private async Task ApplyCoreAsync(Engines engines, FixPlan fixes, IReadOnlyList<string> delete, bool undo = false, IReadOnlyList<RecommendedSetting>? wanted = null)
    {
        // (bringing back what was there is always possible)
        if (!undo && (engines != Engines.None || fixes.On.Count > 0)) await CheckCompleteAsync(Exe);
        if (engines.HasFlag(Engines.Real)) await _main.EnsureAsync(ComponentKind.Real, Job);
        if (engines.HasFlag(Engines.OpenAlSoft)) await _main.EnsureAsync(ComponentKind.OpenAlSoft, Job);
        if (engines.HasFlag(Engines.RealWinmm)) await _main.EnsureWinmmAsync(Job.Stop);
        var (store, bits, exe, info, analysis, old) = (_main.Store, Analysis.Bits, Exe, _game.Info, Analysis, State.Wanted);
        engines &= Engines.Sound | Wrappers.Possible(bits);
        var (sound, hadSound) = ((engines & Engines.Sound) != 0, (old & Engines.Sound) != 0);
        VcRuntime.Check(engines, bits);
        foreach (var kind in Wrappers.Needed(engines, analysis)) await _main.EnsureAsync(kind, Job);
        foreach (var extra in Wrappers.NeededExtras(engines, analysis))
        {
            var (progress, stop) = (Job.Reporter, Job.Stop);
            await Task.Run(() => store.EnsureExtraAsync(extra, progress, stop), stop);
        }
        var (title, folder, paths, isLive) = (Title, _game.Folder, _main.Paths, engines.HasFlag(Engines.XLiveLessNess));
        if (isLive && !old.HasFlag(Engines.XLiveLessNess))
        {
            var stop = Job.Stop;
            await Task.Run(() => LiveGames.Backup(title, folder, paths, stop), stop);
            Raise(nameof(HasSavesBackup));
        }
        Job.Stop.ThrowIfCancellationRequested();
        Job.CanCancel = false;
        var before = _main.Settings.EaxBefore.ToDictionary(e => e.Key, e => e.Value);
        (string File, Dictionary<string, string>? Before)? eax = null;
        List<string> made = [];
        var (result, isDone) = (FixResult.None, false);
        try
        {
            await _main.WriteAsync(() =>
            {
                if (isLive) LiveGames.PutDefaults(store, paths);
                var files = Wrappers.Settings(exe, old, engines, store, wanted ?? []);
                var back = Wrappers.SettingsToBringBack(exe, engines).ToList();
                var isNew = files.Select(f => f.Path).Where(f => !File.Exists(f)).ToList();
                var change = new FixChange(exe, bits, fixes.On, fixes.Off, fixes.Again);
                var (edits, turned) = (change.Edits, eax);
                if (EaxSwitch.Find(exe, info) is { } s)
                {
                    IReadOnlyList<FixEdit> more = [];
                    if (!sound && before.TryGetValue(s.File, out var values)) (more, turned) = (s.Restoring(values), (s.File, null));
                    // (only when it is set up: later on the user may have turned EAX off on purpose)
                    else if (sound && !hadSound && !s.IsOn)
                    {
                        (more, var now) = s.Turning(true);
                        turned = (s.File, now);
                    }
                    // (what the list or the user wants for the same value goes first)
                    edits = [.. edits, .. more.ExceptBy(edits.Select(e => e.Where), e => e.Where)];
                }
                try
                {
                    // (for the game's own settings alone, its folder may stay locked)
                    if ((engines | old) == Engines.None && delete.Count + back.Count + files.Count == 0) Elevation.Edit(Path.GetDirectoryName(exe)!, edits, fixes.Videos);
                    else Elevation.Install(new InstallRequest(exe,
                        engines.HasFlag(Engines.Real) ? SourceFile.Of(store.RealDsound) : null,
                        engines.HasFlag(Engines.RealWinmm) ? SourceFile.Of(store.RealWinmm) : null,
                        engines.HasFlag(Engines.OpenAlSoft) ? SourceFile.Of(store.OpenAlSoft(bits)) : null)
                    {
                        Wrappers = Wrappers.Files(engines, analysis, store),
                        Marks = engines & Engines.Marks,
                        Tree = Wrappers.Tree(engines, analysis, store),
                    }, files, [.. delete.Concat(back).Select(f => Path.GetFileName(f)).Distinct(StringComparer.OrdinalIgnoreCase)], edits, fixes.Videos, _main.Settings.IsOwn);
                }
                finally { result = change.Settle(); }
                (made, eax) = (isNew, turned);
            });
            if (fixes.Compatibility) await Compatibility.RestoreAsync();
            foreach (var f in delete) _main.Settings.SetOwn(f, false);
            if (undo || engines == Engines.None && fixes.On.Count == 0) _main.Settings.Before.Remove(exe);
            else if (engines != old || !result.IsEmpty) _main.Settings.Before[exe] = old;
            _started = null;
            Failed = null;
            isDone = true;
        }
        finally
        {
            foreach (var f in made) _main.Settings.SetOwn(f, true);
            if (eax is { } e)
            {
                if (e.Before is null) _main.Settings.EaxBefore.Remove(e.File);
                else _main.Settings.EaxBefore[e.File] = e.Before;
            }
            // (a repair, or an attempt that has changed nothing, is not the change to undo)
            if (isDone && engines != old || !result.IsEmpty) Fixes.Remember(result);
            _main.SaveSettings();
            // (what the user has ticked stays for another try)
            await RefreshAsync(resetChoice: isDone);
            // (another program in the same folder uses the same files)
            await Task.WhenAll(_main.Games.Games.Where(g => g != this && g.Job.IsIdle && g.Folder.Equals(Folder, StringComparison.OrdinalIgnoreCase)).Select(g => g.RefreshAsync()));
        }
    }

    public void RefreshTexts()
    {
        Logs = [];
        Raise("");
        Fixes.Refresh();
        Intros.Refresh();
        Compatibility.Refresh();
        Parts.Refresh();
        Recommended.Refresh();
        // (the others are looked at once they are chosen)
        if (_main.Games.Selected == this) LookAsync().Go();
    }

    /// <summary>Reads anew what is in the game's folder. What the user has ticked stays, unless something else is installed now.</summary>
    private readonly SemaphoreSlim _refreshing = new(1);
    public async Task RefreshAsync(bool resetChoice = false)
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
        : Texts.T("If you did not quit it yourself, try it without what is set up here: “Restore original” brings back the original files."));

    /// <summary>After a change that is made at once, the one before it is no longer the last.</summary>
    internal void ForgetUndo(string exe)
    {
        if (_main.Settings.Before.Remove(exe)) RaiseAll(nameof(CanUndo), nameof(FailedText));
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
            if (start == _starts && IsInstalled) Failed = lasted;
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

    private async Task StartGameAsync()
    {
        var (paths, exe, folder, engines, title) = (_main.Paths, Exe, Folder, State.Engines, Title);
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
                var arguments = FileMarks.StartArguments(exe);
                // (the shell hands this program's variables on to the game; other ways to start it cannot ask for administrator's rights)
                lock (Starting)
                {
                    var variables = SoundLog.Variables(paths, exe, engines);
                    if (engines.HasFlag(Engines.Real) && _main.Registered.IsReDmHere) SoundLog.StartAfresh(paths, exe);
                    try
                    {
                        foreach (var (name, value) in variables) Environment.SetEnvironmentVariable(name, value);
                        game = Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true, WorkingDirectory = folder });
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
        // (how long the store takes until the game runs is not known)
        if (game is not null) WatchAsync(game, start).Go();
        // (what came of it is what counts when the user comes back)
        if (_started is not null && HasLastRun && _main.Games.Selected == this && (game ?? (object?)store) is not null) _main.Games.Part = GamePart.Logs;
        await LookAsync();
    }
}

/// <summary>How a part is offered for a game.</summary>
/// <param name="Why">What speaks against it.</param>
public sealed record Offer(bool IsShown, bool IsEnabled, string? Why)
{
    public bool HasWhy => Why is not null;
}

/// <summary>Lets the view ask for an offer by the name of its part.</summary>
public sealed class OfferList(GameViewModel game)
{
    public Offer this[string part] => game.OfferOf(Enum.Parse<Engines>(part));
}
