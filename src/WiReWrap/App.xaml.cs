using System.Windows;
using WiReWrap.Core;
using WiReWrap.ViewModels;

namespace WiReWrap;

public partial class App : Application
{
    public App()
    {
        ErrorLog.Place = AppPaths.Default();
        // (before anything else, so that there is no end without a word)
        AppDomain.CurrentDomain.UnhandledException += (_, x) =>
        {
            if (x.ExceptionObject is not Exception fatal) return;
            ErrorLog.Note(fatal, "Unexpected, the program ended");
            MessageBox.Show(Trouble.TextOf(fatal, LogFile), Texts.T("Unexpected error"), MessageBoxButton.OK, MessageBoxImage.Error);
        };
        TaskScheduler.UnobservedTaskException += (_, x) => ErrorLog.Note(x.Exception, "Unexpected, in the background");
        DispatcherUnhandledException += OnUnexpected;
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
        var paths = AppPaths.Default();
        var game = e.Args is [OwnShortcuts.Play, var exe] ? exe : null;
        _instance = SingleInstance.TryTake(paths, g => Dispatcher.BeginInvoke(() => ShowWindow(g)), game);
        if (_instance is null)
        {
            Shutdown();
            return;
        }
        var main = new MainViewModel(paths);
        MainWindow = new MainWindow { DataContext = main };
        MainWindow.Show();
        if (game is null) main.TellOfBeta(AppInfo.Build);
        main.StartAsync().Go();
        if (game is not null) main.Games.PlayAsync(game).Go();
        Task.Run(main.Shortcuts.RepairStartMenu).Go();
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
    /// <param name="game">What for, if it was by the shortcut of a game.</param>
    private void ShowWindow(string? game)
    {
        if (MainWindow is not { } w) return;
        // (a window that filled the screen does so again)
        if (w.WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(w);
        w.Activate();
        if (game is not null && w.DataContext is MainViewModel main) main.Games.PlayAsync(game).Go();
    }
}
