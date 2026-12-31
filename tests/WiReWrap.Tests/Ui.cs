using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WiReWrap.Core;
using WiReWrap.ViewModels;
using Xunit;

namespace WiReWrap.Tests;

/// <summary>One at a time, and after all other tests: there is only one program with one thread for its windows.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class UiCollection : ICollectionFixture<Ui>
{
    public const string Name = "Window";
}

/// <summary>The program without its start: no search on this computer, no question to the net, nothing of the user's own.</summary>
public sealed class Ui : IDisposable
{
    private const string Home = "WIREWRAP_HOME";
    private readonly TempDir _home = new();
    private readonly string? _oldHome = Environment.GetEnvironmentVariable(Home);
    private readonly Thread _thread;
    private readonly BindingErrors _errors = new();
    private Dispatcher _dispatcher = null!;

    public Ui()
    {
        Environment.SetEnvironmentVariable(Home, _home.Path);
        var ready = new TaskCompletionSource();
        _thread = new Thread(() =>
        {
            try
            {
                _dispatcher = Dispatcher.CurrentDispatcher;
                PresentationTraceSources.Refresh();
                PresentationTraceSources.DataBindingSource.Listeners.Add(_errors);
                PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
                // (WPF puts the start of the program into the queue here; it must not come to that)
                var start = new List<DispatcherOperation>();
                void Collect(object? s, DispatcherHookEventArgs e) => start.Add(e.Operation);
                _dispatcher.Hooks.OperationPosted += Collect;
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                _dispatcher.Hooks.OperationPosted -= Collect;
                foreach (var o in start) o.Abort();
                app.InitializeComponent();
                ready.SetResult();
            }
            catch (Exception e)
            {
                ready.SetException(e);
                return;
            }
            Dispatcher.Run();
        }) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Task.GetAwaiter().GetResult();
    }

    /// <summary>Does something with a window outside the screen. No trouble may be shown and no binding may fail in the meantime.</summary>
    public async Task RunAsync(Func<MainViewModel, MainWindow, TempDir, Task> work)
    {
        using var games = new TempDir();
        await _dispatcher.InvokeAsync(async () =>
        {
            _errors.Lines.Clear();
            var paths = new AppPaths(games["data"], games["roaming"]);
            // (what is registered here has no effect on Windows)
            var classes = $@"Software\WiReWrapTest-{Guid.NewGuid():N}";
            var main = new MainViewModel(paths, new ComponentStore(paths, new Fake(_ => null)), new SystemIntegration(paths, classes), new CompatibilityStore(classes + @"\Layers")) { Ask = q => throw new InvalidOperationException("Not expected: " + q.Text), AskOrBack = q => throw new InvalidOperationException("Not expected: " + q.Text) };
            main.Language = main.Languages.First(l => l.Code == "en");
            var window = new MainWindow { DataContext = main, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -8000, Top = -8000 };
            Application.Current.MainWindow = window;
            window.Show();
            try
            {
                await work(main, window, games);
                Assert.False(main.IsError, main.Message);
                Assert.Empty(_errors.Lines);
            }
            finally
            {
                main.AskOrBack = _ => false;
                await main.SettleOptionsAsync();
                window.Close();
                // (the last settings are being written)
                await main.WriteAsync(() => { });
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(classes, false);
            }
        }).Task.Unwrap().WaitAsync(TimeSpan.FromMinutes(1));
    }

    /// <summary>Until nobody at this computer holds Shift, Ctrl or Alt: a key means something else with it.</summary>
    public static async Task KeysFreeAsync()
    {
        while (System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None) await Task.Delay(20);
    }

    /// <summary>Until everything asked for is laid out and shown.</summary>
    public static async Task ShownAsync() => await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    public static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in All<T>(child)) yield return deeper;
        }
    }

    public void Dispose()
    {
        _dispatcher.InvokeShutdown();
        _thread.Join(5000);
        ErrorLog.Place = null;
        Environment.SetEnvironmentVariable(Home, _oldHome);
        _home.Dispose();
    }

    private sealed class BindingErrors : TraceListener
    {
        public List<string> Lines { get; } = [];
        public override void Write(string? message) { }
        public override void WriteLine(string? message) => Lines.Add(message ?? "");
    }
}
