using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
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
    private int _load;

    public Job Job { get; }
    public ComponentKind Kind { get; }
    public bool IsReal => Kind == ComponentKind.Real;
    public bool HasGlobal => OptionFile.HasGlobal(Kind);
    /// <summary>A wrapper's settings lie in a game's folder only, so there is nothing to show before one is set up.</summary>
    public bool HasScope => Scope is not null;
    public bool HasNoScope => !HasScope;
    public string NoScopeText => Texts.F("{0} is not set up for any game yet. Tick it for a game under “Games” first; its settings then appear here.", Title);
    public string Title => ComponentStore.NameOf(Kind);
    public string Intro => Kind switch
    {
        ComponentKind.DgVoodoo => Texts.T("For old games with Glide, DirectDraw or Direct3D up to 9."),
        ComponentKind.Xidi => Texts.T("For Xbox controllers in games with DirectInput or WinMM. The usual settings suit most games."),
        ComponentKind.DxWnd => Texts.T("Runs old fullscreen games in a window and works around quirks. DxWnd has far more settings than these: they stand in the file, which its own program can also write."),
        ComponentKind.DxWrapper => Texts.T("For old games with DirectDraw or Direct3D up to 9, if dgVoodoo 2 does not help. With DDrawCompat, only the settings under “Compatibility” and “Log” take effect."),
        ComponentKind.Real => Texts.T("For games with DirectSound3D: EAX 1 to 4, HRTF, surround and DirectMusic."),
        _ => Texts.T("For games with OpenAL: EAX 1 to 5 and HRTF. DSOAL uses these settings too. The values for all games also apply to other programs that use OpenAL Soft."),
    };

    public ObservableCollection<Scope> Scopes { get; } = [];
    public IReadOnlyList<OptionViewModel> Options { get; private set; }
    public ICollectionView View { get; private set; }
    public ICommand Save { get; }
    public ICommand Discard { get; }
    public ICommand OpenFile { get; }
    public ICommand Listen { get; }

    public OptionsViewModel(MainViewModel main, ComponentKind kind)
    {
        _main = main;
        Kind = kind;
        _system = new SystemIntegration(main.Paths);
        Job = new Job(main);
        FilePath = HasGlobal ? OptionFile.PathOf(kind, main.Paths) : "";
        (Options, View) = MakeOptions();
        if (HasGlobal) Scopes.Add(new Scope(Texts.T("All games"), null));
        _scope = Scopes.FirstOrDefault();
        Save = new Command(() => SaveAsync().Go(), () => IsDirty && Job.IsIdle && Options.All(o => o.Error is null));
        Discard = new Command(() => Load(), () => IsDirty && Job.IsIdle);
        OpenFile = new Command(() => main.Open(FilePath), () => _exists);
        Listen = new Command(() => ListenAsync().Go(), () => Job.IsIdle);
        Load();
    }

    private (IReadOnlyList<OptionViewModel>, ICollectionView) MakeOptions()
    {
        OptionViewModel[] options = [.. OptionFile.OptionsOf(Kind).Select(o => new OptionViewModel(this, o))];
        var view = CollectionViewSource.GetDefaultView(options);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(OptionViewModel.Group)));
        view.Filter = o => o is OptionViewModel v && (ShowAdvanced || !v.Option.Advanced || v.IsSet) && (!v.Option.PerGameOnly || Scope?.Game is not null);
        return (options, view);
    }

    /// <summary>
    /// After a change of language. The options are made anew, since a list that changes its labels under an open
    /// editor would write into the setting; what has not been saved yet is carried over.
    /// </summary>
    public void RefreshTexts()
    {
        var old = Options;
        var game = Scope?.Game;
        (Options, View) = MakeOptions();
        for (var i = 0; i < old.Count; i++) Options[i].TakeFrom(old[i]);
        if (HasGlobal) Scopes[0] = new Scope(Texts.T("All games"), null);
        _scope = Scopes.FirstOrDefault(s => s.Game == game) ?? Scopes.FirstOrDefault();
        View.Refresh();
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
            Scopes.Add(new Scope(_main.Games.Games.Count(x => x.Title == g.Title) > 1 ? $"{g.Title} ({g.Folder})" : g.Title, g));
        // (a game may have another program by now, and what was set up for the former one an entry of its own)
        _scope = Scopes.FirstOrDefault(s => s.Game is not null && s.Game.Exe == exe) ?? Scopes.FirstOrDefault(s => PathOf(s) == FilePath) ?? Scopes.FirstOrDefault();
        RaiseAll(nameof(Scope), nameof(HasScope), nameof(HasNoScope));
        var isSame = Scope is { } now && PathOf(now) == FilePath;
        if (!dirty || !isSame) Load(keepEdits: dirty && exe is not null && Scope?.Game?.Exe == exe);
    }

    private string PathOf(Scope s) => s.Game is { } g ? OptionFile.PathOf(Kind, g.Exe) : OptionFile.PathOf(Kind, _main.Paths);

    private bool IsOffered(GameViewModel g) => Kind switch
    {
        ComponentKind.Real => g.Is32Bit,
        ComponentKind.OpenAlSoft => g.CanUseOpenAl,
        ComponentKind.DgVoodoo => g.HasDgVoodoo,
        ComponentKind.DxWnd => g.HasDxWnd,
        ComponentKind.DxWrapper => g.HasDxWrapper,
        _ => g.HasXidi,
    };

    private bool _showAdvanced;
    public bool ShowAdvanced { get => _showAdvanced; set { if (Set(ref _showAdvanced, value)) View.Refresh(); } }

    private bool _isDirty;
    public bool IsDirty { get => _isDirty; private set => Set(ref _isDirty, value); }
    public string FilePath { get; private set; }
    private bool _exists;

    private bool _isLoaded;
    /// <summary>False for the moment in which the file is read, so that nothing is typed into values about to be replaced.</summary>
    public bool IsLoaded { get => _isLoaded; private set => Set(ref _isLoaded, value); }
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
            _exists = false;
            Changed();
            IsLoaded = false;
            return;
        }
        var path = FilePath = exe is null ? OptionFile.PathOf(kind, paths) : OptionFile.PathOf(kind, exe);
        Raise(nameof(FilePath));
        IsLoaded = false;
        var (file, global, exists) = await Task.Run(() => (new OptionFile(kind, path), exe is null || !HasGlobal ? null : OptionFile.Global(kind, paths), File.Exists(path)));
        if (id != _load) return;
        var edited = keepEdits ? Options.Where(o => o.IsDirty).Select(o => (Option: o, o.Value)).ToList() : [];
        foreach (var o in Options) o.Load(file.Get(o.Option), global?.Get(o.Option));
        foreach (var (option, value) in edited) option.Value = value;
        _exists = exists;
        Changed();
        IsLoaded = true;
        View.Refresh();
        CommandManager.InvalidateRequerySuggested();
    }

    internal void Changed() => IsDirty = Options.Any(o => o.IsDirty);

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

    private void RefreshSystem()
    {
        RaiseAll(nameof(ComRedirect), nameof(ReDmServer));
        _main.Games.RefreshRestoreAll();
    }

    /// <summary>What is set here for all of Windows, by its label.</summary>
    internal IReadOnlyList<string> ForAllOfWindows
    {
        get
        {
            var list = new List<string>();
            if (_system.IsRedirectedHere) list.Add(Texts.T("Redirect DirectSound over COM to reAL"));
            if (_system.ReDmRegistered) list.Add(Texts.T("Register reDM as DirectMusic"));
            return list;
        }
    }

    internal async Task RestoreSystemAsync()
    {
        try { await _main.WriteAsync(_system.RemoveAll); }
        finally { RefreshSystem(); }
    }

    /// <summary>At the start: a redirection to a file that is gone would leave programs without sound.</summary>
    internal async Task CheckSystemAsync()
    {
        var isDead = false;
        await _main.WriteAsync(() => isDead = _system.RemoveDeadRedirect());
        if (!isDead) return;
        RefreshSystem();
        _main.Tell(Texts.T("The redirection of DirectSound over COM is turned off again: its file was gone, and programs could have been left without sound. You can turn it on again under “reAL”."), true);
    }

    public Task RefreshSystemCopiesAsync() => _main.WriteAsync(() => _system.Refresh(_main.Store.RealDsound));
}

public sealed class OptionViewModel(OptionsViewModel owner, Option option) : ObservableObject
{
    private string? _saved, _inherited;

    public Option Option => option;
    public string Group { get; } = Texts.T(option.Group);
    public string Title { get; } = Texts.T(option.Title);
    /// <summary>What screen readers call the entry in the list.</summary>
    public override string ToString() => Title;
    public string Help { get; } = Texts.T(option.Help);
    public bool HasHelp => option.Help.Length > 0;
    public IReadOnlyList<Choice> Choices { get; } = [.. option.Choices.Select(c => c with { Label = Texts.T(c.Label) })];
    public IEnumerable<string> Labels => Choices.Select(c => c.Label);

    /// <summary>Which editor the view shows.</summary>
    public string Editor => option.Type switch
    {
        OptionType.Bool => "Bool",
        OptionType.Choice => "Choice",
        OptionType.File or OptionType.Folder when option.Editable => "EditablePath",
        OptionType.File or OptionType.Folder => "Path",
        _ when option.Editable => "Editable",
        _ => "Text",
    };

    public ICommand Reset => new Command(() => Value = null);
    public ICommand Browse => new Command(BrowseNow);

    /// <summary>The value for the file; null leaves the setting to what holds without it.</summary>
    private string? _value;
    public string? Value
    {
        get => _value;
        set
        {
            if (value is not null && Same(value, Fallback)) value = null;
            _value = value;
            Error = value is null ? null : option.Validate(value);
            RaiseAll(nameof(Value), nameof(IsSet), nameof(IsOn), nameof(Picked), nameof(Text), nameof(Error), nameof(HasError), nameof(SpokenHelp));
            owner.Changed();
        }
    }

    public bool IsSet => _value is not null;
    public bool IsDirty => _value != _saved;
    public string? Error { get; private set; }
    public bool HasError => Error is not null;
    /// <summary>What screen readers say to the value: what is wrong with it, or else what it does.</summary>
    public string SpokenHelp => Error ?? Help;
    private string Fallback => _inherited ?? option.Default;
    private string Current => _value ?? Fallback;

    public string DefaultText => Texts.F(owner.Scope?.Game is null || !owner.HasGlobal ? Texts.Mark("Reset to the default: {0}") : Texts.Mark("Reset to the value for all games: {0}"),
        LabelOf(Fallback) is { Length: > 0 } l ? l : Texts.T("empty"));

    public bool IsOn { get => IsTrue(Current); set => Value = value ? "true" : "false"; }

    public Choice? Picked
    {
        get => Choices.FirstOrDefault(c => Same(c.Value, Current));
        set { if (value is not null) Value = value.Value; }
    }

    /// <summary>What a text field shows: a choice by its label, anything else as it is.</summary>
    public string Text
    {
        get => LabelOf(Current);
        set
        {
            var t = value ?? "";
            Value = Choices.FirstOrDefault(c => c.Label.Equals(t, StringComparison.CurrentCultureIgnoreCase))?.Value ?? t;
        }
    }

    public void Load(string? value, string? inherited)
    {
        _inherited = inherited;
        _value = _saved = value;
        Error = null;
        RaiseAll(nameof(IsSet), nameof(IsOn), nameof(Picked), nameof(Text), nameof(Error), nameof(HasError), nameof(SpokenHelp), nameof(DefaultText));
    }

    /// <summary>The state of the same option in another language.</summary>
    internal void TakeFrom(OptionViewModel other)
    {
        Load(other._saved, other._inherited);
        _value = other._value;
        Error = _value is null ? null : option.Validate(_value);
    }

    private string LabelOf(string v) => option.Type == OptionType.Bool ? IsTrue(v) ? Texts.T("On") : Texts.T("Off") : Choices.FirstOrDefault(c => Same(c.Value, v))?.Label ?? v;
    private bool Same(string a, string b) => option.Type == OptionType.Bool ? IsTrue(a) == IsTrue(b) : a.Equals(b, StringComparison.OrdinalIgnoreCase);
    private static bool IsTrue(string v) => v.ToLowerInvariant() is "true" or "1" or "yes" or "on";

    private void BrowseNow()
    {
        if (option.Type == OptionType.Folder)
        {
            var d = new OpenFolderDialog { Title = Title };
            if (d.ShowDialog() == true) Value = d.FolderName;
        }
        else
        {
            var d = new OpenFileDialog { Title = Title, Filter = Texts.T(option.Filter) };
            if (d.ShowDialog() == true) Value = d.FileName;
        }
    }
}
