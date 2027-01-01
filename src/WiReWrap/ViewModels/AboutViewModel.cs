using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

public sealed class AboutViewModel : ObservableObject
{
    private readonly MainViewModel _main;

    public AboutViewModel(MainViewModel main)
    {
        _main = main;
        Job = new Job(main);
        MakeReport = new Command(async () => { if (await main.CreateReportAsync(Job, null) is { } file) main.Open(file); }, () => Job.IsIdle);
        Open = new Command(p => main.Open((string)p!));
    }

    public Job Job { get; }
    public ICommand MakeReport { get; }

    public bool IsInStartMenu
    {
        get => _main.Shortcuts.IsInStartMenu;
        set
        {
            try
            {
                if (value) _main.Shortcuts.AddToStartMenu();
                else _main.Shortcuts.RemoveFromStartMenu();
                _main.Tell(value ? Texts.T("WiReWrap is in the Start menu.") : Texts.T("WiReWrap is no longer in the Start menu."));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException) { _main.Fail(e, "Changing the Start menu"); }
            Raise();
        }
    }

    public void RefreshTexts() => Raise("");
    public bool IsBeta => AppInfo.Build.IsBeta;
    public string BetaText => AppInfo.BetaText;
    public string Version => Texts.F("Version {0}", AppInfo.Build.Version);
    public ICommand Open { get; }
}
