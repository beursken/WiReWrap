using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace WiReWrap;

/// <summary>A field for a number, which the arrow keys change by 1 and the page keys by 10, as in the NumberBox of WinUI.</summary>
public sealed class NumberBox : TextBox
{
    /// <summary>Changes the value by its parameter.</summary>
    public static readonly DependencyProperty StepProperty = DependencyProperty.Register(nameof(Step), typeof(ICommand), typeof(NumberBox));
    public ICommand? Step { get => (ICommand?)GetValue(StepProperty); set => SetValue(StepProperty, value); }

    public NumberBox() => SetResourceReference(StyleProperty, typeof(TextBox));

    /// <summary>The two buttons stand where a text field has the one that empties it.</summary>
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        if (GetTemplateChild("DeleteButton") is UIElement delete) delete.Visibility = Visibility.Collapsed;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var by = e.Key switch { Key.Up => 1, Key.Down => -1, Key.PageUp => 10, Key.PageDown => -10, _ => 0 };
        if (by == 0 || Keyboard.Modifiers != ModifierKeys.None || Step is not { } step) return;
        e.Handled = true;
        step.Execute(by);
        SelectAll();
        // (screen readers say on their own only what is typed)
        UIElementAutomationPeer.FromElement(this)?.RaiseNotificationEvent(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, Text, nameof(Step));
    }
}
