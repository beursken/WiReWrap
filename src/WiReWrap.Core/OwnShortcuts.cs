namespace WiReWrap.Core;

/// <summary>The shortcuts that WiReWrap makes to itself: one in the Start menu, and one on the desktop for a game it starts.</summary>
/// <param name="exe">The program they lead to.</param>
public sealed class OwnShortcuts(AppPaths paths, string exe)
{
    /// <summary>Before the program file of a game: start it right away.</summary>
    public const string Play = "--play";

    private string StartMenu => Path.Combine(paths.Known(Environment.SpecialFolder.Programs), "WiReWrap.lnk");
    public bool IsInStartMenu => File.Exists(StartMenu);
    public void AddToStartMenu() => Shortcut.Write(StartMenu, exe);
    public void RemoveFromStartMenu() => File.Delete(StartMenu);

    /// <summary>Leads the Start menu here if the program was moved. Where it is there twice, each keeps what it has.</summary>
    public void RepairStartMenu()
    {
        if (IsInStartMenu && Shortcut.TargetOf(StartMenu).Target is { } target && !File.Exists(target)) AddToStartMenu();
    }

    /// <summary>Puts a game on the desktop, with its own picture, and says under which name. That of the store stays beside it.</summary>
    public string AddToDesktop(string title, string game)
    {
        var name = string.Concat(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c)).Trim() + " (WiReWrap)";
        Shortcut.Write(Path.Combine(paths.Known(Environment.SpecialFolder.DesktopDirectory), name + ".lnk"), exe, $"{Play} \"{game}\"", game);
        return name;
    }
}
