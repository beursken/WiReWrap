using Microsoft.Win32;

namespace WiReWrap.Core;

/// <summary>Games that Windows only starts with administrator rights. They get no environment variables from here.</summary>
public static class AdminStart
{
    private const string Layers = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    public static bool IsNeeded(string exe)
    {
        if (Environment.IsPrivilegedProcess) return false;
        // (a launcher may start another program beside it, and Windows asks for that one)
        var dir = Path.GetDirectoryName(exe)!;
        return new[] { Registry.CurrentUser, Registry.LocalMachine }.Any(root =>
        {
            using var k = root.OpenSubKey(Layers);
            return k?.GetValueNames().Any(n => dir.Equals(Path.GetDirectoryName(n), StringComparison.OrdinalIgnoreCase) && IsAdmin(k.GetValue(n) as string)) == true;
        }) || AsksItself(exe);
    }

    /// <summary>Besides the mark for it, the compatibility modes for Windows 95, 98 and XP bring it with them.</summary>
    internal static bool IsAdmin(string? layers) => (layers ?? "").Split(' ').Any(l => l is "RUNASADMIN" or "WIN95" or "WIN98" || l.StartsWith("WINXP", StringComparison.Ordinal));

    internal static bool AsksItself(string exe) => FileMarks.ReadAll(exe) is { } b && b.AsSpan().IndexOf("requireAdministrator"u8) >= 0;
}
