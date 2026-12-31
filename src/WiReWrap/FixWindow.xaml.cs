using System.Windows;
using System.Windows.Controls;
using WiReWrap.Core;
using WiReWrap.ViewModels;

namespace WiReWrap;

/// <summary>Asks for an entry of the user's own.</summary>
public partial class FixWindow
{
    public FixWindow(FixEditorViewModel editor)
    {
        InitializeComponent();
        DataContext = editor;
        QuestionWindow.MakeDialog(this, Texts.T("Entry of your own"), 760);
        Loaded += (_, _) => First.Focus();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var editor = (FixEditorViewModel)DataContext;
        // (Enter does not leave the field in which the place is being typed)
        if (editor.IsFile) FileBox.GetBindingExpression(ComboBox.TextProperty)?.UpdateSource();
        else RegistryBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (editor.IsReady) DialogResult = true;
    }
}
