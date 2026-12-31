using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace WiReWrap;

/// <summary>
/// The switch of Windows 11, for what takes effect at once. What is only taken over later, or picked from a list, has a
/// check box. Its look is in App.xaml.
/// </summary>
public sealed class ToggleSwitch : ToggleButton
{
    /// <summary>What stands below the name. Screen readers say it as well.</summary>
    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(nameof(Description), typeof(string), typeof(ToggleSwitch), new PropertyMetadata(""));
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }

    protected override void OnToggle()
    {
        var was = IsChecked;
        base.OnToggle();
        if (IsChecked != was && GetTemplateChild("Knob") is UIElement knob) Motion.Slide(knob, IsChecked == true ? -20 : 20);
    }
}
