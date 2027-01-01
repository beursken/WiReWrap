using System.Windows.Input;
using Microsoft.Win32;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

public sealed class UpdatesViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    public IReadOnlyList<ComponentViewModel> Components { get; }
    /// <summary>WiReWrap itself, the projects, and what comes from Microsoft.</summary>
    public IReadOnlyList<object> Cards => field ??= [.. App.IsOffered ? new object[] { App } : [], .. Components, Runtime];
    public ComponentViewModel Of(ComponentKind kind) => Components.First(c => c.Kind == kind);
    public RuntimeViewModel Runtime { get; }
    public AppUpdateViewModel App { get; }
    public Job Job { get; }
    public Job GamesJob { get; }
    public ICommand Check { get; }
    public ICommand UpdateGames { get; }
    public ICommand TakePackages { get; }
    public ICommand TakeFolder { get; }

    public UpdatesViewModel(MainViewModel main)
    {
        _main = main;
        Job = new Job(main);
        GamesJob = new Job(main);
        Components = [.. Enum.GetValues<ComponentKind>().Select(k => new ComponentViewModel(main, k))];
        Runtime = new RuntimeViewModel(main);
        App = new AppUpdateViewModel(main, AppInfo.Build);
        Check = new Command(() => CheckAsync(quiet: false).Go(), () => Job.IsIdle);
        UpdateGames = new Command(() => UpdateGamesAsync().Go(), () => GamesJob.IsIdle && Outdated.Any());
        TakePackages = new Command(() =>
        {
            var d = new OpenFileDialog { Title = Texts.T("Choose packages of the wrappers"), Filter = Texts.T("Packages") + "|*.zip;*.rar;*.7z;*.tar.gz;dinput.dll", Multiselect = true };
            if (d.ShowDialog() == true) TakeAsync(d.FileNames).Go();
        }, () => Job.IsIdle);
        TakeFolder = new Command(() =>
        {
            var d = new OpenFolderDialog { Title = Texts.T("Choose a folder with packages or unpacked wrappers") };
            if (d.ShowDialog() == true) TakeAsync([d.FolderName]).Go();
        }, () => Job.IsIdle);
    }

    public bool CheckOnStart
    {
        get => _main.Settings.CheckUpdatesOnStart;
        set
        {
            _main.Settings.CheckUpdatesOnStart = value;
            _main.SaveSettings();
        }
    }

    public bool HasUpdate => App.HasUpdate || Components.Any(c => c.HasUpdate);
    /// <summary>What the dot in the side bar says.</summary>
    public string NewsText => HasUpdate ? Texts.T("There is a new version") : "";

    /// <summary>
    /// Nothing comes with the program, and nothing is fetched unasked: a project is downloaded when it is first set up
    /// for a game. At the start only those that are here already are looked after, and each is asked once a day at most:
    /// GitHub answers only 60 questions an hour.
    /// </summary>
    public Task StartAsync() => _main.Settings.CheckUpdatesOnStart ? CheckAsync(quiet: true) : Task.CompletedTask;

    public async Task CheckAsync(bool quiet)
    {
        var due = Components.Where(c => !quiet || c.Installed is not null && _main.Settings.IsDue(c.Name, DateTime.Now)).Select(c => (Func<Task>)(() => c.CheckAsync(Job.Stop))).ToList();
        if (App.IsOffered && (!quiet || _main.Settings.IsDue(AppUpdateViewModel.Name, DateTime.Now))) due.Add(() => App.CheckAsync(Job.Stop));
        if (due.Count == 0) return;
        var ok = await Job.RunAsync(Texts.T("Checking for updates …"), async () =>
        {
            try { await Task.WhenAll(due.Select(check => check())); }
            catch (UserException e) when (quiet && e.IsLimit) { _main.Settings.LimitedAt = DateTimeOffset.Now; }
            // (offline at the start is no reason to complain)
            catch (UserException e) when (quiet) { ErrorLog.Note(e, "Checking for updates at the start"); }
            finally { _main.SaveSettings(); }
        }, canCancel: true);
        Refresh();
        if (ok && !quiet) _main.Tell(HasUpdate ? Texts.T("There is a new version") : Texts.T("Everything is up to date."));
    }

    /// <summary>Takes over packages and folders that the user already has, so that they need not be downloaded.</summary>
    public async Task TakeAsync(IReadOnlyList<string> paths)
    {
        var (packages, said, hasFailed) = (new List<LocalPackage>(), new List<string>(), false);
        void Failed(Exception e)
        {
            hasFailed = true;
            _main.Fail(e, "Taking over packages");
        }
        // (one that is damaged does not keep the others from being taken)
        async Task Each(Func<Task> work)
        {
            try { await work(); }
            catch (Exception e) when (!Job.IsUsersWish(e)) { Failed(e); }
        }
        var ok = await Job.RunAsync(Texts.T("Looking through your files …"), async () =>
        {
            var stop = Job.Stop;
            try
            {
                foreach (var path in paths) await Each(async () =>
                {
                    var (found, extras, failed) = await Task.Run(() => _main.Store.OpenAsync(path, stop), stop);
                    packages.AddRange(found);
                    said.AddRange(extras.Select(e => Texts.F("{0} was taken over from {1}.", Extra.Of(e).PackageName, path)));
                    foreach (var e in failed) Failed(e);
                });
                // (of several versions the newest)
                foreach (var kind in packages.GroupBy(p => p.Kind)) await Each(async () => said.Add(await Of(kind.Key).TakeAsync(kind.MaxBy(p => p.Version, VersionComparer.Instance)!, stop)));
            }
            finally { await Task.Run(() => packages.ForEach(p => p.Dispose())); }
        }, canCancel: true);
        Refresh();
        if (said.Count > 0) _main.Tell(string.Join("\n", said));
        else if (ok && !hasFailed) _main.Tell(Texts.F("No wrapper was found in {0}. Suitable are the packages as the projects offer them, and folders into which they were unpacked completely.", string.Join(", ", paths)), true);
    }

    private IEnumerable<GameViewModel> Outdated => _main.Games.Games.Where(g => Components.Any(c =>
        g.State.VersionOf(c.Kind) is { } inGame && c.Installed is { } here && VersionComparer.Instance.Compare(inGame, here) < 0));

    public string OutdatedText => Outdated.Count() is var n and > 0 ? Texts.N(n, "{0} game still uses an older version.", "{0} games still use an older version.") : "";
    public bool HasOutdated => Outdated.Any();

    public Task UpdateGamesAsync() => _main.Games.ApplyManyAsync(Outdated.Select(g => (g, g.State.Wanted)).ToList(), GamesJob, n => Texts.N(n, "{0} game updated.", "{0} games updated."));

    public void Refresh()
    {
        foreach (var c in Components) c.Refresh();
        Runtime.Refresh();
        App.Refresh();
        RaiseAll(nameof(HasUpdate), nameof(NewsText), nameof(OutdatedText), nameof(HasOutdated));
        CommandManager.InvalidateRequerySuggested();
    }
}
