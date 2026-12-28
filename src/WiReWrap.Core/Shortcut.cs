using System.Runtime.InteropServices;

namespace WiReWrap.Core;

public static class Shortcut
{
    /// <summary>What a shortcut (.lnk) leads to, or null. Any other file leads to itself.</summary>
    public static string? TargetOf(string file)
    {
        if (!Path.GetExtension(file).Equals(".lnk", StringComparison.OrdinalIgnoreCase)) return file;
        if (Type.GetTypeFromProgID("WScript.Shell") is not { } type) return null;
        try
        {
            dynamic shell = Activator.CreateInstance(type)!;
            string target = shell.CreateShortcut(file).TargetPath;
            return target.Length > 0 ? target : null;
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException) { return null; }
    }
}
