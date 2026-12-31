using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WiReWrap.ViewModels;

namespace WiReWrap.Views;

public partial class OptionsPage
{
    public OptionsPage()
    {
        InitializeComponent();
        // (one view serves all wrappers)
        DataContextChanged += (_, _) => Scroll.ScrollToTop();
    }

    private void OnFieldLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement { IsKeyboardFocusWithin: false, DataContext: OptionViewModel option }) option.EndTyping();
    }

    /// <summary>The button is about to disappear, and the keyboard focus would go with it.</summary>
    private void OnReset(object sender, RoutedEventArgs e)
    {
        if (sender is Button { IsKeyboardFocused: true, Parent: Panel row }) (row.Children[0] as FrameworkElement)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }
}
