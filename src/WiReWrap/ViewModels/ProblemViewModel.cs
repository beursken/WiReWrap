using System.IO;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>Leads from what bothers the user to one remedy after the other. What has not helped is taken back before the next one.</summary>
public sealed class ProblemViewModel : ObservableObject
{
    public sealed record ProblemChoice(Problem Problem, string Name)
    {
        public override string ToString() => Name;
    }

    private readonly MainViewModel _main;
    private readonly GameViewModel _game;

    public ICommand Try { get; }
    public ICommand Helped { get; }
    public ICommand HelpedNot { get; }

    public ProblemViewModel(MainViewModel main, GameViewModel game)
    {
        (_main, _game) = (main, game);
        Try = new Command(() => AloneAsync(TryAsync).Go(), () => IsIdle && CanTry);
        Helped = new Command(Keep, () => IsIdle && IsTrying);
        HelpedNot = new Command(() => AloneAsync(TakeBackAsync).Go(), () => IsIdle && IsTrying);
    }

    /// <summary>A setting of Windows is changed a moment before it is noted here what came of it: until then, the same remedy would be next again.</summary>
    private bool _isBusy;
    private bool IsIdle => !_isBusy && _game.Job.IsIdle;

    private async Task AloneAsync(Func<Task> work)
    {
        if (_isBusy) return;
        _isBusy = true;
        Refresh();
        try { await work(); }
        finally
        {
            _isBusy = false;
            Refresh();
        }
    }

    public IReadOnlyList<ProblemChoice> Choices =>
    [
        new(Problem.None, Texts.T("No, everything is fine")),
        new(Problem.DoesNotStart, Texts.T("It does not start")),
        new(Problem.Crashes, Texts.T("It crashes while I play")),
        new(Problem.WrongPicture, Texts.T("The picture is black, flickers or has wrong colours")),
        new(Problem.TooFast, Texts.T("It runs too fast")),
        new(Problem.Stutters, Texts.T("It stutters or is slow")),
        new(Problem.SmallOrBlurred, Texts.T("The picture is small or blurred")),
        new(Problem.NoSound, Texts.T("The sound is missing or crackles")),
        new(Problem.NoEax, Texts.T("3D sound or EAX is missing")),
        new(Problem.NoController, Texts.T("The controller does not work")),
    ];

    private Search Search => _main.Settings.Searches.GetValueOrDefault(_game.Exe) ?? new(Problem.None, []);

    private void Remember(string exe, Search search)
    {
        if (search.Problem == Problem.None) _main.Settings.Searches.Remove(exe);
        else _main.Settings.Searches[exe] = search;
        _main.SaveSettings();
        Refresh();
    }

    // (a list whose entries are being replaced asks for null)
    public Problem? Chosen
    {
        get => Search.Problem;
        set { if (value is { } p && p != Search.Problem) Remember(_game.Exe, new(p, [])); }
    }

    /// <summary>Carried out and still there.</summary>
    private Trial? Trial => Search.Trial is { } t && t.After == _game.State.Wanted
        && (Remedies.InWindows(t.Remedy, true) is null || _game.Compatibility.IsChanged) ? t : null;
    public bool IsTrying => Trial is not null;
    public bool CanChoose => !_isBusy && !IsTrying;

    private IReadOnlyList<Remedy> Left => [.. Remedies.For(Search.Problem, _game.Situation).Except(Search.Tried)];
    private Remedy? Next => !IsTrying && Left is [var first, ..] ? first : null;
    public bool CanTry => Next is not null;
    public bool IsShown => Search.Problem != Problem.None;
    public bool IsAtEnd => IsShown && !IsTrying && Next is null;

    public string Heading => Trial is { } t ? Texts.F("Being tried: {0}", NameOf(t.Remedy))
        : Next is { } r ? Texts.F("Suggestion {0} of {1}: {2}", Search.Tried.Count + 1, Search.Tried.Count + Left.Count, NameOf(r))
        : IsShown ? Texts.T("WiReWrap has no further suggestion") : "";

    public string Text => IsTrying ? Texts.T("Start the game and see whether it is better. Then tell WiReWrap here.")
        : Next is { } r ? WhatIs(r)
        : !IsShown ? ""
        : (Search.Tried.Count > 0 ? Texts.T("What did not help was taken back.") + " " : "") + Texts.T("Others may know more about this game: look it up in the PCGamingWiki.");

    /// <summary>What goes before any suggestion.</summary>
    public string First => !IsShown || IsTrying ? ""
        : _game.Recommended.IsOpen && _game.Recommended.CanTake ? Texts.T("There is a recommendation for this game above. Try that first.")
        : Search.Problem == Problem.NoEax && Search.Tried.Count == 0 ? Texts.T("Many games also need EAX turned on in their own audio options. Look there first.") : "";
    public bool HasFirst => First.Length > 0;

    private string NameOf(Remedy r) => r switch
    {
        Remedy.Without => Search.Problem switch
        {
            Problem.NoSound => Texts.T("without the wrappers for sound"),
            Problem.WrongPicture or Problem.Stutters => Texts.T("without the wrappers for graphics"),
            _ => Texts.T("without any wrapper"),
        },
        Remedy.ForThisGame => string.Join(", ", RecommendationViewModel.NamesOf(Remedies.ForThisGame(_game.Analysis))),
        Remedy.DgVoodoo => "dgVoodoo 2",
        Remedy.Real => "reAL",
        Remedy.OpenAlSoft => "OpenAL Soft",
        Remedy.Dsoal => "DSOAL",
        Remedy.Dxvk => "DXVK",
        Remedy.D3drm => "D3DRM",
        Remedy.DxWrapper => "dxwrapper",
        Remedy.DInputTo8 => "dinputto8",
        Remedy.Memory => Texts.T("4 GB of memory"),
        Remedy.OneCore => Texts.T("one core"),
        Remedy.FrameLimit => Texts.T("60 frames per second at most"),
        Remedy.OlderWindows => Texts.T("compatibility with Windows XP"),
        Remedy.NoOptimisations => Texts.T("no fullscreen optimisations"),
        Remedy.OwnPixels => Texts.T("no enlarging by Windows"),
        _ => r.ToString(),
    };

    private static string WhatIs(Remedy r) => r switch
    {
        Remedy.Without => Texts.T("Takes out what is set up here, to see whether that is the cause."),
        Remedy.ForThisGame => Texts.T("Made for this very game: draws it in a way that suits today’s graphics cards."),
        Remedy.DgVoodoo => Texts.T("Translates old graphics for today’s graphics cards. Helps many games from about 1996 to 2005."),
        Remedy.DDrawCompat => Texts.T("Corrects old graphics without replacing them."),
        Remedy.Dxvk => Texts.T("Draws the game with Vulkan, another way to the graphics card."),
        Remedy.DxWrapper => Texts.T("Another translator for old graphics, if the others do not help."),
        Remedy.DxWnd => Texts.T("Runs old games in a window and gets around some of their graphics problems."),
        Remedy.D3drm => Texts.T("The game asks for a part of Windows that is no longer there."),
        Remedy.Real => Texts.T("Gives games with DirectSound their 3D sound and EAX back."),
        Remedy.OpenAlSoft => Texts.T("Replaces the old OpenAL of the game, with 3D sound and EAX."),
        Remedy.Dsoal => Texts.T("Another way to 3D sound and EAX, if reAL does not help."),
        Remedy.Xidi => Texts.T("Makes today’s controllers understandable for old games."),
        Remedy.DInputTo8 => Texts.T("Translates the old way of asking for controllers into a newer one."),
        Remedy.Memory => Texts.T("Gives the game more memory. Helps large games, above all with mods."),
        Remedy.OneCore => Texts.T("Old games can get confused by several processor cores."),
        Remedy.FrameLimit => Texts.T("Some old games run faster the more pictures the computer draws."),
        Remedy.OlderWindows => Texts.T("Windows pretends to be Windows XP. It then asks for administrator rights at every start of the game."),
        Remedy.NoOptimisations => Texts.T("Windows no longer interferes with the full screen of the game."),
        _ => Texts.T("The picture becomes sharp, but it can become smaller."),
    };

    private async Task TryAsync()
    {
        if (Next is not { } remedy) return;
        var (exe, search, before, own) = (_game.Exe, Search, _game.State.Wanted, _game.OwnFiles());
        if (Remedies.InWindows(remedy, true) is { } edit)
        {
            await _game.Compatibility.TurnAsync(edit);
            if (!_game.Compatibility.IsChanged) return;
        }
        else if (!await _game.TryAsync(Remedies.EnginesWith(search.Problem, remedy, before, _game.Analysis), remedy == Remedy.FrameLimit)) return;
        if (exe != _game.Exe) return;
        Remember(exe, search with { Trial = new(remedy, before, _game.State.Wanted, [.. _game.OwnFiles().Except(own, StringComparer.OrdinalIgnoreCase).Select(f => Path.GetFileName(f))]) });
        _game.ResetChoice();
    }

    private void Keep()
    {
        var name = NameOf(Trial!.Remedy);
        Remember(_game.Exe, new(Problem.None, []));
        _main.Tell(Texts.F("{0}: it stays as it is now ({1}).", _game.Title, name));
    }

    private async Task TakeBackAsync()
    {
        if (Trial is not { } t) return;
        var (exe, search) = (_game.Exe, Search);
        if (Remedies.InWindows(t.Remedy, false) is { } edit) await _game.Compatibility.TurnAsync(edit);
        else if (!await _game.TakeBackAsync(t)) return;
        Remember(exe, new(search.Problem, [.. search.Tried, t.Remedy]));
    }

    public void Refresh()
    {
        Raise("");
        CommandManager.InvalidateRequerySuggested();
    }
}
