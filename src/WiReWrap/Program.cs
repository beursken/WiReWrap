using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using WiReWrap.Core;

namespace WiReWrap;

/// <summary>
/// Where the program begins: before anything of WPF, whose libraries lie in a folder that any program of the user can
/// write to. The start with administrator's rights goes without them.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is [Elevation.Switch, var file, var hash]) return RunJob(file, hash);
        try { NativeParts.Load(AppPaths.Default()); }
        catch (Exception e)
        {
            Texts.Current.Use(null);
            Tell(Texts.T("WiReWrap could not be started"), Trouble.TextOf(e));
            return Trouble.ExitCodeOf(e);
        }
        return RunWindow();
    }

    /// <summary>The second, elevated start: one job, no window.</summary>
    private static int RunJob(string file, string hash)
    {
        // (the language of Windows, until the job names the chosen one)
        Texts.Current.Use(null);
        try
        {
            Elevation.RunJobFile(file, hash);
            return 0;
        }
        catch (Exception e)
        {
            Tell(Texts.T("Change with administrator rights"), Trouble.TextOf(e));
            return Trouble.ExitCodeOf(e);
        }
    }

    // (by itself, as WPF would be looked for when the method that names it is compiled)
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RunWindow()
    {
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    private static void Tell(string title, string text)
    {
        const uint ErrorInFront = 0x10 | 0x10000;
        _ = MessageBoxW(0, text, title, ErrorInFront);
    }

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(nint owner, string text, string title, uint type);
}
