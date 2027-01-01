using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>Microsoft's Visual C++ runtime, which belongs to Windows and not to a game's folder.</summary>
public sealed class RuntimeViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    public Job Job { get; }
    public ICommand Install { get; }
    public ICommand OpenPage { get; }

    public RuntimeViewModel(MainViewModel main)
    {
        _main = main;
        Job = new Job(main);
        Install = new Command(() => InstallAsync().Go(), () => Job.IsIdle);
        OpenPage = new Command(() => main.Open("https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist"));
    }

    private static readonly Bits[] Both = [Bits.X86, Bits.X64];

    public string Text32 => Describe(Texts.T("For 32-bit games: {0}"), Bits.X86);
    public string Text64 => Describe(Texts.T("For 64-bit games: {0}"), Bits.X64);
    private static string Describe(string text, Bits bits) => Texts.F(text, VcRuntime.Version(bits) ?? Texts.T("not installed"));
    public bool IsMissing => Both.Any(b => !VcRuntime.IsInstalled(b));
    public bool IsComplete => !IsMissing;
    public string JobText => Texts.T("Downloading the Visual C++ runtime …");

    /// <summary>Downloads Microsoft's setup and runs it, once for each architecture.</summary>
    public Task FetchAsync(IReadOnlyList<Bits> wanted) => Job.RunOrThrowAsync(JobText, async () =>
    {
        var restart = false;
        try
        {
            foreach (var bits in wanted)
            {
                var (store, progress, stop) = (_main.Store, Job.Reporter, Job.Stop);
                (Job.Text, Job.Progress, Job.CanCancel) = (JobText, 0, true);
                var setup = await Task.Run(() => store.FetchSetupAsync(OldPart.CppNow, bits, progress, stop), stop);
                Job.CanCancel = false;
                (Job.Text, Job.Progress) = (Texts.T("Microsoft’s setup is running …"), 0);
                restart |= await Task.Run(() => OldParts.InstallAsync(OldPart.CppNow, setup));
            }
        }
        catch (Exception e) when (restart && !Job.IsUsersWish(e)) { throw new UserException(_main.TextOf(e) + "\n" + Texts.T("Please restart Windows before you play."), e); }
        finally { Refresh(); }
        // (as an error it stays when the next message comes)
        if (restart) _main.Tell(Texts.T("The Visual C++ runtime is installed. Please restart Windows before you play."), error: true);
        else _main.Tell(Texts.T("The Visual C++ runtime is installed."));
    });

    private async Task InstallAsync()
    {
        // (what is there is brought up to date only if nothing is missing)
        var missing = Both.Where(b => !VcRuntime.IsInstalled(b)).ToList();
        try { await Job.WantAsync(FetchAsync(missing.Count > 0 ? missing : Both)); }
        catch (Exception e) when (Job.IsUsersWish(e)) { }
        catch (Exception e) { _main.Fail(e, JobText); }
    }

    public void Refresh() => RaiseAll(nameof(Text32), nameof(Text64), nameof(IsMissing), nameof(IsComplete));
}
