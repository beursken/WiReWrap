using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using WiReWrap.Core;
using WiReWrap.ViewModels;
using WiReWrap.Views;

namespace WiReWrap;

public partial class MainWindow
{
    public MainWindow()
    {
        InitializeComponent();
        FitText();
        var (width, height) = (TextScale.Current.Fit(1120), TextScale.Current.Fit(740));
        (Width, Height) = (Math.Min(width, SystemParameters.WorkArea.Width), Math.Min(height, SystemParameters.WorkArea.Height));
    }

    /// <summary>Larger text needs a larger window, as far as the screen allows.</summary>
    private void FitText()
    {
        MinWidth = Math.Min(TextScale.Current.Fit(740), SystemParameters.WorkArea.Width);
        MinHeight = Math.Min(TextScale.Current.Fit(480), SystemParameters.WorkArea.Height);
        FitPane();
    }

    // ---------------------------------------------------------------- the pane with the pages

    private static DependencyProperty Flag(string name) => DependencyProperty.Register(name, typeof(bool), typeof(MainWindow));
    private static readonly DependencyProperty IsNarrowProperty = Flag(nameof(IsNarrow)), IsCompactProperty = Flag(nameof(IsCompact)), HasNamesProperty = Flag(nameof(HasNames));
    /// <summary>Less than the width from which Windows' own programs show the names of their pages all the time.</summary>
    public bool IsNarrow { get => (bool)GetValue(IsNarrowProperty); private set => SetValue(IsNarrowProperty, value); }
    /// <summary>Whether only the signs are shown.</summary>
    public bool IsCompact { get => (bool)GetValue(IsCompactProperty); private set => SetValue(IsCompactProperty, value); }
    public bool HasNames { get => (bool)GetValue(HasNamesProperty); private set => SetValue(HasNamesProperty, value); }
    private bool _isPaneOpen;

    private void FitPane()
    {
        IsNarrow = ActualWidth > 0 && ActualWidth < TextScale.Current.Fit(1008);
        _isPaneOpen &= IsNarrow;
        IsCompact = IsNarrow && !_isPaneOpen;
        HasNames = !IsCompact;
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        FitPane();
    }

    private void OnPaneButton(object sender, RoutedEventArgs e)
    {
        _isPaneOpen = !_isPaneOpen;
        FitPane();
    }

    private void OnPageChosen(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        _isPaneOpen = false;
        FitPane();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (DataContext is MainViewModel { Settings.Window: { } place }) Placement.Set(this, place);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (DataContext is not MainViewModel main) return;
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            main.ShownPage = ViewModels.Page.Games;
            // (the page may only just be made)
            Dispatcher.InvokeAsync(() => FindPage<GamesPage>(PageHost)?.GoToFilter(), DispatcherPriority.Loaded);
        }
        else if (e.Key == Key.F5 && Keyboard.Modifiers == ModifierKeys.None && main.ShownPage switch { ViewModels.Page.Games => main.Games.Scan, ViewModels.Page.Updates => main.Updates.Check, ViewModels.Page.Computer => main.Computer.Refresh, _ => null } is { } command)
        {
            if (command.CanExecute(null)) command.Execute(null);
        }
        else return;
        e.Handled = true;
    }

    private static T? FindPage<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if ((child as T ?? FindPage<T>(child)) is { } page) return page;
        }
        return null;
    }

    /// <summary>Back from the settings of Windows, the text size may be another one.</summary>
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        TextScale.Current.Refresh();
        FitText();
        (DataContext as MainViewModel)?.Games.LookForUpdate();
        (DataContext as MainViewModel)?.Computer.LookAgain();
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && DataContext is MainViewModel { CanDrop: true } ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        if (DataContext is MainViewModel main && e.Data.GetData(DataFormats.FileDrop) is string[] files) main.DropAsync(files).Go();
    }

    /// <summary>Files that are being changed are finished before the program ends.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (!e.Cancel && DataContext is MainViewModel m && Placement.Of(this) is { } place && place != m.Settings.Window)
        {
            m.Settings.Window = place;
            m.SaveSettings();
        }
        if (e.Cancel || DataContext is not MainViewModel main) return;
        // (what is being typed counts only once its field is left)
        FocusManager.SetFocusedElement(this, null);
        if (main.HasUnsaved)
        {
            e.Cancel = true;
            // (a window cannot be closed anew while it is closing)
            await Dispatcher.Yield();
            if (await main.SettleOptionsAsync()) Close();
            return;
        }
        if (main.Games.IsChangingMany)
        {
            e.Cancel = true;
            await Dispatcher.Yield();
            if (main.Games.IsChangingMany && !main.Ask(new(Texts.T("Close WiReWrap?"), Texts.T("Several games are being changed one after the other. The one in progress will be finished, the others stay as they are."),
                Texts.T("Close"), Texts.T("Go on")))) return;
            IsEnabled = false;
            await main.Games.StopManyAsync();
            Close();
            return;
        }
        if (!main.IsWriting) return;
        e.Cancel = true;
        IsEnabled = false;
        await main.WriteAsync(() => { });
        Close();
    }
}
