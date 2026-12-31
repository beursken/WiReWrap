using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Microsoft.Win32;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>Whose settings are shown: every game's (Game is null) or one game's.</summary>
public sealed record Scope(string Label, GameViewModel? Game);

public sealed class OptionsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly SystemIntegration _system;
    internal bool HasReDmServer => _system.ReDmRegistered;
    private int _load;
    /// <summary>Whether a redirection was turned off at the start, which the user may want back.</summary>
    private bool _hasLostRedirect;

    public Job Job { get; }
    public ComponentKind Kind { get; }
    public bool IsReal => Kind == ComponentKind.Real;
    public bool HasGlobal => OptionFile.HasGlobal(Kind);
    /// <summary>A wrapper's settings lie in a game's folder only, so there is nothing to show before one is set up.</summary>
    public bool HasScope => Scope is not null;
    public bool HasNoScope => !HasScope;
    /// <summary>
    /// Whether the side bar offers this page: once the wrapper is set up for a game. The page stays while it is open
    /// or has unsaved values, and that of reAL while it redirects sound for all of Windows, which only it can turn off.
    /// </summary>
    public bool IsInSideBar => _main.Games.Games.Any(g => (g.State.Wanted & Wrappers.EnginesOf(Kind)) != 0) || _main.CurrentPage == this || IsDirty
        || IsReal && (_hasLostRedirect || ForAllOfWindows.Count > 0);
    internal void RefreshSideBar() => Raise(nameof(IsInSideBar));
    public string NoScopeText => Texts.F("{0} is not set up for any game yet. Tick it for a game under “Games” first; its settings then appear here.", Title);
    public string Title => ComponentStore.NameOf(Kind);
    public string Intro => Kind switch
    {
        ComponentKind.DgVoodoo => Texts.T("For old games with Glide, DirectDraw or Direct3D up to 9."),
        ComponentKind.Xidi => Texts.T("For Xbox controllers in games with DirectInput or WinMM. The usual settings suit most games."),
        ComponentKind.DxWnd => Texts.T("Runs old fullscreen games in a window and works around quirks. DxWnd has far more settings than these: they stand in the file, which its own program can also write."),
        ComponentKind.DxWrapper => Texts.T("For old games with DirectDraw or Direct3D up to 9, if dgVoodoo 2 does not help."),
        ComponentKind.DDrawCompat => Texts.T("For games with DirectDraw or Direct3D 1 to 7. More settings are in the game itself: press Shift+F11 there. What you export there goes before the settings here."),
        ComponentKind.Dxvk => Texts.T("For games with Direct3D 8 or 9 on graphics cards with Vulkan 1.4, if nothing else helps."),
        ComponentKind.SpecialK => Texts.T("For games with Direct3D 10 to 12, and for older ones together with dgVoodoo 2. Special K has far more settings than these: press Ctrl+Shift+Backspace in the game to open its own window."),
        ComponentKind.Real => Texts.T("For games with DirectSound3D: EAX 1 to 4, HRTF, surround and DirectMusic."),
        _ => Texts.T("For games with OpenAL: EAX 1 to 5 and HRTF. DSOAL uses these settings too. The values for all games also apply to other programs that use OpenAL Soft."),
    };

    public ObservableCollection<Scope> Scopes { get; } = [];
    public IReadOnlyList<OptionViewModel> Options { get; private set; }
    private IReadOnlyList<OptionGroup> _allGroups;
    /// <summary>Those with something to show for the chosen scope.</summary>
    public IReadOnlyList<OptionGroup> Groups { get; private set; } = [];
    public ICommand Save { get; }
    public ICommand Discard { get; }
    public ICommand OpenFile { get; }
    public ICommand Listen { get; }

    public OptionsViewModel(MainViewModel main, ComponentKind kind)
    {
        _main = main;
        Kind = kind;
        _system = main.Registered;
        Job = new Job(main);
        FilePath = HasGlobal ? OptionFile.PathOf(kind, main.Paths) : "";
        (Options, _allGroups) = MakeOptions();
        if (HasGlobal) Scopes.Add(new Scope(Texts.T("All games"), null));
        _scope = Scopes.FirstOrDefault();
        Save = new Command(() => SaveAsync().Go(), () => IsDirty && Job.IsIdle && Options.All(o => o.Error is null));
        Discard = new Command(() => Load(), () => IsDirty && Job.IsIdle);
        OpenFile = new Command(() => main.Open(FilePath), () => _exists);
        Listen = new Command(() => ListenAsync().Go(), () => Job.IsIdle);
        Load();
    }

    private (IReadOnlyList<OptionViewModel>, IReadOnlyList<OptionGroup>) MakeOptions()
    {
        OptionViewModel[] options = [.. OptionFile.OptionsOf(Kind).Select(o => new OptionViewModel(this, o))];
        return (options, [.. options.GroupBy(o => o.Group).Select(g => new OptionGroup(g.Key, [.. g]))]);
    }

    /// <summary>Not after each change: an option would move away while it is being set.</summary>
    private void Arrange()
    {
        Relate();
        foreach (var g in _allGroups) g.Arrange(Scope?.Game is not null, IsOnlyChanged);
        OptionGroup[] shown = [.. _allGroups.Where(g => g.Main.Count + g.More.Count > 0)];
        if (shown.SequenceEqual(Groups)) return;
        Groups = shown;
        RaiseAll(nameof(Groups), nameof(IsNothingChanged));
    }

    /// <summary>
    /// After a change of language. The options are made anew, since a list that changes its labels under an open
    /// editor would write into the setting; what has not been saved yet is carried over.
    /// </summary>
    public void RefreshTexts()
    {
        var (old, oldGroups) = (Options, _allGroups);
        var game = Scope?.Game;
        (Options, _allGroups) = MakeOptions();
        for (var i = 0; i < old.Count; i++) Options[i].TakeFrom(old[i]);
        for (var i = 0; i < oldGroups.Count; i++) _allGroups[i].IsOpen = oldGroups[i].IsOpen;
        if (HasGlobal) Scopes[0] = new Scope(Texts.T("All games"), null);
        _scope = Scopes.FirstOrDefault(s => s.Game == game) ?? Scopes.FirstOrDefault();
        Arrange();
        Raise("");
    }

    private Scope? _scope;
    public Scope? Scope
    {
        get => _scope;
        set
        {
            if (value is not null && value != _scope) ShowAsync(value).Go();
        }
    }

    /// <summary>What was changed is saved first. If that fails, it stays in view, or it would be lost.</summary>
    private async Task ShowAsync(Scope scope)
    {
        if (IsDirty && !await SaveAsync())
        {
            if (Options.FirstOrDefault(o => o.HasError) is { } wrong)
                _main.Tell(Texts.F("{0} still shows the settings for “{1}”, because they could not be saved: {2}: {3}", Title, Scope?.Label, wrong.Title, wrong.Error), true);
            // (a list that has just been clicked does not look again by itself)
            await System.Windows.Threading.Dispatcher.Yield();
            Raise(nameof(Scope));
            return;
        }
        // (meanwhile the game may have been taken off the list)
        if (!Scopes.Contains(scope)) return;
        Set(ref _scope, scope, nameof(Scope));
        Load();
    }

    public void Show(GameViewModel g) => Scope = Scopes.FirstOrDefault(s => s.Game == g) ?? Scopes.FirstOrDefault();

    public void RefreshScopes()
    {
        var exe = Scope?.Game?.Exe;
        var dirty = IsDirty;
        while (Scopes.Count > (HasGlobal ? 1 : 0)) Scopes.RemoveAt(Scopes.Count - 1);
        foreach (var g in _main.Games.Games.Where(IsOffered).OrderBy(g => g.Title))
            Scopes.Add(new Scope(g.Label, g));
        // (a game may have another program by now, and what was set up for the former one an entry of its own)
        _scope = Scopes.FirstOrDefault(s => s.Game is not null && s.Game.Exe == exe) ?? Scopes.FirstOrDefault(s => PathOf(s) == FilePath) ?? Scopes.FirstOrDefault();
        RaiseAll(nameof(Scope), nameof(HasScope), nameof(HasNoScope), nameof(HasOptions), nameof(IsNothingChanged));
        var isSame = Scope is { } now && PathOf(now) == FilePath;
        if (!dirty || !isSame) Load(keepEdits: dirty && exe is not null && Scope?.Game?.Exe == exe);
        // (what is set up for the game decides on what does something)
        else Relate();
    }

    private string PathOf(Scope s) => s.Game is { } g ? OptionFile.PathOf(Kind, g.Exe) : OptionFile.PathOf(Kind, _main.Paths);

    private bool IsOffered(GameViewModel g) => Kind switch
    {
        ComponentKind.Real => g.Is32Bit,
        ComponentKind.OpenAlSoft => g.CanUseOpenAl,
        ComponentKind.DgVoodoo => g.HasDgVoodoo,
        ComponentKind.DxWnd => g.HasDxWnd,
        ComponentKind.DxWrapper => g.HasDxWrapper,
        ComponentKind.DDrawCompat => g.HasDDrawCompat,
        ComponentKind.Dxvk => g.HasDxvk,
        ComponentKind.SpecialK => g.HasSpecialK,
        _ => g.HasXidi,
    };

    private bool _isDirty;
    public bool IsDirty { get => _isDirty; private set => Set(ref _isDirty, value); }
    public string FilePath { get; private set; }
    private bool _exists;

    private bool _isLoaded;
    /// <summary>False for the moment in which the file is read, so that nothing is typed into values about to be replaced.</summary>
    public bool IsLoaded { get => _isLoaded; private set => Set(ref _isLoaded, value); }
    private bool _isUnreadable;
    /// <summary>Another program holds the file. It is tried again until it can be read.</summary>
    public bool IsUnreadable { get => _isUnreadable; private set { if (Set(ref _isUnreadable, value)) RaiseAll(nameof(HasOptions), nameof(IsNothingChanged)); } }
    public bool HasOptions => HasScope && !IsUnreadable;
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <param name="keepEdits">What is not saved yet stays, after the file was changed elsewhere in the program.</param>
    public void Load(bool keepEdits = false) => (Loading = LoadAsync(keepEdits)).Go();

    private async Task LoadAsync(bool keepEdits)
    {
        var id = ++_load;
        var (kind, paths, exe) = (Kind, _main.Paths, Scope?.Game?.Exe);
        if (exe is null && !HasGlobal)
        {
            FilePath = "";
            Raise(nameof(FilePath));
            foreach (var o in Options) o.Load(null, null);
            Arrange();
            _exists = false;
            Changed();
            IsLoaded = IsUnreadable = false;
            return;
        }
        var path = FilePath = exe is null ? OptionFile.PathOf(kind, paths) : OptionFile.PathOf(kind, exe);
        Raise(nameof(FilePath));
        IsLoaded = false;
        var (file, global, exists) = await Task.Run(() =>
        {
            try { return (new OptionFile(kind, path), exe is null || !HasGlobal ? null : OptionFile.Global(kind, paths), File.Exists(path)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ErrorLog.Note(e, "Reading " + path);
                return ((OptionFile?)null, (OptionFile?)null, true);
            }
        });
        if (id != _load) return;
        IsUnreadable = file is null;
        if (file is null)
        {
            // (what is in view may be another game's)
            if (!keepEdits) foreach (var o in Options) o.Load(null, null);
            Changed();
            LoadAgainAsync(id, keepEdits).Go();
            return;
        }
        var edited = keepEdits ? Options.Where(o => o.IsDirty).Select(o => (Option: o, o.Value)).ToList() : [];
        foreach (var o in Options) o.Load(file.Get(o.Option), global?.Get(o.Option));
        foreach (var (option, value) in edited) option.Value = value;
        _exists = exists;
        Changed();
        IsLoaded = true;
        Arrange();
        CommandManager.InvalidateRequerySuggested();
    }

    private async Task LoadAgainAsync(int id, bool keepEdits)
    {
        await Task.Delay(TimeSpan.FromSeconds(2));
        if (id == _load) Load(keepEdits);
    }

    internal Computer? Pc => _main.Computer.Info;
    internal void RefreshComputer()
    {
        foreach (var o in Options) o.RefreshComputer();
        Relate();
    }

    /// <summary>What does nothing with the present choice disappears, and comes back once it does.</summary>
    private void Relate()
    {
        var values = Options.ToDictionary(o => o.Option, o => o.Current);
        var relevance = new Relevance(Kind, o => values[o], Pc, Scope?.Game?.State.Engines ?? Engines.None);
        foreach (var o in Options) o.WhyIdle = relevance.WhyIdle(o.Option);
        foreach (var g in _allGroups) g.Refresh();
    }

    /// <summary>Where files for this setting lie already, or null.</summary>
    internal string? FolderFor(Option o) => Kind == ComponentKind.OpenAlSoft && o.Section == "decoder" && _main.Store.Folder(Kind) is { } f && Path.Combine(f, "presets") is var p && Directory.Exists(p) ? p : null;
    internal void Open(string address) => _main.Open(address);

    /// <summary>A file that came with a component goes with its next version, so the setting gets a copy that stays.</summary>
    internal string? Lasting(string file)
    {
        if (!GameScanner.IsIn(file, _main.Paths.ComponentsDir)) return file;
        try
        {
            var copy = Path.Combine(_main.Paths.DecodersDir, Path.GetFileName(file));
            Directory.CreateDirectory(_main.Paths.DecodersDir);
            File.Copy(file, copy, true);
            return copy;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _main.Fail(e, "Copying " + file);
            return null;
        }
    }

    internal void Changed()
    {
        IsDirty = Options.Any(o => o.IsDirty);
        Relate();
        RaiseAll(nameof(OnlyChangedText), nameof(CanShowOnlyChanged));
    }

    private bool _isOnlyChanged;
    /// <summary>Whether only options are shown that differ from the default. One that is reset stays until the view is made anew.</summary>
    public bool IsOnlyChanged
    {
        get => _isOnlyChanged;
        set
        {
            if (!Set(ref _isOnlyChanged, value)) return;
            Arrange();
            RaiseAll(nameof(CanShowOnlyChanged), nameof(HasMoreThanOptions), nameof(IsNothingChanged));
        }
    }
    public string OnlyChangedText => Texts.F("Show changed options only ({0})", Options.Count(o => o.IsSet));
    public bool CanShowOnlyChanged => IsOnlyChanged || Options.Any(o => o.IsSet);
    public bool IsNothingChanged => IsOnlyChanged && HasOptions && Groups.Count == 0;
    /// <summary>What reAL offers besides its options.</summary>
    public bool HasMoreThanOptions => IsReal && !IsOnlyChanged;

    internal async Task<bool> SaveAsync()
    {
        var (kind, path, store, game) = (Kind, FilePath, _main.Store, Scope?.Game);
        if (path.Length == 0 || Options.Any(o => o.HasError)) return false;
        var isNew = false;
        var changes = Options.Where(o => o.IsDirty).Select(o => (o.Option, o.Value)).ToList();
        if (!await Job.RunAsync(Texts.T("Saving …"), () => _main.WriteAsync(() =>
        {
            // (read anew: a profile may have been written into it meanwhile)
            var file = new OptionFile(kind, path, store.Template(kind));
            foreach (var (option, value) in changes) file.Set(option, value);
            isNew = !File.Exists(path);
            file.Save();
        }))) return false;
        if (isNew && game is not null)
        {
            _main.Settings.SetOwn(path, true);
            _main.SaveSettings();
        }
        // (another game's settings may be shown by now)
        if (path == FilePath)
        {
            Load();
            await Loading;
        }
        _main.Tell(Texts.F("Saved in {0}. The change takes effect the next time the game starts.", path));
        return true;
    }

    // ---------------------------------------------------------------- reAL only

    private Task ListenAsync() => Job.RunAsync(Texts.T("Starting listening test …"), async () =>
    {
        await _main.EnsureAsync(ComponentKind.Real, Job);
        _main.Open(Path.Combine(_main.Store.Folder(ComponentKind.Real)!, "listen.exe"));
    });

    public bool ComRedirect
    {
        get => IsReal && _system.ComRedirected;
        set => SystemAsync(() => _system.SetComRedirect(value, value ? _main.Store.RealDsound : ""), value).Go();
    }

    public bool ReDmServer
    {
        get => IsReal && _system.ReDmRegistered;
        set => SystemAsync(() => _system.SetReDm(value, value ? _main.Store.RealDsound : ""), value).Go();
    }

    private async Task SystemAsync(Action change, bool needsReal)
    {
        await Job.RunAsync(Texts.T("Adjusting Windows …"), async () =>
        {
            if (needsReal) await _main.EnsureAsync(ComponentKind.Real, Job);
            await _main.WriteAsync(change);
        });
        RefreshSystem();
    }

    /// <summary>The same for a game that needs it, as part of a job of that game.</summary>
    internal async Task RegisterReDmAsync(Job job)
    {
        await _main.EnsureAsync(ComponentKind.Real, job);
        await _main.WriteAsync(() => _system.SetReDm(true, _main.Store.RealDsound));
        RefreshSystem();
    }

    /// <summary>The other way round, once no game needs it any more.</summary>
    internal async Task UnregisterReDmAsync()
    {
        await _main.WriteAsync(() => _system.SetReDm(false, ""));
        RefreshSystem();
    }

    private void RefreshSystem()
    {
        RaiseAll(nameof(ComRedirect), nameof(ReDmServer));
        _main.Games.RefreshRestoreAll();
        _main.RefreshSideBar();
    }

    /// <summary>What is set here for all of Windows, by its label.</summary>
    public IReadOnlyList<string> ForAllOfWindows
    {
        get
        {
            var list = new List<string>();
            if (_system.IsRedirectedHere) list.Add(Texts.T("Redirect DirectSound over COM to reAL"));
            if (_system.IsReDmHere) list.Add(Texts.T("Redirect DirectMusic to reDM"));
            return list;
        }
    }

    internal async Task RestoreSystemAsync()
    {
        try { await _main.WriteAsync(_system.RemoveAll); }
        finally { RefreshSystem(); }
    }

    /// <summary>At the start: a redirection to a file that is gone would leave programs without sound, and a game may have kept a copy from being updated.</summary>
    public async Task CheckSystemAsync()
    {
        var (sound, music) = (false, false);
        await _main.WriteAsync(() => (sound, music) = _system.RemoveDead());
        if (_main.Store.InstalledVersion(ComponentKind.Real) is not null) await RefreshSystemCopiesAsync();
        if (!sound && !music) return;
        _hasLostRedirect = true;
        RefreshSystem();
        var names = new[] { sound ? Texts.T("Redirect DirectSound over COM to reAL") : null, music ? Texts.T("Redirect DirectMusic to reDM") : null }.OfType<string>();
        _main.Tell(Texts.T("This is turned off again, because the file for it was gone and programs could have been left without sound. You can turn it on again under “reAL”.") + "\n" + string.Join("\n", names.Select(n => "• " + n)), true);
    }

    public Task RefreshSystemCopiesAsync() => _main.WriteAsync(() => _system.Refresh(_main.Store.RealDsound));
}

/// <summary>Options that belong together. What is rarely needed is folded up at the end, unless it is set.</summary>
public sealed class OptionGroup(string name, IReadOnlyList<OptionViewModel> all) : ObservableObject
{
    public string Name => name;
    public IReadOnlyList<OptionViewModel> Main { get; private set; } = [];
    public IReadOnlyList<OptionViewModel> More { get; private set; } = [];
    /// <summary>Whether anything in it does something at the moment.</summary>
    public bool IsShown => HasMore || Main.Any(o => o.IsShown);
    public bool HasMore => More.Any(o => o.IsShown);
    public string MoreText => Texts.F("More options ({0})", More.Count(o => o.IsShown));
    /// <summary>
    /// About how high it is while folded up: a check box needs less than a field under its title. It stays when options
    /// come and go, or the cards would change sides under the hand.
    /// </summary>
    public int Weight { get; private set; }

    internal void Refresh() => RaiseAll(nameof(IsShown), nameof(HasMore), nameof(MoreText));

    private bool _isOpen;
    /// <summary>It stays open as long as something in it is wrong: nobody would see why nothing can be saved.</summary>
    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            _isOpen = value || More.Any(o => o.HasError);
            Raise(nameof(IsOpen));
        }
    }

    internal void Arrange(bool forGame, bool onlyChanged)
    {
        var shown = all.Where(o => onlyChanged ? o.IsSet : forGame || !o.Option.PerGameOnly).ToLookup(o => o.Option.Advanced && !o.IsSet);
        if (!shown[false].SequenceEqual(Main) || !shown[true].SequenceEqual(More))
        {
            (Main, More) = ([.. shown[false]], [.. shown[true]]);
            RaiseAll(nameof(Main), nameof(More));
        }
        Refresh();
        Weight = !IsShown ? 0 : 2 + Main.Where(o => o.IsShown).Sum(o => o.IsFlag ? 2 : 3) + (HasMore ? 2 : 0);
        Raise(nameof(Weight));
    }
}

public sealed class OptionViewModel(OptionsViewModel owner, Option option) : ObservableObject
{
    private string? _saved, _inherited;
    private Computer? Pc => owner.Pc;

    public Option Option => option;
    public string Group { get; } = Texts.T(option.Group);
    public string Title { get; } = Texts.T(option.Title);
    /// <summary>What screen readers call the entry in the list.</summary>
    public override string ToString() => Title;
    public string Help { get; } = Texts.T(option.Help);
    /// <summary>A check box bears its title itself.</summary>
    public bool IsFlag => option.Type == OptionType.Bool;
    public bool HasTitleAbove => !IsFlag;
    public bool HasHelp => option.Help.Length > 0;
    private readonly IReadOnlyList<Choice> _choices = [.. option.Choices.Select(c => c with { Label = Texts.T(c.Label) })];
    /// <summary>What this computer can do, and what is set all the same.</summary>
    public IReadOnlyList<Choice> Choices { get; private set; } = [];
    public IEnumerable<string> Labels => Choices.Select(c => c.Label);

    /// <summary>What on this computer speaks against the setting.</summary>
    private string? Obstacle => Suitability.Of(option, Pc);
    /// <summary>(What is set can always be taken back.)</summary>
    public bool IsPossible => IsSet || _saved is not null || Obstacle is null;
    public string? Limit => Obstacle ?? Suitability.WhyFewer(owner.Kind, option, Pc) ?? WhyIdle;
    public bool HasLimit => Limit is not null;

    private string? _whyIdle;
    private bool _wasShown = true;
    /// <summary>Why it does nothing at the moment, or null.</summary>
    internal string? WhyIdle
    {
        get => _whyIdle;
        set
        {
            var same = value == _whyIdle;
            _whyIdle = value;
            // (asked for all options with each key that is pressed)
            if (same && IsShown == _wasShown) return;
            _wasShown = IsShown;
            RaiseAll(nameof(IsShown), nameof(Limit), nameof(HasLimit), nameof(SpokenHelp));
        }
    }
    /// <summary>(What is set stays in view, with the reason why it does nothing.)</summary>
    public bool IsShown => WhyIdle is null || IsSet || IsDirty;

    public string? LinkText => option.Link is { } l ? Texts.T(l.Text) : null;
    public bool HasLink => option.Link is not null;
    public ICommand OpenLink => new Command(() => owner.Open(option.Link!.Value.Address));

    private void FitChoices()
    {
        Choice[] possible = [.. _choices.Where(c => Suitability.IsPossible(owner.Kind, option, c.Value, Pc) || option.Same(c.Value, Current))];
        if (possible.SequenceEqual(Choices)) return;
        Choices = possible;
        RaiseAll(nameof(Choices), nameof(Picked));
    }

    internal void RefreshComputer()
    {
        FitChoices();
        RaiseAll(nameof(IsPossible), nameof(Limit), nameof(HasLimit), nameof(SpokenHelp));
    }

    /// <summary>Which editor the view shows.</summary>
    public string Editor => option.Type switch
    {
        OptionType.Bool => "Bool",
        OptionType.Choice => "Choice",
        OptionType.File or OptionType.Folder when option.Editable => "EditablePath",
        OptionType.File or OptionType.Folder => "Path",
        _ when option.Editable => "Editable",
        OptionType.Number when option.Integer => "Number",
        _ => "Text",
    };

    public ICommand Reset => new Command(() => Value = null);
    /// <summary>Changes a whole number by the parameter.</summary>
    public ICommand Step => new Command(by => Value = option.StepFrom(Current, Convert.ToInt32(by)));
    public ICommand Browse => new Command(BrowseNow);

    /// <summary>The value for the file; null leaves the setting to what holds without it.</summary>
    private string? _value;
    public string? Value
    {
        get => _value;
        set
        {
            if (value is not null && option.Same(value, Fallback)) value = null;
            (_value, _isEmptied) = (value, false);
            // (only something missing is added: the list must not change under the hand that picks from it)
            if (_choices.Count > 0 && !Choices.Any(c => option.Same(c.Value, Current))) FitChoices();
            Error = value is null ? null : option.Validate(value);
            RaiseAll(nameof(Value), nameof(IsSet), nameof(IsOn), nameof(Picked), nameof(Text), nameof(Error), nameof(HasError), nameof(SpokenHelp), nameof(IsPossible));
            owner.Changed();
        }
    }

    public bool IsSet => _value is not null;
    public bool IsDirty => _value != _saved;
    public string? Error { get; private set; }
    public bool HasError => Error is not null;
    /// <summary>What screen readers say to the value: what is wrong with it, or else what it does.</summary>
    public string SpokenHelp => Error ?? (Limit is { } l ? $"{Help} {l}" : Help);
    private string Fallback => _inherited ?? option.Default;
    internal string Current => _value ?? Fallback;

    public string DefaultText => Texts.F(owner.Scope?.Game is null || !owner.HasGlobal ? Texts.Mark("Reset to the default: {0}") : Texts.Mark("Reset to the value for all games: {0}"),
        option.LabelOf(Fallback) is { Length: > 0 } l ? l : Texts.T("empty"));

    public bool IsOn { get => Option.IsTrue(Current); set => Value = value ? "true" : "false"; }

    public Choice? Picked
    {
        get => Choices.FirstOrDefault(c => option.Same(c.Value, Current));
        set { if (value is not null) Value = value.Value; }
    }

    /// <summary>What a text field shows: a choice by its label, anything else as it is.</summary>
    public string Text
    {
        get => _isEmptied ? "" : option.LabelOf(Current);
        set
        {
            var t = value ?? "";
            Value = Choices.FirstOrDefault(c => c.Label.Equals(t, StringComparison.CurrentCultureIgnoreCase))?.Value ?? t;
            _isEmptied = t.Length == 0;
        }
    }

    /// <summary>Whether the user has just emptied the field: the default must not fill it again before something else is typed.</summary>
    private bool _isEmptied;

    /// <summary>The field is left: it shows again what holds.</summary>
    internal void EndTyping()
    {
        if (!_isEmptied) return;
        _isEmptied = false;
        Raise(nameof(Text));
    }

    public void Load(string? value, string? inherited)
    {
        _inherited = inherited;
        // (the default written out changes nothing, unless it stands against the value for all games)
        if (value is not null && !(owner.HasGlobal && owner.Scope?.Game is not null) && option.Same(value, option.Default)) value = null;
        _value = _saved = value;
        _isEmptied = false;
        Error = null;
        FitChoices();
        RaiseAll(nameof(IsPossible), nameof(IsSet), nameof(IsOn), nameof(Picked), nameof(Text), nameof(Error), nameof(HasError), nameof(SpokenHelp), nameof(DefaultText));
    }

    /// <summary>The state of the same option in another language.</summary>
    internal void TakeFrom(OptionViewModel other)
    {
        Load(other._saved, other._inherited);
        _value = other._value;
        FitChoices();
        Error = _value is null ? null : option.Validate(_value);
    }

    private void BrowseNow()
    {
        if (option.Type == OptionType.Folder)
        {
            var d = new OpenFolderDialog { Title = Title };
            if (d.ShowDialog() == true) Value = d.FolderName;
        }
        else
        {
            var d = new OpenFileDialog { Title = Title, Filter = Texts.T(option.Filter), InitialDirectory = owner.FolderFor(option) ?? "" };
            if (d.ShowDialog() == true && owner.Lasting(d.FileName) is { } file) Value = file;
        }
    }
}
