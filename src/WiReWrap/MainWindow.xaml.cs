using System.ComponentModel;
using System.Windows;
using WiReWrap.ViewModels;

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
        MinWidth = Math.Min(TextScale.Current.Fit(860), SystemParameters.WorkArea.Width);
        MinHeight = Math.Min(TextScale.Current.Fit(540), SystemParameters.WorkArea.Height);
    }

    /// <summary>Back from the settings of Windows, the text size may be another one.</summary>
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        TextScale.Current.Refresh();
        FitText();
        (DataContext as MainViewModel)?.Games.LookForUpdate();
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
        if (e.Cancel || DataContext is not MainViewModel { IsWriting: true } main) return;
        e.Cancel = true;
        IsEnabled = false;
        await main.WriteAsync(() => { });
        Close();
    }
}
