using System.IO;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>What is to be carried out and what is to be taken back.</summary>
public sealed record FixPlan(IReadOnlyList<GameFix> On, IReadOnlyList<AppliedFix> Off)
{
    public static readonly FixPlan None = new([], []);

    /// <summary>Films to bring back.</summary>
    public IReadOnlyList<VideoMove> Videos { get; init; } = [];

    /// <summary>Whether the compatibility settings of Windows go back as well.</summary>
    public bool Compatibility { get; init; }

    /// <summary>What was taken back earlier and is to be carried out again.</summary>
    public IReadOnlyList<AppliedFix> Again { get; init; } = [];
}

/// <summary>Values in the settings files and registry keys of the game itself: from the list, from a loaded configuration and the user's own.</summary>
public sealed class FixesViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private readonly GameViewModel _game;
    private readonly GameInfo? _info;
    private readonly string _title;
    /// <summary>What the user has ticked or unticked and not carried out yet.</summary>
    private readonly Dictionary<GameFix, bool> _wanted = [];

    public ICommand Add { get; }
    public ICommand Edit { get; }
    public ICommand Delete { get; }

    public FixesViewModel(MainViewModel main, GameViewModel game, GameInfo? info)
    {
        (_main, _game, _info, _title) = (main, game, info, GameDatabase.Key(info is null ? Path.GetFileNameWithoutExtension(game.Exe) : game.Title));
        Add = new Command(() => EditAsync(null).Go(), () => _game.Job.IsIdle);
        Edit = new Command(p => EditAsync(((FixViewModel)p!).Fix).Go(), () => _game.Job.IsIdle);
        Delete = new Command(p => DeleteAsync(((FixViewModel)p!).Fix).Go(), () => _game.Job.IsIdle);
    }

    public IReadOnlyList<FixViewModel> Rows { get; private set; } = [];
    public string Heading => Rows.Count == 0 ? Texts.T("Settings") : Texts.F("Settings ({0})", Rows.Count);

    /// <summary>What was carried out for this program file.</summary>
    public IReadOnlyList<AppliedFix> Applied => [.. _main.Settings.Fixes.Where(IsHere)];
    private bool IsHere(AppliedFix f) => f.Exe.Equals(_game.Exe, StringComparison.OrdinalIgnoreCase);

    /// <summary>The way back from the last change.</summary>
    public FixPlan Undoing => new([], [.. Applied.Where(a => a.IsLast)]) { Again = [.. _main.Settings.TakenBack.Where(IsHere)] };

    // ---------------------------------------------------------------- the user's own

    // (a game in no list is called by its file or folder, as another one may be. Under its title is what was written down before that was minded)
    private string Key => _info is null ? _game.Exe.ToLowerInvariant() : _title;

    private OwnGame Own
    {
        get => _main.Settings.Own.GetValueOrDefault(Key) ?? _main.Settings.Own.GetValueOrDefault(_title, OwnGame.Empty);
        set
        {
            _main.Settings.Own.Remove(_title);
            if (value.Note.Length == 0 && value.Fixes.Count == 0) _main.Settings.Own.Remove(Key);
            else _main.Settings.Own[Key] = value;
            _main.SaveSettings();
        }
    }

    public string Note
    {
        get => Own.Note;
        set
        {
            if (value.Trim() is var note && note == Own.Note) return;
            Own = Own with { Note = note };
            Raise();
            _game.RefreshChanges();
        }
    }

    public bool HasOwn => Own != OwnGame.Empty;

    /// <summary>To pass on: what was carried out and what the user has written down.</summary>
    public IReadOnlyList<GameFix> ToShare => [.. Applied.Select(a => a.Fix).Concat(Own.Fixes).DistinctBy(f => f.Where)];

    private async Task EditAsync(GameFix? old)
    {
        var editor = new FixEditorViewModel(_game.Exe, _game.Analysis.Bits, old);
        if (_main.AskFix(editor)) await PutAsync(old, editor.Fix);
    }

    /// <summary>Takes a fix into the user's own, in the place of another one or as a new one, and ticks it.</summary>
    public async Task PutAsync(GameFix? old, GameFix fix)
    {
        // (only one line is shown for the same change: the newer words for it count)
        var others = Own.Fixes.Where(f => f == old || !IsSameChange(f, fix));
        Own = Own with { Fixes = [.. old is null ? others.Append(fix) : others.Select(f => f == old ? fix : f)] };
        if (old is not null) _wanted.Remove(old);
        foreach (var r in Rows.Where(r => r.Fix != fix && r.Fix.IsSamePlace(fix))) _wanted[r.Fix] = false;
        _wanted[fix] = true;
        await _game.LookAsync();
    }

    private static bool IsSameChange(GameFix a, GameFix b) => a.IsSamePlace(b) && a.Value == b.Value;

    private async Task DeleteAsync(GameFix fix)
    {
        if (!_main.Ask(new(_game.Title, Texts.F("Delete this entry of your own?\n\n{0}", Describe(fix)) + (Applied.Any(a => IsSameChange(a.Fix, fix)) ? "\n\n" + Texts.T("What it has changed in the game stays until you untick it or restore the original.") : ""),
                Texts.T("Delete"), Texts.T("Keep")))) return;
        Own = Own with { Fixes = [.. Own.Fixes.Where(f => f != fix)] };
        _wanted.Remove(fix);
        await _game.LookAsync();
    }

    // ---------------------------------------------------------------- what is there and what is ticked

    private IReadOnlyList<(GameFix Fix, FixLook Look, bool IsOwn, AppliedFix? Applied)> _found = [];

    /// <summary>Looks at the game's files and keys anew. The caller drops the answer if it comes too late.</summary>
    public async Task<Action> LookAsync()
    {
        var (exe, bits, applied, own) = (_game.Exe, _game.Analysis.Bits, Applied, Own.Fixes);
        // (somebody else's file may name only what seems to belong to this game)
        string[] titles = [_game.Title, .. _info is { } i ? [i.Name, .. i.Aliases] : Array.Empty<string>()];
        var refused = _game.Recommended.Loaded?.Fixes.Where(f => !f.IsAbout(titles)).ToHashSet() ?? [];
        // (of the same change, the user's own words count, then those it was carried out with)
        var all = own.Concat(applied.Select(a => a.Fix)).Concat(_game.Recommended.Fixes).DistinctBy(f => (f.Where, f.Value)).ToList();
        var looks = await Task.Run(() => all.Select(f => refused.Contains(f) && !own.Contains(f) ? new FixLook(FixState.Refused, null, null) : f.Look(exe, bits)).ToList());
        return () =>
        {
            // (changed again since, by the game or the user: that is not to be put back)
            var stale = applied.Where(a => looks[all.FindIndex(f => IsSameChange(f, a.Fix))] is { State: FixState.Different }).ToList();
            if (stale.Count > 0)
            {
                _main.Settings.Fixes = AppliedFix.Without(_main.Settings.Fixes, stale);
                _main.SaveSettings();
            }
            // (looked at often: rows made anew would lose the keyboard focus and what is being clicked)
            var found = all.Zip(looks, (f, l) => (f, l, IsOwn: own.Contains(f), Applied: applied.FirstOrDefault(a => IsSameChange(a.Fix, f)))).ToList();
            if (found.SequenceEqual(_found)) return;
            _found = found;
            Rows = [.. found.Select(r => new FixViewModel(this, r.f, r.l, r.IsOwn, r.Applied))];
            foreach (var gone in _wanted.Keys.Except(all).ToList()) _wanted.Remove(gone);
            Refresh();
            _game.Recommended.Refresh();
        };
    }

    /// <summary>All but the note: that is only taken over when its field is left, and would be lost while it is being written.</summary>
    public void Refresh()
    {
        RaiseAll(nameof(Rows), nameof(Heading));
        foreach (var r in Rows) r.Refresh();
    }

    internal bool IsWanted(FixViewModel row) => row.CanChange && _wanted.TryGetValue(row.Fix, out var on) ? on : row.IsInPlace;

    internal void Want(FixViewModel row, bool on)
    {
        _wanted[row.Fix] = on;
        // (only one value can stand in a place)
        if (on) foreach (var r in Rows.Where(r => r != row && r.Fix.IsSamePlace(row.Fix))) _wanted[r.Fix] = false;
        foreach (var r in Rows) r.Refresh();
        _game.Recommended.Refresh();
    }

    public void Tick(IEnumerable<GameFix> fixes)
    {
        foreach (var r in Rows.Where(r => fixes.Contains(r.Fix) && r.CanChange).ToList()) Want(r, true);
    }

    public void Drop() => _wanted.Clear();

    public bool HasChanges => Rows.Any(r => r.IsOn != r.IsInPlace);
    /// <summary>Those of the given ones that could be carried out.</summary>
    public bool CanTake(IEnumerable<GameFix> fixes) => Rows.Any(r => fixes.Contains(r.Fix) && r.CanChange && !r.IsOn);
    public bool AreInPlace(IEnumerable<GameFix> fixes) => Rows.Where(r => fixes.Contains(r.Fix)).Select(r => r.IsInPlace).DefaultIfEmpty(false).All(x => x);

    internal bool AreTicked(IEnumerable<GameFix> fixes) => Rows.Any(r => fixes.Contains(r.Fix) && r.IsOn && !r.IsInPlace);

    public FixPlan Plan()
    {
        var changes = Rows.Where(r => r.IsOn != r.IsInPlace).ToList();
        var on = changes.Where(r => r.IsOn).Select(r => r.Fix).ToList();
        // (where another value takes the place, what stood there first is put into its record)
        return new(on, [.. Applied.Where(a => changes.Any(r => r.Fix.IsSamePlace(a.Fix)))]);
    }

    /// <summary>Takes down the last change to the game.</summary>
    public void Remember(FixResult r)
    {
        var s = _main.Settings;
        s.Fixes = [.. AppliedFix.Without(s.Fixes, r.Gone).Select(f => IsHere(f) ? f with { IsLast = false } : f), .. r.Added];
        s.TakenBack = [.. s.TakenBack.Where(f => !IsHere(f)), .. r.TakenBack];
    }

    // ---------------------------------------------------------------- in words

    public static string Describe(GameFix f) => $"{f.Name}: {(f.Section is null ? "" : $"[{f.Section}] ")}{f.Key} = {f.Value}";
}

/// <summary>One line of the list.</summary>
public sealed class FixViewModel(FixesViewModel owner, GameFix fix, FixLook look, bool isOwn, AppliedFix? applied) : ObservableObject
{
    public GameFix Fix => fix;
    public bool IsOwn => isOwn;
    public bool IsInPlace => look.State == FixState.Same;
    /// <summary>What stood there before WiReWrap came is not taken out: there is nothing to put in its place.</summary>
    public bool CanChange => look.State == FixState.Different || IsInPlace && applied is not null;
    public bool IsOn { get => owner.IsWanted(this); set => owner.Want(this, value); }

    public string Title => fix.Why.Length > 0 ? Texts.T(fix.Why) : $"{fix.Key} = {fix.Value}";
    public override string ToString() => Title;
    /// <summary>The file, with its folder where that is not the one of the program: a game may have two of the same name.</summary>
    private string Place => fix.IsRegistry || !fix.Place.Contains(@"\..\") ? fix.Name : Path.Combine(Path.GetFileName(Path.GetDirectoryName(fix.Place)!), fix.Name);
    public string Details => $"{Place} · {(fix.Section is null ? "" : $"[{fix.Section}] ")}{fix.Key}: " + (look.State switch
    {
        FixState.Different => $"{Shown(look.Now)} → {Shown(fix.Value)}",
        FixState.Same when applied is not null => Texts.F("{0} (set by WiReWrap, before: {1})", Shown(fix.Value), applied.Before ?? Texts.T("not there")),
        FixState.Same => Texts.F("{0} (already set)", Shown(fix.Value)),
        FixState.Missing when fix.IsRegistry => Texts.T("the game has no such key in the registry"),
        FixState.Missing => Texts.T("file or section not found. Many games write it at their first start."),
        FixState.Unreadable => Texts.T("cannot be read at the moment"),
        _ => Texts.T("does not seem to belong to this game and is not changed"),
    });
    public string Target => look.Edit is { } e ? (fix.IsRegistry ? e.Target : Path.GetFullPath(e.Target)) : fix.Place;

    private static string Shown(string? value) => value switch { null => Texts.T("(not there)"), "" => Texts.T("(empty)"), _ => value };

    public void Refresh() => Raise("");
}
