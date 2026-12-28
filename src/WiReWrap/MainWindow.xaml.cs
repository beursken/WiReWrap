using System.ComponentModel;
using System.Windows;
using WiReWrap.ViewModels;

namespace WiReWrap;

public partial class MainWindow
{
    public MainWindow() => InitializeComponent();

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && DataContext is MainViewModel { Games.Job.IsIdle: true } ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        if (DataContext is MainViewModel main && e.Data.GetData(DataFormats.FileDrop) is string[] files) _ = main.Games.DropAsync(files);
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
