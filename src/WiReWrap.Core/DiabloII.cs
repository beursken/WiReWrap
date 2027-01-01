namespace WiReWrap.Core;

/// <summary>Diablo II, for which there are two Glide wrappers of its own. It uses Glide only where it is started with a switch.</summary>
public static class DiabloII
{
    public const string GlideSwitch = "-3dfx";

    /// <summary>Known by the archive with its data. Diablo II: Resurrected keeps its data in another way.</summary>
    public static bool Is(string exe) => Path.GetFileName(exe).ToLowerInvariant() is "game.exe" or "diablo ii.exe" && File.Exists(Path.Combine(Path.GetDirectoryName(exe)!, "d2data.mpq"));
}
