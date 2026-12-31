using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

public sealed class AboutViewModel : ObservableObject
{
    public AboutViewModel(MainViewModel main)
    {
        Job = new Job(main);
        MakeReport = new Command(async () => { if (await main.CreateReportAsync(Job, null) is { } file) main.Open(file); }, () => Job.IsIdle);
        Open = new Command(p => main.Open((string)p!));
    }

    public Job Job { get; }
    public ICommand MakeReport { get; }
    public void RefreshTexts() => Raise("");
    public bool IsBeta => AppInfo.Build.IsBeta;
    public string BetaText => AppInfo.BetaText;
    public string Version => Texts.F("Version {0}", AppInfo.Build.Version);
    public ICommand Open { get; }
}
