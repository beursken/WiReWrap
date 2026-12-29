using System.Windows.Controls;
using System.Windows.Input;
using WiReWrap.ViewModels;

namespace WiReWrap.Views;

public partial class GamesPage
{
    private GamesViewModel? _games;

    public GamesPage()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Unfollow();
            _games = DataContext as GamesViewModel;
            if (_games is not null) _games.Leaving += KeepNote;
        };
        Unloaded += (_, _) => Unfollow();
    }

    private void Unfollow()
    {
        if (_games is not null) _games.Leaving -= KeepNote;
        _games = null;
    }

    /// <summary>A note is taken over when its field is left. A game that is dragged into the window does not wait for that.</summary>
    private void KeepNote() => Note.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();

    internal void GoToFilter()
    {
        FilterBox.Focus();
        FilterBox.SelectAll();
    }

    private void OnFilterKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || FilterBox.Text.Length == 0) return;
        FilterBox.Clear();
        e.Handled = true;
    }
}
