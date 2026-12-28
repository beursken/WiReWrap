using System.Windows;
using WiReWrap.Core;
using WiReWrap.ViewModels;

namespace WiReWrap;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is [Elevation.Switch, var file, var hash])
        {
            // the second, elevated start: one job, no window
            var code = 0;
            try { Elevation.RunJobFile(file, hash); }
            catch (Exception x)
            {
                code = 1;
                MessageBox.Show(x.Message, "WiReWrap", MessageBoxButton.OK, MessageBoxImage.Warning);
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
        DispatcherUnhandledException += (_, x) =>
        {
            x.Handled = true;
            ErrorLog.Write(paths, x.Exception, "Unexpected");
            MessageBox.Show(x.Exception.Message, Texts.T("Unexpected error"), MessageBoxButton.OK, MessageBoxImage.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { if (x.ExceptionObject is Exception fatal) ErrorLog.Write(paths, fatal, "Unexpected, the program ended"); };
        TaskScheduler.UnobservedTaskException += (_, x) => ErrorLog.Write(paths, x.Exception, "Unexpected, in the background");
        var main = new MainViewModel(paths);
        MainWindow = new MainWindow { DataContext = main };
        MainWindow.Show();
        _ = main.StartAsync();
        if (AppInfo.Build.CanUpdate) _ = SelfUpdate.CleanUpAsync(AppInfo.Build.Exe);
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
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
    }
}
