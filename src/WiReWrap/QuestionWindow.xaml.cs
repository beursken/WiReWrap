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
    /// <summary>A third answer that leaves everything as it is, where "Dont" already decides something.</summary>
    public string? Back { get; init; }
}

/// <summary>A question or an error in a window of its own, in the design of the program.</summary>
public partial class QuestionWindow
{
    private QuestionWindow(string title, string text, string dont)
    {
        InitializeComponent();
        MakeDialog(this, title, 640);
        (Heading.Text, Body.Text, Dont.Content) = (title, text, dont);
        AutomationProperties.SetHelpText(this, text);
    }

    /// <summary>What all dialogs of the program have in common.</summary>
    internal static void MakeDialog(Window dialog, string title, double maxHeight)
    {
        dialog.Width = Math.Min(TextScale.Current.Fit(520), SystemParameters.WorkArea.Width);
        dialog.MaxHeight = Math.Min(TextScale.Current.Fit(maxHeight), SystemParameters.WorkArea.Height);
        // (read out when the window opens)
        AutomationProperties.SetName(dialog, title);
        AutomationProperties.SetIsDialog(dialog, true);
        // (a question may come up while another is open)
        if (Application.Current.Windows.OfType<Window>().LastOrDefault(w => w != dialog && w.IsVisible) is { } owner) (dialog.Owner, dialog.ShowInTaskbar) = (owner, false);
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }

    private bool? _answer;

    public static bool Ask(Question q) => AskOrBack(q) == true;

    /// <summary>Null if the user has taken the way back.</summary>
    public static bool? AskOrBack(Question q)
    {
        var w = new QuestionWindow(q.Title, q.Text, q.Dont);
        w.SetSign(q.IsWarning ? "\uE7BA" : "\uE9CE", q.IsWarning ? "SystemFillColorCautionBrush" : SystemParameters.HighContrast ? SystemColors.WindowTextBrushKey : "AccentFillColorDefaultBrush");
        w.Do.Content = q.Do;
        w.SetDefault(q.IsDoDefault ? w.Do : w.Dont);
        if (q.Back is not null)
        {
            (w.Back.Content, w.Back.Visibility) = (q.Back, Visibility.Visible);
            (w.Dont.IsCancel, w.Back.IsCancel) = (false, true);
        }
        w.ShowDialog();
        return w._answer;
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

    private void OnDo(object sender, RoutedEventArgs e) => Close(true);
    private void OnDont(object sender, RoutedEventArgs e) => Close(false);

    private void Close(bool answer)
    {
        _answer = answer;
        DialogResult = answer;
    }
}
