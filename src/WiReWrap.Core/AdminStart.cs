using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace WiReWrap.Core;

/// <summary>Games that Windows only starts with administrator rights. They get no environment variables from here.</summary>
public static class AdminStart
{
    private const string Layers = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    /// <summary>Whether Windows would have to ask. Not if this program has these rights itself.</summary>
    public static bool IsNeeded(string exe) => !Environment.IsPrivilegedProcess && IsUsual(exe);

    /// <summary>Whether the game gets these rights, however this program was started.</summary>
    public static bool IsUsual(string exe)
    {
        // (a launcher may start another program beside it, and Windows asks for that one)
        var dir = Path.GetDirectoryName(exe)!;
        return new[] { Registry.CurrentUser, Registry.LocalMachine }.Any(root =>
        {
            using var k = root.OpenSubKey(Layers);
            return k?.GetValueNames().Any(n => dir.Equals(Path.GetDirectoryName(n), StringComparison.OrdinalIgnoreCase) && IsAdmin(k.GetValue(n) as string)) == true;
        }) || AsksItself(exe) || IsRaised(exe);
    }

    /// <summary>Besides the mark for it, the compatibility modes for Windows 95, 98 and XP bring it with them.</summary>
    internal static bool IsAdmin(string? layers) => (layers ?? "").Split(' ').Any(l => l is "RUNASADMIN" or "WIN95" or "WIN98" || l.StartsWith("WINXP", StringComparison.Ordinal));

    internal static bool AsksItself(string exe) => PeFile.HasInResources(exe, "requireAdministrator"u8);

    /// <summary>
    /// What Windows itself says. Its own list of old programs gives some of them these rights (Quake 4), which stands
    /// nowhere else. The function is not documented: without it, the other signs have to do.
    /// </summary>
    internal static bool IsRaised(string exe)
    {
        try
        {
            uint flags = 0;
            return CheckElevation(exe, ref flags, 0, out var level, out _) == 0 && level > 0;
        }
        catch (EntryPointNotFoundException) { return false; }
    }

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint CheckElevation(string file, ref uint flags, nint token, out uint level, out uint reason);
}
