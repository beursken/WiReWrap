using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>One question instead of two pages of options: what do you listen with?</summary>
public sealed class ProfilesViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private Profile? _current;

    public ProfilesViewModel(MainViewModel main)
    {
        _main = main;
        Job = new Job(main);
        Profiles = [.. Profile.All.Select(p => new ProfileViewModel(this, p))];
    }

    public Job Job { get; }
    public IReadOnlyList<ProfileViewModel> Profiles { get; }
    private bool IsKnown { get; set; }
    public bool IsOwn => IsKnown && _current is null;
    public string Overridden { get; private set; } = "";
    public bool HasOverridden => Overridden.Length > 0;

    internal Computer? Pc => _main.Computer.Info;
    internal void RefreshComputer()
    {
        foreach (var p in Profiles) p.Refresh();
    }

    internal bool IsCurrent(Profile p) => _current == p;

    internal async Task ChooseAsync(Profile p)
    {
        if (await Job.RunAsync(Texts.T("Saving …"), () => _main.WriteAsync(() => p.Apply(_main.Paths))))
        {
            _main.Real.Load(keepEdits: true);
            _main.Alsoft.Load(keepEdits: true);
            _main.Tell(Texts.F("“{0}” now applies to all games with reAL, DSOAL and OpenAL Soft, from their next start.", Texts.T(p.Title)));
        }
        await RefreshAsync();
    }

    public void Refresh() => RefreshAsync().Go();

    private int _refresh;

    private async Task RefreshAsync()
    {
        var id = ++_refresh;
        var paths = _main.Paths;
        var games = _main.Games.Games.Select(g => (g.Exe, g.Title)).ToList();
        var (current, own) = await Task.Run(() => (Profile.Detect(paths), games.Where(g => Profile.IsOverridden(g.Exe)).Select(g => g.Title).Distinct().Order().ToList()));
        if (id != _refresh) return;
        _current = current;
        Overridden = own.Count == 0 ? "" : Texts.F("These games have settings of their own, which take precedence: {0}", string.Join(", ", own));
        IsKnown = true;
        Raise("");
        foreach (var p in Profiles) p.Refresh();
    }
}

public sealed class ProfileViewModel(ProfilesViewModel owner, Profile profile) : ObservableObject
{
    public string Title => Texts.T(profile.Title);
    /// <summary>What screen readers call the entry in the list.</summary>
    public override string ToString() => Title;
    public string Help => Texts.T(profile.Help);
    public bool IsSelected { get => owner.IsCurrent(profile); set { if (value && !IsSelected) owner.ChooseAsync(profile).Go(); } }
    public bool IsPossible => IsSelected || Limit is null;
    public string? Limit => Suitability.Of(profile, owner.Pc);
    public bool HasLimit => Limit is not null;
    public string SpokenHelp => Limit is { } l ? $"{Help} {l}" : Help;
    public void Refresh() => Raise("");
}
