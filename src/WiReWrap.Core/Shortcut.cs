using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

public static partial class Shortcut
{
    /// <summary>
    /// What a shortcut leads to, or null. Those of Steam and GOG Galaxy start the store, which then starts the game:
    /// the program of the game is looked for in its folder. Any other file leads to itself.
    /// </summary>
    public static (string? Target, bool IsOfStore) TargetOf(string file) => TargetOf(file, GameScanner.SteamLibraries);

    internal static (string? Target, bool IsOfStore) TargetOf(string file, Func<IEnumerable<string>> steam)
    {
        if (Path.GetExtension(file).Equals(".url", StringComparison.OrdinalIgnoreCase))
            try { return SteamGame().Match(IniFile.Load(file, true, IniFile.Ansi).Get("InternetShortcut", "URL") ?? "") is { Success: true } m ? (ProgramIn(GameScanner.SteamFolder(m.Groups[1].Value, steam())), true) : (null, false); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (null, false); }
        if (!Path.GetExtension(file).Equals(".lnk", StringComparison.OrdinalIgnoreCase)) return (file, false);
        try
        {
            // (WScript.Shell would be shorter, but it only knows the letters of the code page)
            var link = (IShellLinkW)new ShellLink();
            ((IPersistFile)link).Load(file, 0);
            var text = new char[1024];
            link.GetPath(text, text.Length, 0, 0);
            var target = TextOf(text);
            link.GetArguments(text, text.Length);
            var arguments = TextOf(text);
            if (Path.GetFileName(target).Equals("GalaxyClient.exe", StringComparison.OrdinalIgnoreCase)) return (GalaxyPath().Match(arguments) is { Success: true } m ? ProgramIn(m.Groups[1].Value) : null, true);
            // (one of WiReWrap's own stands for the game it starts)
            if (OwnGame().Match(arguments) is { Success: true } own) return (own.Groups[1].Value, false);
            return (target.Length > 0 ? target : null, false);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException) { return (null, false); }
    }

    /// <param name="icon">Whose picture it has; by default that of the program.</param>
    public static void Write(string file, string target, string arguments = "", string? icon = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetArguments(arguments);
        link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
        if (icon is not null) link.SetIconLocation(icon, 0);
        ((IPersistFile)link).Save(file, true);
    }

    private static string TextOf(char[] text) => new(text.AsSpan(0, Math.Max(0, Array.IndexOf(text, '\0'))));

    private static string? ProgramIn(string? folder) => folder is null ? null : GameAnalyzer.FindExecutables(folder, Path.GetFileName(folder)).FirstOrDefault();

    [GeneratedRegex(@"^steam://(?:rungameid|run|launch)/(\d+)", RegexOptions.IgnoreCase)] private static partial Regex SteamGame();
    [GeneratedRegex(@"/path=""?([^""]+?)[\\/]?(?:""|$)", RegexOptions.IgnoreCase)] private static partial Regex GalaxyPath();

    [GeneratedRegex("^" + OwnShortcuts.Play + @" ""([^""]+)""$")] private static partial Regex OwnGame();

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLink;

    /// <summary>The order is that of Windows; what is not needed here has no parameters.</summary>
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] file, int size, nint data, uint flags);
        void GetIDList();
        void SetIDList();
        void GetDescription();
        void SetDescription();
        void GetWorkingDirectory();
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] arguments, int size);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey();
        void SetHotkey();
        void GetShowCmd();
        void SetShowCmd();
        void GetIconLocation();
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string file, int index);
        void SetRelativePath();
        void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
}
