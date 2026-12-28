namespace WiReWrap.Core;

/// <summary>A wrapper's file for a game's folder.</summary>
public sealed record WrapperFile(string Name, SourceFile Source, Engines Engine, string Version);

/// <summary>Which files of dgVoodoo 2, dinputto8, Xidi and the additions belong into a game's folder.</summary>
public static class Wrappers
{
    /// <summary>The only names the installer writes for wrappers.</summary>
    public static IReadOnlyList<string> FileNames { get; } =
    [
        "DDraw.dll", "D3DImm.dll", "D3D8.dll", "D3D9.dll", "Glide.dll", "Glide2x.dll", "Glide3x.dll",
        "dinput.dll", "dinput8.dll", "winmm.dll", "Xidi.32.dll", "Xidi.64.dll", "d3drm.dll", "3dfxspl2.dll", "3dfxspl3.dll",
        "opengl32.dll", "dxwnd.dll",
    ];

    /// <summary>What a program of this architecture can use.</summary>
    public static Engines Possible(Bits bits) => bits switch
    {
        Bits.X86 => Engines.DgVoodoo | Engines.DInputTo8 | Engines.Xidi | Engines.D3drm | Engines.GlideSplash | Engines.LargeAddress | Engines.DxWnd,
        Bits.X64 => Engines.DgDirect3D9 | Engines.Xidi,
        _ => Engines.None,
    };

    /// <summary>dgVoodoo's parts to start with: what the game knows, or all for Direct3D where that cannot be told.</summary>
    public static Engines DgVoodooFor(GameAnalysis a)
    {
        var known = a.Graphics & Engines.DgVoodoo & Possible(a.Bits);
        return known != 0 ? known : (Engines.DgDirectDraw | Engines.DgDirect3D8 | Engines.DgDirect3D9) & Possible(a.Bits);
    }

    /// <summary>What a choice drags along or rules out, after <paramref name="changed"/> was ticked or not.</summary>
    public static Engines Adjust(Engines choice, Engines changed)
    {
        // both are the game's dinput.dll
        if (changed == Engines.Xidi && choice.HasFlag(Engines.Xidi)) choice &= ~Engines.DInputTo8;
        if (changed == Engines.DInputTo8 && choice.HasFlag(Engines.DInputTo8)) choice &= ~Engines.Xidi;
        // both are the game's graphics interface
        if (changed == Engines.DxWnd && choice.HasFlag(Engines.DxWnd)) choice &= ~Engines.DgVoodoo;
        if ((changed & Engines.DgVoodoo) != 0 && (choice & Engines.DgVoodoo) != 0) choice &= ~Engines.DxWnd;
        if (!choice.HasFlag(Engines.DgGlide)) choice &= ~Engines.GlideSplash;
        return choice;
    }

    private sealed record Planned(Engines Engine, ComponentKind? Kind, ExtraKind? Extra, string Dir, string Name);

    private static IEnumerable<Planned> Plan(Engines engines, GameAnalysis a)
    {
        var x64 = a.Bits == Bits.X64;
        var can = engines & Possible(a.Bits);
        IEnumerable<Planned> Of(ComponentKind kind, Engines engine, string dir, params string[] names) =>
            can.HasFlag(engine) ? names.Select(n => new Planned(engine, kind, null, dir, n)) : [];
        IEnumerable<Planned> OfExtra(ExtraKind kind, Engines engine) =>
            can.HasFlag(engine) ? Extra.Of(kind).Files.Select(n => new Planned(engine, null, kind, "", n)) : [];

        var xidi = new List<string> { x64 ? "Xidi.64.dll" : "Xidi.32.dll" };
        if (a.Input.HasFlag(InputApis.DirectInput)) xidi.Add("dinput.dll");
        if (a.Input.HasFlag(InputApis.DirectInput8)) xidi.Add("dinput8.dll");
        // (its winmm.dll only where the game has no other way to a controller, and never in place of reAL's)
        if (a.Input == InputApis.WinMm && !engines.HasFlag(Engines.RealWinmm)) xidi.Add("winmm.dll");
        if (xidi.Count == 1) xidi.AddRange(["dinput.dll", "dinput8.dll"]);

        // a loader for each interface the game knows; the first that is loaded brings in DxWnd, the others then keep still
        var loaders = new List<string>();
        if (a.Graphics.HasFlag(Engines.DgDirectDraw)) loaders.Add("DDraw.dll");
        if (a.Graphics.HasFlag(Engines.DgDirect3D8)) loaders.Add("D3D8.dll");
        if (a.Graphics.HasFlag(Engines.DgDirect3D9)) loaders.Add("D3D9.dll");
        if (loaders.Count == 0) loaders.Add(a.OpenGl ? "opengl32.dll" : "DDraw.dll");

        var (ms, glide) = x64 ? (@"MS\x64", @"3Dfx\x64") : (@"MS\x86", @"3Dfx\x86");
        return
        [
            .. Of(ComponentKind.DgVoodoo, Engines.DgDirectDraw, ms, "DDraw.dll", "D3DImm.dll"),
            .. Of(ComponentKind.DgVoodoo, Engines.DgDirect3D8, ms, "D3D8.dll"),
            .. Of(ComponentKind.DgVoodoo, Engines.DgDirect3D9, ms, "D3D9.dll"),
            .. Of(ComponentKind.DgVoodoo, Engines.DgGlide, glide, "Glide.dll", "Glide2x.dll", "Glide3x.dll"),
            .. Of(ComponentKind.DInputTo8, Engines.DInputTo8, "", "dinput.dll"),
            .. Of(ComponentKind.Xidi, Engines.Xidi, x64 ? "x64" : "Win32", [.. xidi]),
            .. Of(ComponentKind.DxWnd, Engines.DxWnd, "proxy", [.. loaders]),
            .. Of(ComponentKind.DxWnd, Engines.DxWnd, "", "dxwnd.dll"),
            .. OfExtra(ExtraKind.D3drm, Engines.D3drm),
            .. OfExtra(ExtraKind.GlideSplash, Engines.GlideSplash),
        ];
    }

    /// <summary>The files a choice would put into the game's folder.</summary>
    public static IEnumerable<string> Names(Engines engines, GameAnalysis a) => Plan(engines, a).Select(p => p.Name);

    /// <summary>Of these, the ones that can work behind a mod loader.</summary>
    public static IEnumerable<string> NamesBehindLoader(Engines engines, GameAnalysis a) => Plan(engines, a).Where(p => MayFollow(p.Engine) && ModLoader.CanCarry(p.Name)).Select(p => p.Name);

    /// <summary>DxWnd's loaders have to be loaded by the game itself.</summary>
    internal static bool MayFollow(Engines engine) => engine != Engines.DxWnd;

    /// <summary>The projects a choice needs.</summary>
    public static IEnumerable<ComponentKind> Needed(Engines engines, GameAnalysis a) => Plan(engines, a).Where(p => p.Kind is not null).Select(p => p.Kind!.Value).Distinct();
    public static IEnumerable<ExtraKind> NeededExtras(Engines engines, GameAnalysis a) => Plan(engines, a).Where(p => p.Extra is not null).Select(p => p.Extra!.Value).Distinct();

    public static IReadOnlyList<WrapperFile> Files(Engines engines, GameAnalysis a, ComponentStore store) =>
    [
        .. Plan(engines, a).Select(p => p.Extra is { } x
            ? new WrapperFile(p.Name, SourceFile.Of(store.ExtraFiles(x).First(f => Path.GetFileName(f) == p.Name)), p.Engine, Extra.Of(x).Version)
            : new WrapperFile(p.Name, SourceFile.Of(Path.Combine(store.Need(p.Kind!.Value), p.Dir, p.Name)), p.Engine, store.InstalledVersion(p.Kind.Value) ?? "?")),
    ];

    /// <summary>
    /// The settings file to write along: dgVoodoo's for a game that has none yet, or whose 3dfx start screen is to come
    /// or go; DxWnd's where it does not name this program yet. Null where there is nothing to write.
    /// </summary>
    public static OptionFile? Settings(string exe, Engines before, Engines after, ComponentStore store)
    {
        if (after.HasFlag(Engines.DxWnd))
        {
            // (with "*" the folder does not matter)
            var target = @"*\" + Path.GetFileName(exe);
            var dxw = OptionFile.ForGame(ComponentKind.DxWnd, exe);
            if (dxw.Get(DxWndOptions.Target) == target) return null;
            dxw.Set(DxWndOptions.Target, target);
            return dxw;
        }
        if ((after & Engines.DgVoodoo) == 0) return null;
        var isNew = !File.Exists(OptionFile.PathOf(ComponentKind.DgVoodoo, exe));
        var splash = after.HasFlag(Engines.GlideSplash);
        if (!isNew && splash == before.HasFlag(Engines.GlideSplash)) return null;
        var file = OptionFile.ForGame(ComponentKind.DgVoodoo, exe, store.DgVoodooConf);
        file.Set(DgVoodooOptions.Splash, splash ? "true" : null);
        return file;
    }
}
