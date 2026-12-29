using System.Runtime.InteropServices;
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
        if (Type.GetTypeFromProgID("WScript.Shell") is not { } type) return (null, false);
        try
        {
            dynamic shell = Activator.CreateInstance(type)!;
            var link = shell.CreateShortcut(file);
            string target = link.TargetPath, arguments = link.Arguments;
            if (Path.GetFileName(target).Equals("GalaxyClient.exe", StringComparison.OrdinalIgnoreCase)) return (GalaxyPath().Match(arguments) is { Success: true } m ? ProgramIn(m.Groups[1].Value) : null, true);
            return (target.Length > 0 ? target : null, false);
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException) { return (null, false); }
    }

    private static string? ProgramIn(string? folder) => folder is null ? null : GameAnalyzer.FindExecutables(folder, Path.GetFileName(folder)).FirstOrDefault();

    [GeneratedRegex(@"^steam://(?:rungameid|run|launch)/(\d+)", RegexOptions.IgnoreCase)] private static partial Regex SteamGame();
    [GeneratedRegex(@"/path=""?([^""]+?)[\\/]?(?:""|$)", RegexOptions.IgnoreCase)] private static partial Regex GalaxyPath();
}
