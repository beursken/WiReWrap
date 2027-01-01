using System.IO;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>What Windows itself lacks or denies an old game, and how to get it.</summary>
public sealed class PartsViewModel : ObservableObject
{
    private sealed record Found(string Exe, Bits Bits, IReadOnlyList<OldPart> Missing, BygoneProgram Bygone, bool IsGuarded, string? Stand, Engines Renderer);

    private readonly MainViewModel _main;
    private readonly GameViewModel _game;
    private Found? _found;

    public ICommand Install { get; }
    public ICommand OpenStand { get; }

    public PartsViewModel(MainViewModel main, GameViewModel game)
    {
        (_main, _game) = (main, game);
        Install = new Command(() => InstallAsync().Go(), () => game.Job.IsIdle);
        OpenStand = new Command(() => main.Open(_found!.Stand!));
    }

    /// <summary>All DLLs beside the program are read for this, so only for the game in view.</summary>
    public async Task LookAsync()
    {
        if (_main.Games.Selected != _game) return;
        var (exe, bits, paths) = (_game.Exe, _game.Analysis.Bits, _main.Paths);
        // (one for Direct3D 10 needs parts that the game alone does not ask for)
        var renderer = _game.State.Engines & Engines.ForUnreal;
        // (only what is missing can have come meanwhile)
        if (_found is { Missing.Count: 0 } known && (known.Exe, known.Bits, known.Renderer) == (exe, bits, renderer)) return;
        var found = await Task.Run(() =>
        {
            var stand = GuardedFolder.Stand(Path.GetDirectoryName(exe)!, paths);
            return new Found(exe, bits, OldParts.Missing(exe, bits), bits == Bits.Unknown ? PeFile.BygoneKind(exe) : BygoneProgram.None, GuardedFolder.Holds(exe, bits), Directory.Exists(stand) ? stand : null, renderer);
        });
        if (exe != _game.Exe || _found is { } old && old.Missing.SequenceEqual(found.Missing) && old with { Missing = found.Missing } == found) return;
        _found = found;
        Raise("");
    }

    private IReadOnlyList<OldPart> Missing => _found?.Missing ?? [];
    private string Names => string.Join(", ", Missing.Select(OldParts.NameOf));
    public bool HasMissing => Missing.Count > 0;
    public string MissingText => Texts.F("The game asks for parts by Microsoft that are missing on this computer: {0}. Without them it may not start.", Names);
    public bool IsBygone => _found is { Bygone: not BygoneProgram.None };
    public string BygoneText => _found?.Bygone == BygoneProgram.Dos
        ? Texts.T("This is a program for MS-DOS, which 64-bit Windows cannot start. It runs in DOSBox.")
        : Texts.T("This is a program for 16-bit Windows, which 64-bit Windows cannot start. Often only the installer of a game is that old, and the game itself is not: look for a newer installer, or add the program of the game once its files are on this computer.");
    public bool IsGuarded => _found is { IsGuarded: true };
    public bool HasStand => _found?.Stand is not null;

    private async Task InstallAsync()
    {
        var (missing, bits, exe, store, job) = (Missing, _game.Analysis.Bits, _game.Exe, _main.Store, _game.Job);
        var text = Texts.F("Missing for this game: {0}.", Names) + "\n\n";
        if (missing.Any(p => p != OldPart.DirectPlay)) text += Texts.T("WiReWrap downloads this from Microsoft and checks the signature. Microsoft’s own setup then opens, shows the terms and asks for administrator rights. If it offers extras such as a toolbar, you can untick them.") + "\n\n";
        if (missing.Contains(OldPart.DirectPlay)) text += Texts.T("DirectPlay is a part of Windows that is turned off. Turning it on needs administrator rights.") + "\n\n";
        if (!_main.Ask(new(Texts.T("Install what is missing"), text + Texts.T("This changes Windows and stays when you restore the game. Continue?"), Texts.T("Install"), Texts.T("Cancel")) { IsDoDefault = true })) return;
        var restart = false;
        IReadOnlyList<OldPart> left = missing;
        var ok = await job.RunAsync(Texts.T("Downloading from Microsoft …"), async () =>
        {
            foreach (var part in missing)
            {
                var (progress, stop) = (job.Reporter, job.Stop);
                (job.Text, job.Progress, job.CanCancel) = (Texts.F("Downloading {0} …", OldParts.NameOf(part)), 0, true);
                var setup = await Task.Run(() => store.FetchSetupAsync(part, bits, progress, stop), stop);
                stop.ThrowIfCancellationRequested();
                (job.Text, job.Progress, job.CanCancel) = (Texts.T("Microsoft’s setup is running …"), 0, false);
                restart |= await Task.Run(() => OldParts.InstallAsync(part, setup));
            }
            left = await Task.Run(() => OldParts.Missing(exe, bits));
            if (!restart && missing.Intersect(left).ToList() is { Count: > 0 } still)
                throw new UserException(Texts.F("Still missing after the setup: {0}.", string.Join(", ", still.Select(OldParts.NameOf))));
        }, canCancel: true);
        _main.Updates.Runtime.Refresh();
        await LookAsync();
        if (_main.Computer.IsRead) await _main.Computer.RefreshAsync();
        // (one of several may have gone well before the trouble)
        if (restart) _main.Tell(Texts.T("Please restart Windows before you play."), error: true);
        else if (ok) _main.Tell(Texts.F("Installed: {0}.", string.Join(", ", missing.Select(OldParts.NameOf))));
    }

    public void Refresh() => Raise("");
}
