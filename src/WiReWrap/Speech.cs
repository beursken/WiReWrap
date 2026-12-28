using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Threading;

namespace WiReWrap;

/// <summary>Has screen readers say a text that appears or changes away from the keyboard focus. "LiveSetting" alone only says how urgent it is.</summary>
public static class Speech
{
    /// <summary>Has the element read out whenever this value changes, unless it is null, empty or false.</summary>
    public static readonly DependencyProperty SayOnProperty = DependencyProperty.RegisterAttached("SayOn", typeof(object), typeof(Speech), new PropertyMetadata(null, OnSay));
    public static object? GetSayOn(DependencyObject o) => o.GetValue(SayOnProperty);
    public static void SetSayOn(DependencyObject o, object? value) => o.SetValue(SayOnProperty, value);

    private static void OnSay(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is null or "" or false || o is not UIElement element || !AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)) return;
        // (not before the text has come into view)
        element.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged));
    }
}
