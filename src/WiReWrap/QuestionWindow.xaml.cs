using System.Windows;
using System.Windows.Automation;
using WiReWrap.Core;

namespace WiReWrap;

/// <summary>Something to decide. The answers say what they do; "Dont" is the one that is always safe.</summary>
public sealed record Question(string Title, string Text, string Do, string Dont)
{
    public bool IsWarning { get; init; }
    /// <summary>Whether Enter means "Do".</summary>
    public bool IsDoDefault { get; init; }
}

/// <summary>A question or an error in a window of its own, in the design of the program.</summary>
public partial class QuestionWindow
{
    private QuestionWindow(string title, string text, string dont)
    {
        InitializeComponent();
        Width = Math.Min(TextScale.Current.Fit(520), SystemParameters.WorkArea.Width);
        MaxHeight = Math.Min(TextScale.Current.Fit(640), SystemParameters.WorkArea.Height);
        (Heading.Text, Body.Text, Dont.Content) = (title, text, dont);
        // (read out when the window opens)
        AutomationProperties.SetName(this, title);
        AutomationProperties.SetHelpText(this, text);
        AutomationProperties.SetIsDialog(this, true);
        // (a question may come up while another is open)
        if (Application.Current.Windows.OfType<Window>().LastOrDefault(w => w != this && w.IsVisible) is { } owner) (Owner, ShowInTaskbar) = (owner, false);
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }

    public static bool Ask(Question q)
    {
        var w = new QuestionWindow(q.Title, q.Text, q.Dont);
        w.SetSign(q.IsWarning ? "\uE7BA" : "\uE9CE", q.IsWarning ? "SystemFillColorCautionBrush" : SystemParameters.HighContrast ? SystemColors.WindowTextBrushKey : "AccentFillColorDefaultBrush");
        w.Do.Content = q.Do;
        w.SetDefault(q.IsDoDefault ? w.Do : w.Dont);
        return w.ShowDialog() == true;
    }

    /// <summary>Tells of an error. If this window cannot be shown either, Windows' own is.</summary>
    public static void Tell(string title, string text)
    {
        try
        {
            var w = new QuestionWindow(title, text, Texts.T("Close"));
            w.SetSign("\uE783", "SystemFillColorCriticalBrush");
            w.Buttons.Children.Remove(w.Do);
            w.SetDefault(w.Dont);
            w.ShowDialog();
        }
        catch (Exception e)
        {
            ErrorLog.Note(e, "Showing an error");
            MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SetSign(string sign, object brush)
    {
        Sign.Text = sign;
        Sign.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
    }

    private void SetDefault(System.Windows.Controls.Button button)
    {
        button.IsDefault = true;
        button.SetResourceReference(StyleProperty, "AccentButtonStyle");
        Loaded += (_, _) => button.Focus();
    }

    private void OnDo(object sender, RoutedEventArgs e) => DialogResult = true;
}
