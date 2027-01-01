using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>The compatibility settings of Windows for the program of a game. What is changed here is written at once.</summary>
public sealed class CompatibilityViewModel(MainViewModel main, GameViewModel game) : ObservableObject
{
    private Compatibility _now = new(), _forAll = new();
    private Task _turning = Task.CompletedTask;
    private int _turns;

    public bool IsChanged => ChangeOf(game.Exe) is not null;
    private CompatibilityChange? ChangeOf(string exe) => main.Settings.Compatibility.GetValueOrDefault(exe);
    internal Compatibility Now => _now;
    internal string? Line => _now.ToLine();

    public async Task LookAsync()
    {
        var (exe, turns, store) = (game.Exe, _turns, main.CompatibilityStore);
        var (own, all) = await Task.Run(() => (Compatibility.Parse(store.Read(exe)), Compatibility.Parse(store.ReadForAll(exe))));
        if (exe != game.Exe || turns != _turns || (own, all) == (_now, _forAll)) return;
        (_now, _forAll) = (own, all);
        Raise("");
        game.Problems.Refresh();
    }

    public IReadOnlyList<Choice> Versions => Compatibility.VersionsFor(game.Analysis.Bits) is var usual && usual.Any(c => c.Value == _now.Version) ? usual : [.. usual, new(_now.Version, _now.Version)];
    public IReadOnlyList<Choice> Colours => Compatibility.AllColours;
    public IReadOnlyList<Choice> Dpi => Compatibility.AllDpi;

    // (a list whose entries are being replaced asks for null)
    public string Version { get => _now.Version; set { if (value is not null) Turn(c => c with { Version = value }); } }
    public string Colour { get => _now.Colours; set { if (value is not null) Turn(c => c with { Colours = value }); } }
    public string DpiWay { get => _now.Dpi; set { if (value is not null) Turn(c => c with { Dpi = value }); } }
    public bool IsSmall { get => _now.IsSmall; set => Turn(c => c with { IsSmall = value }); }
    public bool HasNoOptimisations { get => _now.HasNoOptimisations; set => Turn(c => c with { HasNoOptimisations = value }); }
    public bool IsAdministrator { get => _now.IsAdministrator; set => Turn(c => c with { IsAdministrator = value }); }

    public bool BringsAdministrator => _now.BringsAdministrator;
    public bool HasForAll => _forAll != new Compatibility();
    public string ForAll => Texts.F("Set for all users of this PC as well: {0}. This can only be changed in the properties of the program file.", Describe(_forAll));
    public bool HasOthers => _now.Others.Length > 0;
    public string Others => Texts.F("Also set there and kept: {0}", _now.Others);

    private string Describe(Compatibility c)
    {
        static string Name(IEnumerable<Choice> all, string value) => all.FirstOrDefault(x => x.Value == value)?.Label ?? value;
        return string.Join(", ", new[]
        {
            c.Version.Length > 0 ? Name(Compatibility.VersionsFor(Bits.X86), c.Version) : "",
            c.Dpi.Length > 0 ? Texts.F("high DPI scaling by {0}", Name(Dpi, c.Dpi)) : "",
            c.Colours.Length > 0 ? Name(Colours, c.Colours) : "",
            c.IsSmall ? "640 × 480" : "", c.HasNoOptimisations ? Texts.T("no fullscreen optimisations") : "", c.IsAdministrator ? Texts.T("as administrator") : "", c.Others,
        }.Where(s => s.Length > 0));
    }

    private void Turn(Func<Compatibility, Compatibility> edit)
    {
        if (edit(_now) != _now) TurnAsync(edit).Go();
    }

    /// <summary>Shows the change at once and writes it after those before it. The page stays usable, so the keyboard focus is not lost.</summary>
    internal Task TurnAsync(Func<Compatibility, Compatibility> edit)
    {
        _now = edit(_now);
        Raise("");
        return _turning = WriteAsync(_turning, ++_turns, game.Exe, edit);
    }

    private async Task WriteAsync(Task before, int turn, string exe, Func<Compatibility, Compatibility> edit)
    {
        await before;
        try
        {
            var (store, last) = (main.CompatibilityStore, ChangeOf(exe));
            CompatibilityChange? change = null;
            await main.WriteAsync(() => change = store.Change(exe, edit, last));
            game.ForgetUndo(exe);
            Remember(exe, change);
        }
        catch (Exception e) { main.Fail(e, Texts.T("Saving …")); }
        // (what could not be written goes back in the view)
        if (turn == _turns) await game.LookAsync();
    }

    /// <summary>Puts back what stood there before the first change here.</summary>
    internal async Task RestoreAsync()
    {
        await _turning;
        var (exe, store) = (game.Exe, main.CompatibilityStore);
        if (ChangeOf(exe) is not { } change) return;
        await main.WriteAsync(() => store.Restore(exe, change));
        Remember(exe, null);
        await LookAsync();
    }

    private void Remember(string exe, CompatibilityChange? change)
    {
        if (change is null) main.Settings.Compatibility.Remove(exe);
        else main.Settings.Compatibility[exe] = change;
        main.SaveSettings();
        game.RefreshInstalled();
    }

    public void Refresh() => Raise("");
}
