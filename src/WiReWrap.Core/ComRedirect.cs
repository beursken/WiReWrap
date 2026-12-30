namespace WiReWrap.Core;

/// <summary>
/// Some games do not load dsound.dll but ask Windows for DirectSound over COM, often through Creative's eax.dll. Windows
/// then takes its own. A manifest beside the program names the one in the game's folder instead: for this game only, and
/// unlike an entry in the registry of the user also for a game with administrator's rights.
/// </summary>
internal static class ComRedirect
{
    public const string Extension = ".manifest";

    /// <summary>The numbers of DirectSound and DirectSound 8.</summary>
    private static readonly Guid[] Classes = [new("47D4D946-62E8-11CF-93BC-444553540000"), new("3901CC3F-84B5-4FA4-BA35-AA8172B8A09B")];

    public static readonly string Text = $"""
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <!-- Made by WiReWrap: DirectSound over COM comes from the dsound.dll in this folder. -->
        <assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">
          <file name="dsound.dll">
            {string.Join("\r\n    ", Classes.Select(c => $"<comClass clsid=\"{c:B}\" threadingModel=\"Both\"/>"))}
          </file>
        </assembly>

        """;

    public static string FileOf(string exe) => exe + Extension;
    public static bool IsName(string name) => name.EndsWith(".exe" + Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the game asks over COM, and Windows would read a manifest beside it: one inside the program comes first.</summary>
    public static bool Helps(string exe)
    {
        var dir = Path.GetDirectoryName(exe)!;
        if (PeFile.HasInResources(exe, "urn:schemas-microsoft-com:asm.v1"u8)) return false;
        // (there Windows' DirectMusic would get the DLL as well, which reDM is for)
        if (Gothic.OpensMusicFirst(exe)) return false;
        // (an older wrapper may not answer to COM at all)
        if (FileMarks.ReadAll(Path.Combine(dir, "dsound.dll")) is not { } dll || dll.AsSpan().IndexOf("DllGetClassObject"u8) < 0) return false;
        return Directory.EnumerateFiles(dir, "*.dll").Where(f => !IsWrapper(Path.GetFileName(f))).Prepend(exe).Any(Asks);
    }

    private static bool IsWrapper(string name) => name.StartsWith("dsound", StringComparison.OrdinalIgnoreCase) || Wrappers.FileNames.Contains(name, StringComparer.OrdinalIgnoreCase);

    private static bool Asks(string file) => FileMarks.ReadAll(file) is { } b && Classes.Any(c => b.AsSpan().IndexOf(c.ToByteArray()) >= 0);
}
