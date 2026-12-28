using System.ComponentModel;
using WiReWrap.ViewModels;

namespace WiReWrap;

public partial class MainWindow
{
    public MainWindow() => InitializeComponent();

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
