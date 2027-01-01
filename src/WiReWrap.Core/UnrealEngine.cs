namespace WiReWrap.Core;

/// <summary>
/// The renderers for games with Unreal Engine 1. Each package is built for one version of one game: in a game with other
/// functions in its Core.dll and Engine.dll, the renderer cannot be loaded.
/// </summary>
public static class UnrealEngine
{
    private const string Core = "Core.dll", Engine = "Engine.dll", Section = "Engine.Engine", Software = "SoftDrv.SoftwareRenderDevice";
    /// <summary>The names of the renderers' DLLs. Patches by others bring a D3D9Drv.dll of their own.</summary>
    internal const string Direct3D9 = "D3D9Drv.dll", Direct3D10 = "D3D10Drv.dll", OpenGl = "OpenGL1xDrv.dll";
    internal static readonly string[] Names = [Direct3D9, Direct3D10, OpenGl];
    // (the second one draws in a window)
    private static readonly string[] Keys = ["GameRenderDevice", "WindowedRenderDevice"];

    /// <param name="Package">What the project calls its package for this game.</param>
    /// <param name="Program">How the name of the program begins.</param>
    /// <param name="Marks">Functions that the package asks the game for, and that the other versions known here lack.</param>
    private sealed record Build(string Package, string Program, params (string File, string Function)[] Marks);

    private static readonly Build[] Builds =
    [
        new("Unreal_226_Gold", "Unreal", (Core, "?ConditionalDestroy@UObject@@QAEHXZ"), (Core, "?AddRef@UObject@@UAGKXZ")),
        new("Unreal_224", "Unreal", (Core, "?ConditionalDestroy@UObject@@QAEXXZ"), (Engine, "?Precache@URenderDevice@@UAEXPAVULevel@@@Z")),
        new("UnrealTournament", "UnrealTournament", (Core, "?GSecondsPerCycle@@3MA"), (Engine, "?Placeholder@URenderDevice@@UAEXXZ")),
        new("DeusEx", "DeusEx", (Core, "?GUglyHackFlags@@3KA"), (Engine, "?Exec@URenderDevice@@UAEHPBGAAVFOutputDevice@@@Z")),
        new("Nerf", "Nerf", (Core, "?AddRef@UObject@@UAGKXZ")),
        new("Klingon", "khg", (Core, "??0FName@@QAE@PBDW4EFindName@@@Z")),
        new("XComEnforcer", "XCom", (Core, "?appPow@@YAMMM@Z")),
        new("HarryPotter", "HP", (Engine, "?GetOsSurface@URenderDevice@@UAEPAXPAX_N@Z")),
    ];

    /// <summary>The packages that are fetched. Those for Rune are left out: nothing known here tells Rune 1.00, 1.07 and Rune Classic apart.</summary>
    internal static IEnumerable<string> Packages => Builds.Select(b => b.Package);

    /// <summary>Whether the program is one of these games, and the package for its version, or null.</summary>
    public static (bool IsGame, string? Package) Look(string exe)
    {
        var (dir, name) = (Path.GetDirectoryName(exe)!, Path.GetFileNameWithoutExtension(exe));
        var builds = Builds.Where(b => b.Program is "Unreal" or "HP" ? name.Equals(b.Program, StringComparison.OrdinalIgnoreCase) : name.StartsWith(b.Program, StringComparison.OrdinalIgnoreCase)).ToList();
        if (builds.Count == 0 || !File.Exists(Path.Combine(dir, Core)) || !File.Exists(Path.Combine(dir, Engine))) return (false, null);
        // (OldUnreal's patch 469 offers the same functions, but the renderers do not work with it)
        if (File.Exists(Path.Combine(dir, "XOpenGLDrv.dll"))) return (true, null);
        var files = new[] { Core, Engine }.ToDictionary(f => f, f => FileMarks.ReadAll(Path.Combine(dir, f)) ?? []);
        return (true, builds.Find(b => b.Marks.All(m => files[m.File].AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(m.Function + "\0")) >= 0))?.Package);
    }

    internal static string DllOf(Engines renderer) => renderer switch { Engines.UnrealDirect3D10 => Direct3D10, Engines.UnrealOpenGl => OpenGl, _ => Direct3D9 };
    private static string DeviceOf(Engines renderer) => renderer switch
    {
        Engines.UnrealDirect3D10 => "D3D10Drv.D3D10RenderDevice",
        Engines.UnrealOpenGl => "OpenGL1xDrv.OpenGLRenderDevice",
        _ => "D3D9Drv.D3D9RenderDevice",
    };
    private static bool IsOurs(string? device) => new[] { Engines.UnrealDirect3D9, Engines.UnrealDirect3D10, Engines.UnrealOpenGl }.Any(e => DeviceOf(e).Equals(device, StringComparison.OrdinalIgnoreCase));

    // ---------------------------------------------------------------- the renderer that the game is told to use

    /// <summary>The file in which the game keeps its choice, or null where it has not written one yet.</summary>
    public static string? SettingsOf(string exe) => SettingsOf(GameFolders.Of(exe), exe);

    internal static string? SettingsOf(GameFolders folders, string exe)
    {
        try
        {
            // (mostly named after the program; Default.ini and the like are templates)
            return Directory.EnumerateFiles(folders.Exe, "*.ini").Select(f => Path.GetFileName(f)).Append(Path.GetFileNameWithoutExtension(exe) + ".ini").Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(n => !n.StartsWith("Def", StringComparison.OrdinalIgnoreCase)).OrderByDescending(n => Path.GetFileNameWithoutExtension(n).Equals(Path.GetFileNameWithoutExtension(exe), StringComparison.OrdinalIgnoreCase))
                .Select(n => folders.Expand(@"{exe}\" + n)).OfType<string>().FirstOrDefault(f => File.Exists(f) && new FileInfo(f).Length <= SettingsFile.MaxSize && new SettingsFile(f).Get(FixStyle.Ini, Section, Keys[0]) is not null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Looking for the renderer of " + exe); return null; }
    }

    /// <summary>What has to be changed for a renderer, and what the game had before any of them.</summary>
    public static (IReadOnlyList<FixEdit> Edits, Dictionary<string, string> Before) Choosing(string settings, Engines renderer, IReadOnlyDictionary<string, string>? before)
    {
        var (file, edits, old) = (new SettingsFile(settings), new List<FixEdit>(), new Dictionary<string, string>());
        foreach (var key in Keys)
        {
            if (file.Get(FixStyle.Ini, Section, key) is not { } now) continue;
            old[key] = IsOurs(now) && before?.GetValueOrDefault(key) is { } first ? first : now;
            edits.Add(new(FixStyle.Ini, settings, Section, key, DeviceOf(renderer)));
        }
        return (edits, old);
    }

    /// <summary>What puts that back, except where another renderer was chosen since. Where it is not known any more, the game's own software renderer is there in every case.</summary>
    public static IReadOnlyList<FixEdit> Restoring(string settings, IReadOnlyDictionary<string, string>? before)
    {
        var file = new SettingsFile(settings);
        return [.. Keys.Where(k => IsOurs(file.Get(FixStyle.Ini, Section, k))).Select(k => new FixEdit(FixStyle.Ini, settings, Section, k, before?.GetValueOrDefault(k) ?? Software))];
    }
}
