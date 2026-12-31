using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace WiReWrap;

/// <summary>
/// The animations of the window, with the times and curves Windows itself uses: a page comes in from below, a
/// message fades in, the knob of a switch slides. There are none if animations are turned off in Windows.
/// </summary>
public static class Motion
{
    /// <summary>Whether Windows allowed animations when the program started.</summary>
    public static bool IsOn { get; } = SystemParameters.ClientAreaAnimation;

    /// <summary>WPF's own controls do not ask Windows. If animations are off, theirs come to their end at once. To be called before there is any control.</summary>
    public static void Settle()
    {
        if (!IsOn) Timeline.SpeedRatioProperty.OverrideMetadata(typeof(Storyboard), new UIPropertyMetadata(10_000.0));
    }

    /// <summary>Lets the element come in whenever this value changes to another one.</summary>
    public static readonly DependencyProperty EnterOnProperty = DependencyProperty.RegisterAttached("EnterOn", typeof(object), typeof(Motion), new PropertyMetadata(null, OnEnter));
    public static object? GetEnterOn(DependencyObject o) => o.GetValue(EnterOnProperty);
    public static void SetEnterOn(DependencyObject o, object? value) => o.SetValue(EnterOnProperty, value);

    /// <summary>Fades the element in whenever this value changes to another one.</summary>
    public static readonly DependencyProperty FadeOnProperty = DependencyProperty.RegisterAttached("FadeOn", typeof(object), typeof(Motion), new PropertyMetadata(null, OnFade));
    public static object? GetFadeOn(DependencyObject o) => o.GetValue(FadeOnProperty);
    public static void SetFadeOn(DependencyObject o, object? value) => o.SetValue(FadeOnProperty, value);

    private static void OnEnter(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        // (the first page is simply there)
        if (e.OldValue is null || e.NewValue is null || o is not UIElement element || !SystemParameters.ClientAreaAnimation) return;
        var move = new TranslateTransform();
        element.RenderTransform = move;
        move.BeginAnimation(TranslateTransform.YProperty, FromTo(24, 0, 167, new KeySpline(0, 0, 0, 1)));
        FadeIn(element);
    }

    private static void OnFade(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not null && o is UIElement element && SystemParameters.ClientAreaAnimation) FadeIn(element);
    }

    /// <summary>Lets something come to its new place from so far beside it.</summary>
    internal static void Slide(UIElement element, double from)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        var move = new TranslateTransform();
        element.RenderTransform = move;
        move.BeginAnimation(TranslateTransform.XProperty, FromTo(from, 0, 167, new KeySpline(0, 0, 0, 1)));
    }

    private static void FadeIn(UIElement element) => element.BeginAnimation(UIElement.OpacityProperty, FromTo(0, 1, 83, new KeySpline()));

    // (stops at the end: the element then has its own value again, and that is the one it ends with)
    private static DoubleAnimationUsingKeyFrames FromTo(double from, double to, int milliseconds, KeySpline curve) => new()
    {
        FillBehavior = FillBehavior.Stop,
        KeyFrames = { new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)), new SplineDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(milliseconds)), curve) },
    };
}
