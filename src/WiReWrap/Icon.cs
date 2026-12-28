using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace WiReWrap;

/// <summary>A sign from Windows' own font. It is for the eye only: the text beside it says the same, so screen readers pass over it.</summary>
public sealed class Icon : TextBlock
{
    public Icon() => FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}
