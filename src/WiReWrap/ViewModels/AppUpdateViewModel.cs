using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>What this program is, as its build has noted it down.</summary>
public static class AppInfo
{
    public static AppBuild Build { get; } = new(Noted("GitHubRepository"), Noted("Standalone") == "true",
        typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0", Environment.ProcessPath ?? "");

    private static string Noted(string key) => typeof(AppInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value ?? "";
}

/// <summary>New versions of WiReWrap itself. Only a published build looks for them.</summary>
public sealed class AppUpdateViewModel : ObservableObject
{
    public const string Name = "WiReWrap";
    private readonly MainViewModel _main;
    private readonly AppBuild _build;
    private Release? _latest;

    public Job Job { get; }
    public ICommand Install { get; }
    public ICommand OpenPage { get; }

    public AppUpdateViewModel(MainViewModel main, AppBuild build)
    {
        (_main, _build) = (main, build);
        Job = new Job(main);
        IsOffered = build.CanUpdate;
        if (IsOffered) _latest = main.Settings.Checked.GetValueOrDefault(Name)?.Release;
        Install = new Command(() => InstallAsync().Go(), () => Job.IsIdle && HasUpdate);
        OpenPage = new Command(() => main.Open($"https://github.com/{_build.Repository}/releases"));
    }

    public bool IsOffered { get; }
    public bool HasUpdate => IsOffered && _latest is not null && VersionComparer.Instance.Compare(_build.Version, _latest.Version) < 0;
    public string VersionText => Texts.F("Version {0}", _build.Version);
    public string LatestText => _latest is null && _main.Settings.Checked.ContainsKey(Name) ? Texts.T("No version has been published on GitHub yet")
        : ComponentViewModel.Describe(_latest, HasUpdate);

    public async Task CheckAsync(CancellationToken stop)
    {
        _latest = await Task.Run(() => _main.Store.GetLatestAsync(_build, stop), stop);
        _main.Settings.Remember(Name, _latest);
        Refresh();
    }

    private async Task InstallAsync()
    {
        if (_latest is not { } release || !await _main.SettleOptionsAsync()) return;
        if (!await Job.RunAsync(Texts.F("Downloading {0} …", Name), async () =>
        {
            var (store, progress, stop) = (_main.Store, Job.Reporter, Job.Stop);
            var program = await Task.Run(() => store.FetchAppAsync(release, progress, stop), stop);
            Job.CanCancel = false;
            // (something may have been set during the download, and the new program is not to start beside this one)
            if (!await _main.SettleOptionsAsync()) throw new DeclinedException("");
            await _main.WriteAsync(() => SelfUpdate.Replace(_build.Exe, program));
            // (the new one would otherwise find this one still running, and end)
            WiReWrap.App.Release();
            Process.Start(new ProcessStartInfo(_build.Exe) { UseShellExecute = true })?.Dispose();
        }, canCancel: true)) return;
        Application.Current.MainWindow?.Close();
    }

    public void Refresh() => RaiseAll(nameof(HasUpdate), nameof(VersionText), nameof(LatestText));
}
