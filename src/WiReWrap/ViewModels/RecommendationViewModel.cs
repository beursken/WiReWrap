using System.IO;
using System.Windows.Input;
using Microsoft.Win32;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>What is recommended for a game, or what a file somebody has passed on contains, shown on the page of the game.</summary>
public sealed class RecommendationViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly GameViewModel _game;
    private readonly GameInfo? _info;
    /// <summary>From a file somebody has passed on.</summary>
    public Recommendation? Loaded { get; private set; }

    public ICommand Take { get; }
    public ICommand OpenSource { get; }
    public ICommand Save { get; }
    public ICommand Load { get; }
    public ICommand Discard { get; }
    public ICommand Tell { get; }

    public RecommendationViewModel(MainViewModel main, GameViewModel game, GameInfo? info)
    {
        (_main, _game, _info) = (main, game, info);
        Take = new Command(TakeOver, () => _game.Job.IsIdle && CanTake);
        OpenSource = new Command(() => _main.Open(Shown!.Source), () => HasSource);
        Save = new Command(() => SaveClickedAsync().Go(), () => _game.Job.IsIdle && _game.CanShare);
        Load = new Command(() => LoadClickedAsync().Go(), () => _game.Job.IsIdle);
        Discard = new Command(() => UseAsync(null).Go(), () => _game.Job.IsIdle);
        Tell = new Command(() => _main.Open(AppInfo.Build.FeedbackUrl(_game.Title, _game.Status)), () => CanTell);
    }

    /// <summary>Only a build that knows its repository has somewhere to tell it.</summary>
    public bool CanTell => AppInfo.Build.Repository.Length > 0 && _game.IsInstalled;

    private Recommendation? Shown => Loaded ?? OwnAdvice;
    private Recommendation? ListAdvice => Recommendation.For(_game.Title, _info, _game.Analysis, _game.State);
    private Recommendation? OwnAdvice => ListAdvice is not { InSurround: { } surround } r ? ListAdvice : _main.Computer.Info?.Sound is { Channels: > 2, IsHeadphones: false } ? surround : r;
    private Engines Engines => Shown?.EnginesFor(_game.Analysis, _game.State.Engines) ?? Engines.None;

    /// <summary>What the program's own list says, whatever file is loaded.</summary>
    internal Engines Advised => OwnAdvice?.EnginesFor(_game.Analysis, _game.State.Engines) ?? Engines.None;

    public IReadOnlyList<GameFix> Fixes => Shown?.Fixes ?? [];

    /// <summary>A game that has the 4 GB of its own, say, needs no such advice.</summary>
    public bool IsVisible => Shown is { } r && (r.Engines == Engines.None || Engines != Engines.None || Fixes.Count > 0);
    public string Heading => Loaded is not null ? Texts.F("Loaded configuration: {0}", Loaded.Name) : Shown is { IsForTrouble: true } ? Texts.T("If the game has trouble with the graphics") : Engines == Engines.None && Fixes.Count == 0 ? Texts.T("Hint for this game") : Texts.T("Recommended for this game");
    public string What => string.Join("\n", new[] { string.Join(" + ", NamesOf(Engines)) }.Concat(Shown?.SettingsFor(Engines).Select(Describe) ?? []).Concat(Fixes.Select(FixesViewModel.Describe).Distinct()).Where(l => l.Length > 0));
    public bool HasWhat => What.Length > 0;
    public string Why => Shown is null ? "" : Loaded is null ? Texts.T(Shown.Why) : Shown.Why;
    public bool HasWhy => Why.Length > 0;
    public bool HasSource => Shown?.Source.Length > 0;
    public string Origin => Shown is not { } r ? "" : Loaded is not null ? (r.Tested.Length > 0 ? Texts.F("Saved with: {0}", r.Tested) : "")
        : ListAdvice?.InSurround == r ? Texts.T("Adjusted by WiReWrap to your speakers, not tested")
        : r.IsSupposed ? Texts.T("Supposed from the files of the game, not tested")
        : r.Tested.Length > 0 ? Texts.F("Tested: {0}", r.Tested) : Texts.F("According to {0}, not tested by WiReWrap", new Uri(r.Source).Host.Replace("www.", ""));
    public bool HasOrigin => Origin.Length > 0;

    private bool _isFollowed;
    public bool CanTake => !IsPlanned && (Engines != Engines.None && !_isFollowed || _game.Fixes.CanTake(Fixes));
    private bool IsAllThere => (Engines != Engines.None || Fixes.Count > 0) && (Engines == Engines.None || _isFollowed) && (Fixes.Count == 0 || _game.Fixes.AreInPlace(Fixes));
    public string State => IsPlanned ? Texts.T("Ticked. Nothing is changed until you set up the game.") : "";
    public bool HasState => State.Length > 0;

    /// <summary>Nothing is left to do for it, so that one line is enough.</summary>
    public bool IsDone => IsVisible && IsAllThere && !IsPlanned;
    public bool IsInFull => IsVisible && !IsDone;
    public string DoneText => Loaded is not null ? Texts.F("The loaded configuration “{0}” is set up", Loaded.Name)
        : Engines == Engines.None ? Texts.T("The recommended settings are in place") : Texts.F("{0} is set up, as recommended", string.Join(" + ", NamesOf(Engines)));
    public string Details => string.Join("\n", new[] { What, Why, Origin }.Where(l => l.Length > 0));

    private bool _isTaken;
    /// <summary>Taken over into the choice, still ticked there and not carried out yet.</summary>
    public bool IsPlanned => _isTaken && (Engines != Engines.None ? (_game.Choice & Engines) == Engines : _game.Fixes.AreTicked(Fixes));
    public IReadOnlyList<RecommendedSetting> SettingsFor(Engines engines) => IsPlanned ? Shown!.SettingsFor(engines) : [];

    private void TakeOver()
    {
        _game.Choice = Recommendation.Merge(_game.Choice, Engines);
        if (GameViewModel.NeedsWrappers(_game.Choice)) _game.ShowWrappers = true;
        _game.Fixes.Tick(Fixes);
        _isTaken = true;
        Refresh();
    }

    /// <summary>Whether something is still to be done for it.</summary>
    public bool IsOpen => CanTake && Shown is not { IsForTrouble: true } || IsPlanned;

    public void Drop() => _isTaken = false;

    /// <summary>After something was ticked or unticked.</summary>
    internal void RefreshPlan() => RaiseAll(nameof(CanTake), nameof(IsOpen), nameof(State), nameof(HasState), nameof(IsDone), nameof(IsInFull));

    /// <summary>After other speakers were set up in Windows.</summary>
    internal void RefreshComputer()
    {
        if (Loaded is not null || ListAdvice?.InSurround is null) return;
        _isFollowed = false;
        Refresh();
        LookAsync().Go();
    }

    public void Refresh()
    {
        Raise("");
        _game.RefreshLimit();
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Compares with what is set up.</summary>
    public async Task LookAsync()
    {
        if (Shown is not { } r) return;
        var (exe, analysis, engines) = (_game.Exe, _game.Analysis, _game.State.Engines);
        bool followed;
        try { followed = await Task.Run(() => r.IsFollowed(exe, analysis, engines)); }
        // (settings that cannot be read just now; the list of the wrappers says so)
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        if (followed == _isFollowed || r != Shown || exe != _game.Exe) return;
        _isFollowed = followed;
        Refresh();
    }

    /// <summary>Asks before settings that are already there are replaced.</summary>
    /// <param name="except">The user has entered this one.</param>
    public async Task<IReadOnlyList<RecommendedSetting>> AskAsync(Engines engines, Option? except)
    {
        var (exe, wanted) = (_game.Exe, SettingsFor(engines).Where(s => s.Option != except).ToList());
        if (wanted.Count == 0) return wanted;
        var other = await Task.Run(() => Recommendation.Differences(exe, wanted));
        if (other.Count == 0) return wanted;
        var lines = string.Join("\n", other.Select(d => $"• {Describe(d.Setting)} ({Texts.F("now {0}", LabelOf(d.Setting with { Value = d.Now }))})"));
        return _main.Ask(new(_game.Title,
                Texts.F("This game already has settings of its own. Replace these with the recommended ones?\n\n{0}", lines),
                Texts.T("Replace"), Texts.T("Keep")))
            ? wanted : [.. wanted.Except(other.Select(d => d.Setting))];
    }

    // ---------------------------------------------------------------- as a file

    private static string Filter => Texts.T("Configurations|*.wirewrap.json");

    private async Task SaveClickedAsync()
    {
        var name = string.Concat(_game.Title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c)).Trim();
        var d = new SaveFileDialog { Title = Texts.T("Save this configuration"), Filter = Filter, FileName = name + ".wirewrap.json" };
        if (d.ShowDialog() == true) await SaveAsync(d.FileName);
    }

    public async Task SaveAsync(string file)
    {
        var (title, exe, engines, fixes, note, tested) = (_game.Title, _game.Exe, _game.State.Engines, _game.Fixes.ToShare, _game.Fixes.Note, $"{DateTime.Now:yyyy-MM-dd}, {_game.Status}");
        if (await _game.Job.RunAsync(Texts.T("Saving …"), () => Task.Run(() => File.WriteAllBytes(file, Recommendation.Of(title, exe, engines, fixes, note, tested).ToBytes()))))
            _main.Tell(Texts.F("Saved to {0}. The file contains the title, the wrappers with their settings, the changes to the game’s own settings and your note, but no paths of this computer.", file)
                + (fixes.Count(f => !f.CanPassOn) is > 0 and var n ? " " + Texts.N(n, "{0} change is left out, because its value is a path or an address.", "{0} changes are left out, because their values are paths or addresses.") : ""));
    }

    private async Task LoadClickedAsync()
    {
        var d = new OpenFileDialog { Title = Texts.T("Load a configuration"), Filter = Filter };
        if (d.ShowDialog() == true) await LoadAsync(d.FileName);
    }

    public async Task LoadAsync(string file)
    {
        Recommendation? r = null;
        if (!await _game.Job.RunAsync(Texts.T("Loading …"), async () => r = await Task.Run(() => Recommendation.Load(file)))) return;
        if (!r!.IsFor(_game.Title) && !_main.Ask(new(Texts.T("Load a configuration"),
                Texts.F("This configuration was saved for “{0}”. Use it for “{1}” all the same?", r.Name, _game.Title),
                Texts.T("Load"), Texts.T("Cancel")))) return;
        await UseAsync(r);
    }

    public bool IsLoaded => Loaded is not null;

    private async Task UseAsync(Recommendation? loaded)
    {
        (Loaded, _isTaken, _isFollowed) = (loaded, false, false);
        await _game.LookAsync();
        Refresh();
    }

    // ---------------------------------------------------------------- in words

    private static string Describe(RecommendedSetting s) => $"{Texts.T(s.Option.Title)}: {LabelOf(s)}";

    private static string LabelOf(RecommendedSetting s) =>
        s.Option.Type == OptionType.Bool ? (s.Value == "true" ? Texts.T("On") : Texts.T("Off")) : Texts.T(s.Option.Choices.FirstOrDefault(c => c.Value == s.Value)?.Label ?? s.Value);

    internal static IEnumerable<string> NamesOf(Engines e)
    {
        if (e.HasFlag(Engines.Real)) yield return e.HasFlag(Engines.RealWinmm) ? Texts.F("{0} with winmm", "reAL") : "reAL";
        if (e.HasFlag(Engines.Dsoal)) yield return "DSOAL";
        if (e.HasFlag(Engines.OpenAlSoft)) yield return "OpenAL Soft";
        if ((e & Engines.DgVoodoo) != 0) yield return $"dgVoodoo 2 ({Interfaces(e, Engines.DgDirectDraw, Engines.DgDirect3D8, Engines.DgDirect3D9)}{(e.HasFlag(Engines.DgGlide) ? ((e & Engines.DgVoodoo) == Engines.DgGlide ? "" : ", ") + "Glide" : "")})";
        if ((e & Engines.DxWrapper) != 0) yield return e.HasFlag(Engines.DxDDrawCompat) ? "dxwrapper (DDrawCompat)" : $"dxwrapper ({Interfaces(e, Engines.DxDirectDraw, Engines.DxDirect3D8, Engines.DxDirect3D9)})";
        if (e.HasFlag(Engines.DDrawCompat)) yield return "DDrawCompat";
        if (e.HasFlag(Engines.Gd3d11)) yield return "GD3D11";
        if (e.HasFlag(Engines.AltRenderer)) yield return "LegacyAltRenderer";
        if (e.HasFlag(Engines.UnrealOpenGlDrv)) yield return "OpenGLDrv";
        if ((e & UnrealEngine.OfReleases) != 0) yield return $"{ComponentStore.NameOf(ComponentKind.UnrealRenderers)} ({(e.HasFlag(Engines.UnrealDirect3D10) ? "Direct3D 10" : e.HasFlag(Engines.UnrealOpenGl) ? "OpenGL" : "Direct3D 9")})";
        if (e.HasFlag(Engines.D2dx)) yield return "D2DX";
        if (e.HasFlag(Engines.D2gl)) yield return "D2GL";
        if (e.HasFlag(Engines.Dxvk)) yield return "DXVK";
        if (e.HasFlag(Engines.SpecialK)) yield return "Special K";
        if (e.HasFlag(Engines.XLiveLessNess)) yield return "XLiveLessNess";
        if (e.HasFlag(Engines.DxWnd)) yield return "DxWnd";
        if (e.HasFlag(Engines.D3drm)) yield return "D3DRM";
        if (e.HasFlag(Engines.DInputTo8)) yield return "dinputto8";
        if (e.HasFlag(Engines.Xidi)) yield return "Xidi";
        if (e.HasFlag(Engines.LargeAddress)) yield return Texts.T("4 GB of memory");
        if (e.HasFlag(Engines.OneCore)) yield return Texts.T("one core");
    }

    private static string Interfaces(Engines e, Engines old, Engines d3d8, Engines d3d9) =>
        string.Join(", ", new[] { (old, Texts.T("DirectDraw and Direct3D 1 to 7")), (d3d8, "Direct3D 8"), (d3d9, "Direct3D 9") }.Where(x => e.HasFlag(x.Item1)).Select(x => x.Item2));
}
