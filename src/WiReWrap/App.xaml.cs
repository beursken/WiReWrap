using System.Windows;
using System.Windows.Threading;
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
        DispatcherUnhandledException += OnUnhandled;
        var main = new MainViewModel(AppPaths.Default());
        MainWindow = new MainWindow { DataContext = main };
        MainWindow.Show();
        _ = main.StartAsync();
        if (AppInfo.Build.CanUpdate) _ = SelfUpdate.CleanUpAsync(AppInfo.Build.Exe);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        MessageBox.Show(e.Exception.Message, Texts.T("Unexpected error"), MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
