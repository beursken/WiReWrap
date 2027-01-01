using System.IO;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>The films at the start of a game, each of which can be skipped. What is ticked here is done at once.</summary>
public sealed class IntrosViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly GameViewModel _game;
    private readonly FoundGame _found;
    private int _look;

    public ICommand SkipKnown { get; }
    public ICommand OpenSource { get; }

    public IntrosViewModel(MainViewModel main, GameViewModel game, FoundGame found)
    {
        (_main, _game, _found) = (main, game, found);
        SkipKnown = new Command(() => TurnAsync([.. Known.Select(r => new VideoMove(r.Video.File, true))]).Go(), () => _game.Job.IsIdle);
        OpenSource = new Command(() => main.Open(GameExtras.For(found.Info)!.Source!));
    }

    public IReadOnlyList<IntroViewModel> Rows { get; private set; } = [];
    public bool HasRows => Rows.Count > 0;
    private IEnumerable<IntroViewModel> Known => Rows.Where(r => r.Video is { IsKnown: true, IsSkipped: false });
    public bool CanSkipKnown => Known.Skip(1).Any();
    public bool HasSource => Rows.Any(r => r.Video.IsKnown);
    public bool HasGuesses => Rows.Any(r => !r.Video.IsKnown);

    /// <summary>What was set aside for any program of this game: they play the same films.</summary>
    public IReadOnlyList<SkippedVideo> Skipped => [.. _main.Settings.SkippedVideos.Where(IsHere)];
    private bool IsHere(SkippedVideo v) => _found.Executables.Append(_game.Exe).Contains(v.Exe, StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<VideoMove> BringingBack => [.. Skipped.Select(v => new VideoMove(v.File, false))];

    /// <summary>Looks for the films again. That reads the whole folder, so it is done only for the game in view and where something is set aside.</summary>
    public async Task LookAsync(bool isGlance = false)
    {
        if (_main.Games.Selected != _game && Skipped.Count == 0) return;
        if (isGlance && _last.Exe == _game.Exe && Environment.TickCount64 - _last.At < 5 * 60_000) return;
        var (id, exe) = (++_look, _game.Exe);
        _last = (exe, Environment.TickCount64);
        var videos = await Task.Run(() => IntroVideos.Find(exe, _found.Folder, _found.Info));
        if (id != _look || exe != _game.Exe) return;
        // (the files have the last word: a repair of the game may have brought a film back, and the program's own settings may be lost)
        var here = Skipped;
        List<SkippedVideo> now = [.. videos.Where(v => v.IsSkipped).Select(v => here.FirstOrDefault(s => s.File.Equals(v.File, StringComparison.OrdinalIgnoreCase)) ?? new(exe, v.File))];
        if (!now.ToHashSet().SetEquals(here))
        {
            _main.Settings.SkippedVideos = [.. _main.Settings.SkippedVideos.Where(v => !IsHere(v)), .. now];
            _main.SaveSettings();
            _game.RefreshInstalled();
        }
        // (rows made anew would lose the keyboard focus)
        if (Rows.Select(r => r.Video).SequenceEqual(videos)) return;
        if (Rows.Select(r => r.Video.File).SequenceEqual(videos.Select(v => v.File)))
            foreach (var (row, video) in Rows.Zip(videos)) row.Video = video;
        else Rows = [.. videos.Select(v => new IntroViewModel(this, v))];
        Raise("");
    }

    private (string? Exe, long At) _last;

    internal async Task TurnAsync(IReadOnlyList<VideoMove> moves)
    {
        var folder = _game.Folder;
        var ok = await _game.Job.RunAsync(Texts.T("Saving …"), () => _main.WriteAsync(() => Elevation.Edit(folder, [], moves)));
        if (ok) _game.ForgetUndo(_game.Exe);
        await LookAsync();
        // (a tick that did not take effect goes back)
        foreach (var r in Rows) r.Refresh();
        if (ok) _main.Tell(moves.All(m => m.Skip)
            ? Texts.N(moves.Count, "{0} video is skipped from now on. If the game no longer starts, untick it here again.", "{0} videos are skipped from now on. If the game no longer starts, untick them here again.")
            : Texts.N(moves.Count, "{0} video is played again.", "{0} videos are played again."));
    }

    public void Refresh()
    {
        Raise("");
        foreach (var r in Rows) r.Refresh();
    }
}

/// <summary>One film.</summary>
public sealed class IntroViewModel(IntrosViewModel owner, IntroVideo video) : ObservableObject
{
    public IntroVideo Video
    {
        get => video;
        internal set
        {
            if (value == video) return;
            video = value;
            Refresh();
        }
    }
    public string Name => Path.GetFileName(video.File);
    public string Details => string.Join(" · ", new[]
    {
        video.Length is { } l ? l < TimeSpan.FromMinutes(1) ? Texts.N(Math.Max(1, (int)Math.Round(l.TotalSeconds)), "{0} second", "{0} seconds") : Texts.F("{0} min", l.ToString(@"m\:ss")) : Texts.T("length unknown"),
        Path.GetFileName(Path.GetDirectoryName(video.File)!),
        video.IsKnown ? Texts.T("known for this game") : Texts.T("found by its name"),
    });
    public bool IsSkipped { get => video.IsSkipped; set => owner.TurnAsync([new(video.File, value)]).Go(); }
    public void Refresh() => Raise("");
    public override string ToString() => Name;
}
