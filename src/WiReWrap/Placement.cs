using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using WiReWrap.Core;

namespace WiReWrap;

/// <summary>Where a window is. Windows itself sees to it that it is not put where no screen is any more.</summary>
public static class Placement
{
    private const int Normal = 1, Maximized = 3, RestoreToMaximized = 2;

    public static WindowPlace? Of(Window window)
    {
        var p = new Data { Length = Marshal.SizeOf<Data>() };
        if (!GetWindowPlacement(new WindowInteropHelper(window).Handle, ref p)) return null;
        return new WindowPlace(p.Left, p.Top, p.Right, p.Bottom, window.WindowState == WindowState.Maximized
            || window.WindowState == WindowState.Minimized && (p.Flags & RestoreToMaximized) != 0);
    }

    /// <summary>Before the window is shown.</summary>
    public static void Set(Window window, WindowPlace place)
    {
        if (place.Right <= place.Left || place.Bottom <= place.Top) return;
        var handle = new WindowInteropHelper(window).Handle;
        var p = new Data { Length = Marshal.SizeOf<Data>(), Left = place.Left, Top = place.Top, Right = place.Right, Bottom = place.Bottom, Show = Normal, MinX = -1, MinY = -1, MaxX = -1, MaxY = -1 };
        SetWindowPlacement(handle, ref p);
        // (on a screen with another scale the first time changes the size)
        p.Show = place.IsMaximized ? Maximized : Normal;
        SetWindowPlacement(handle, ref p);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Data
    {
        public int Length, Flags, Show, MinX, MinY, MaxX, MaxY, Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool GetWindowPlacement(nint window, ref Data data);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern bool SetWindowPlacement(nint window, ref Data data);
}
