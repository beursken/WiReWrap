using System.Windows;
using WiReWrap.ViewModels;

namespace WiReWrap;

/// <summary>Asks for an entry of the user's own.</summary>
public partial class FixWindow
{
    public FixWindow(FixEditorViewModel editor)
    {
        InitializeComponent();
        DataContext = editor;
        Owner = Application.Current.MainWindow;
        ShowInTaskbar = false;
        Width = Math.Min(TextScale.Current.Fit(520), SystemParameters.WorkArea.Width);
        MaxHeight = Math.Min(TextScale.Current.Fit(760), SystemParameters.WorkArea.Height);
    }

    private void OnSave(object sender, RoutedEventArgs e) => DialogResult = true;
}
