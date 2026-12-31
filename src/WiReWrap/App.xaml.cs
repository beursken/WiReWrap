using System.Windows;
using WiReWrap.Core;
using WiReWrap.ViewModels;

namespace WiReWrap;

public partial class App : Application
{
    public App()
    {
        var isElevated = Environment.GetCommandLineArgs().Contains(Elevation.Switch);
        if (!isElevated) ErrorLog.Place = AppPaths.Default();
        // (before anything else, so that there is no end without a word)
        AppDomain.CurrentDomain.UnhandledException += (_, x) =>
        {
            if (x.ExceptionObject is not Exception fatal) return;
            ErrorLog.Note(fatal, "Unexpected, the program ended");
            MessageBox.Show(Trouble.TextOf(fatal, LogFile), Texts.T("Unexpected error"), MessageBoxButton.OK, MessageBoxImage.Error);
        };
        TaskScheduler.UnobservedTaskException += (_, x) => ErrorLog.Note(x.Exception, "Unexpected, in the background");
        if (!isElevated) DispatcherUnhandledException += OnUnexpected;
        Motion.Settle();
    }

    private static string? LogFile => ErrorLog.Place is { } paths ? ErrorLog.FileOf(paths) : null;

    /// <summary>Shows it at the top of the window like any other trouble. Without a window there is nothing to go on with.</summary>
    private void OnUnexpected(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs x)
    {
        x.Handled = true;
        if (MainWindow is { IsLoaded: true, DataContext: MainViewModel main })
        {
            main.Fail(x.Exception, "Unexpected");
            return;
        }
        ErrorLog.Note(x.Exception, "Unexpected, at the start");
        QuestionWindow.Tell(Texts.T("Unexpected error"), Trouble.TextOf(x.Exception, LogFile));
        Shutdown(1);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [Elevation.Switch, var file, var hash])
        {
            // the second, elevated start: one job, no window
            var code = 0;
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            // (the language of Windows, until the job names the chosen one)
            Texts.Current.Use(null);
            try { Elevation.RunJobFile(file, hash); }
            catch (Exception x)
            {
                code = Trouble.ExitCodeOf(x);
                QuestionWindow.Tell(Texts.T("Change with administrator rights"), Trouble.TextOf(x));
            }
            Shutdown(code);
            return;
        }
        var paths = AppPaths.Default();
        _instance = SingleInstance.TryTake(paths, () => Dispatcher.BeginInvoke(ShowWindow));
        if (_instance is null)
        {
            Shutdown();
            return;
        }
        var main = new MainViewModel(paths);
        MainWindow = new MainWindow { DataContext = main };
        MainWindow.Show();
        main.TellOfBeta(AppInfo.Build);
        main.StartAsync().Go();
        if (AppInfo.Build.CanUpdate) SelfUpdate.CleanUpAsync(AppInfo.Build.Exe).Go();
    }

    private static SingleInstance? _instance;

    /// <summary>Lets another start of the program through, before this one has ended.</summary>
    internal static void Release()
    {
        _instance?.Dispose();
        _instance = null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Release();
        base.OnExit(e);
    }

    /// <summary>The program was started a second time.</summary>
    private void ShowWindow()
    {
        if (MainWindow is not { } w) return;
        // (a window that filled the screen does so again)
        if (w.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(w);
        w.Activate();
    }
}
