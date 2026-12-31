namespace WiReWrap.Core;

/// <summary>
/// A game under "Program Files" may not write into its own folder. For old programs Windows quietly leads what they write
/// to a folder of the user's (VirtualStore), which not every game copes with.
/// </summary>
public static class GuardedFolder
{
    /// <summary>Whether that happens to this program: it lies there, says nothing about administrator's rights and does not get them.</summary>
    public static bool Holds(string exe, Bits bits) => bits == Bits.X86 && IsBelow(exe, [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)])
        && !PeFile.HasInResources(exe, "requestedExecutionLevel"u8) && !AdminStart.IsUsual(exe) && !Installer.CanWrite(Path.GetDirectoryName(exe)!);

    internal static bool IsBelow(string exe, IEnumerable<string> folders) => folders.Any(f => f.Length > 0 && exe.StartsWith(Path.TrimEndingDirectorySeparator(f) + "\\", StringComparison.OrdinalIgnoreCase));

    /// <summary>Where Windows then keeps what the game writes there, or null for a place it does not do this for, such as a network share.</summary>
    internal static string? Stand(string path, string local) => Path.GetPathRoot(path) is [_, ':', '\\'] ? Path.Combine(local, "VirtualStore", path[3..]) : null;
    public static string? Stand(string folder, AppPaths paths) => Stand(folder, paths.Known(Environment.SpecialFolder.LocalApplicationData));
}
