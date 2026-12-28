namespace WiReWrap.Core;

/// <summary>
/// Ultimate ASI Loader, which brings many mods into a game. It takes the name of a DLL the game loads, and passes the
/// game's calls on to "&lt;name&gt;Hooked.dll" beside it. A wrapper put there works together with the mods.
/// </summary>
public static class ModLoader
{
    /// <summary>The names under which it can pass on to a wrapper.</summary>
    public static IReadOnlyList<string> Names { get; } = ["dsound.dll", "DDraw.dll", "D3D8.dll", "D3D9.dll", "dinput.dll", "dinput8.dll", "winmm.dll"];

    public static bool CanCarry(string name) => Names.Contains(name, StringComparer.OrdinalIgnoreCase);
    public static string HookedName(string name) => Path.GetFileNameWithoutExtension(name) + "Hooked.dll";

    /// <summary>Known by the texts in it: its name, and that of the file it looks for.</summary>
    public static bool Is(string file) => FileMarks.ReadAll(file) is { } b
        && b.AsSpan().IndexOf("A\0S\0I\0 \0L\0o\0a\0d\0e\0r\0"u8) >= 0 && b.AsSpan().IndexOf("H\0o\0o\0k\0e\0d\0"u8) >= 0;
}
