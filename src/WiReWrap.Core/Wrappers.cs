namespace WiReWrap.Core;

/// <summary>A wrapper's file for a game's folder.</summary>
public sealed record WrapperFile(string Name, SourceFile Source, Engines Engine, string Version);

/// <summary>Which files of the wrappers for graphics and controllers belong into a game's folder, and with which settings.</summary>
public static class Wrappers
{
    internal const string Dsoal = "dsoal-aldrv.dll";

    /// <summary>The only names the installer writes for wrappers, besides DSOAL's dsound.dll.</summary>
    public static IReadOnlyList<string> FileNames { get; } =
    [
        "DDraw.dll", "D3DImm.dll", "D3D8.dll", "D3D9.dll", "Glide.dll", "Glide2x.dll", "Glide3x.dll",
        "dinput.dll", "dinput8.dll", "winmm.dll", "Xidi.32.dll", "Xidi.64.dll", "d3drm.dll", "3dfxspl2.dll", "3dfxspl3.dll",
        "opengl32.dll", "dxwnd.dll", "dxwrapper.dll", Dsoal, "dxgi.dll", "xlive.dll", .. UnrealEngine.AllNames,
    ];

    /// <summary>What a program of this architecture can use.</summary>
    public static Engines Possible(Bits bits) => bits switch
    {
        Bits.X86 => Engines.DgVoodoo | Engines.DInputTo8 | Engines.Xidi | Engines.D3drm | Engines.GlideSplash | Engines.Marks | Engines.DxWnd | Engines.DxWrapper | Engines.Dsoal | Engines.Dxvk | Engines.SpecialK | Engines.XLiveLessNess | Engines.DDrawCompat | Engines.ForOneGame,
        Bits.X64 => Engines.DgDirect3D9 | Engines.Xidi | Engines.Dsoal | Engines.Dxvk | Engines.SpecialK,
        _ => Engines.None,
    };

    /// <summary>dgVoodoo's parts to start with: what the game knows, or all for Direct3D where that cannot be told.</summary>
    public static Engines DgVoodooFor(GameAnalysis a)
    {
        var known = a.Graphics & Engines.DgVoodoo & Possible(a.Bits);
        return known != 0 ? known : (Engines.DgDirectDraw | Engines.DgDirect3D8 | Engines.DgDirect3D9) & Possible(a.Bits);
    }

    /// <summary>The one interface dxwrapper takes over to start with. A game that knows several mostly draws with the newest.</summary>
    public static Engines DxWrapperFor(GameAnalysis a) =>
        a.Graphics.HasFlag(Engines.DgDirect3D9) ? Engines.DxDirect3D9 : a.Graphics.HasFlag(Engines.DgDirect3D8) ? Engines.DxDirect3D8 : Engines.DxDirectDraw;

    /// <summary>Whether DXVK can do something for the game: it draws with Direct3D 8 or 9, or with what cannot be told.</summary>
    public static bool CanUseDxvk(GameAnalysis a) => Possible(a.Bits).HasFlag(Engines.Dxvk)
        && ((a.Graphics & (Engines.DgDirect3D8 | Engines.DgDirect3D9)) != 0 || ((a.Graphics & Engines.DgVoodoo) == 0 || a.DrawsOtherwise) && !a.OpenGl && a.Newer == 0);

    /// <summary>
    /// What Special K has to be set up with: nothing where the game draws with Direct3D 10 to 12, otherwise dgVoodoo, which
    /// does so in its place. Null where neither is possible.
    /// </summary>
    public static Engines? SpecialKNeeds(GameAnalysis a) =>
        !Possible(a.Bits).HasFlag(Engines.SpecialK) ? null
        : a.Newer != 0 ? Engines.None
        : (a.Graphics & Engines.DgVoodoo & Possible(a.Bits)) != 0 || !a.OpenGl && a.Bits == Bits.X86 ? DgVoodooFor(a) : null;

    /// <summary>What has to be set up for the options of this project to matter.</summary>
    public static Engines EnginesOf(ComponentKind kind) => kind switch
    {
        ComponentKind.Real => Engines.Real,
        ComponentKind.OpenAlSoft => Engines.OpenAlSoft | Engines.Dsoal,
        ComponentKind.DgVoodoo => Engines.DgVoodoo,
        ComponentKind.Xidi => Engines.Xidi,
        ComponentKind.DxWnd => Engines.DxWnd,
        ComponentKind.DxWrapper => Engines.DxWrapper,
        ComponentKind.Dxvk => Engines.Dxvk,
        ComponentKind.SpecialK => Engines.SpecialK,
        ComponentKind.DDrawCompat => Engines.DDrawCompat,
        ComponentKind.Gd3d11 => Engines.Gd3d11,
        ComponentKind.AltRenderer => Engines.AltRenderer,
        ComponentKind.UnrealRenderers => UnrealEngine.OfReleases,
        ComponentKind.D2dx => Engines.D2dx,
        ComponentKind.D2gl => Engines.D2gl,
        ComponentKind.DInputTo8 => Engines.DInputTo8,
        ComponentKind.XLiveLessNess => Engines.XLiveLessNess,
        _ => Engines.None,
    };

    /// <summary>The project that a part of a game's set-up comes from, or null for what is none.</summary>
    public static ComponentKind? KindOf(Engines engine) => Enum.GetValues<ComponentKind>().Where(k => (EnginesOf(k) & engine) != 0).Select(k => (ComponentKind?)k).FirstOrDefault();

    /// <summary>The setting that holds down the frame rate with this choice, or null where nothing in it can.</summary>
    public static (ComponentKind Kind, Option Option)? FrameLimitOf(Engines choice) =>
        (choice & Engines.DgVoodoo) != 0 ? (ComponentKind.DgVoodoo, DgVoodooOptions.FrameLimit)
        : choice.HasFlag(Engines.DxWnd) ? (ComponentKind.DxWnd, DxWndOptions.FrameLimit)
        // (the DDrawCompat in dxwrapper leaves the drawing to DirectDraw, which this setting does not reach)
        : (choice & Engines.DxWrapper & ~Engines.DxDDrawCompat) != 0 ? (ComponentKind.DxWrapper, DxWrapperOptions.FrameLimit)
        : choice.HasFlag(Engines.DDrawCompat) ? (ComponentKind.DDrawCompat, DDrawCompatOptions.FrameLimit)
        : choice.HasFlag(Engines.Dxvk) ? (ComponentKind.Dxvk, DxvkOptions.FrameLimit)
        : choice.HasFlag(Engines.SpecialK) ? (ComponentKind.SpecialK, SpecialKOptions.FrameLimit)
        : null;

    /// <summary>The parts of dgVoodoo that would hold down the frame rate of this game. None where it draws with something else, as far as can be told.</summary>
    public static Engines FrameLimiterFor(GameAnalysis a) =>
        (a.Graphics & Engines.DgVoodoo & Possible(a.Bits)) == 0 && (a.OpenGl || a.Newer != 0 || a.Bits != Bits.X86) ? Engines.None : DgVoodooFor(a);

    /// <summary>What a choice drags along or rules out, after <paramref name="changed"/> was ticked or not.</summary>
    public static Engines Adjust(Engines choice, Engines changed, GameAnalysis a)
    {
        choice = Adjust(choice, changed);
        // (only once it is ticked itself does Special K bring dgVoodoo along; without dgVoodoo it has nothing to do)
        if (choice.HasFlag(Engines.SpecialK) && (choice & Engines.DgVoodoo) == 0 && SpecialKNeeds(a) != Engines.None)
            choice = changed == Engines.SpecialK && SpecialKNeeds(a) is { } needed ? choice | needed : choice & ~Engines.SpecialK;
        return choice;
    }

    /// <summary>What takes the place of the game's own graphics. There can only be one of them.</summary>
    internal const Engines Drawing = Engines.DgVoodoo | Engines.DxWnd | Engines.DxWrapper | Engines.DDrawCompat | Engines.Dxvk | Engines.ForOneGame;

    internal static Engines Adjust(Engines choice, Engines changed)
    {
        // both are the game's dsound.dll (and reAL's winmm.dll needs reAL's)
        if (changed == Engines.Dsoal && choice.HasFlag(Engines.Dsoal)) choice &= ~(Engines.Real | Engines.RealWinmm);
        if (changed == Engines.Real) choice &= choice.HasFlag(Engines.Real) ? ~Engines.Dsoal : ~Engines.RealWinmm;
        // both are the game's dinput.dll
        if (changed == Engines.Xidi && choice.HasFlag(Engines.Xidi)) choice &= ~Engines.DInputTo8;
        if (changed == Engines.DInputTo8 && choice.HasFlag(Engines.DInputTo8)) choice &= ~Engines.Xidi;
        // only one can be the game's graphics interface
        foreach (var one in new[] { Engines.DgVoodoo, Engines.DxWnd, Engines.DxWrapper, Engines.DDrawCompat, Engines.Dxvk, Engines.Gd3d11, Engines.AltRenderer, Engines.ForUnreal, Engines.D2dx, Engines.D2gl })
            if ((changed & one) != 0 && (choice & one) != 0) choice &= ~Drawing | one;
        // (Special K sits behind dgVoodoo, but the others do not draw with what it knows)
        const Engines others = Drawing & ~Engines.DgVoodoo;
        if (choice.HasFlag(Engines.SpecialK) && (choice & others) != 0) choice &= changed == Engines.SpecialK ? ~others : ~Engines.SpecialK;
        // (and dxwrapper takes over one interface at a time)
        if ((changed & Engines.DxWrapper) != 0 && changed != Engines.DxWrapper && (choice & changed) != 0) choice = choice & ~Engines.DxWrapper | changed;
        // (the same with the renderers for Unreal)
        if ((changed & Engines.ForUnreal) != 0 && changed != Engines.ForUnreal && (choice & changed) != 0) choice = choice & ~Engines.ForUnreal | changed;
        if (!choice.HasFlag(Engines.DgGlide)) choice &= ~Engines.GlideSplash;
        return choice;
    }

    private sealed record Planned(Engines Engine, ComponentKind? Kind, ExtraKind? Extra, string Dir, string Name)
    {
        /// <summary>What the project calls the file.</summary>
        public string From { get; init; } = Name;
    }

    private static IEnumerable<Planned> Plan(Engines engines, GameAnalysis a)
    {
        var x64 = a.Bits == Bits.X64;
        var can = engines & Possible(a.Bits);
        IEnumerable<Planned> Of(ComponentKind kind, Engines engine, string dir, params string[] names) =>
            engine != 0 && can.HasFlag(engine) ? names.Select(n => new Planned(engine, kind, null, dir, n)) : [];
        IEnumerable<Planned> OfExtra(ExtraKind kind, Engines engine) =>
            can.HasFlag(engine) ? Extra.Of(kind).Files.Where(n => n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)).Select(n => new Planned(engine, null, kind, "", n)) : [];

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

        // (its Direct3D 8 draws with its Direct3D 9; for 64-bit programs there never was a Direct3D 8)
        string[] vulkan = x64 || (a.Graphics & (Engines.DgDirect3D8 | Engines.DgDirect3D9)) == Engines.DgDirect3D9 ? ["D3D9.dll"] : ["D3D8.dll", "D3D9.dll"];

        var (ms, glide) = x64 ? (@"MS\x64", @"3Dfx\x64") : (@"MS\x86", @"3Dfx\x86");
        return
        [
            .. Of(ComponentKind.Dsoal, Engines.Dsoal, x64 ? "Win64" : "Win32", "dsound.dll", Dsoal),
            .. Of(ComponentKind.DgVoodoo, Engines.DgDirectDraw, ms, "DDraw.dll", "D3DImm.dll"),
            .. Of(ComponentKind.DgVoodoo, Engines.DgDirect3D8, ms, "D3D8.dll"),
            .. Of(ComponentKind.DgVoodoo, Engines.DgDirect3D9, ms, "D3D9.dll"),
            .. Of(ComponentKind.DgVoodoo, Engines.DgGlide, glide, "Glide.dll", "Glide2x.dll", "Glide3x.dll"),
            .. Of(ComponentKind.DInputTo8, Engines.DInputTo8, "", "dinput.dll"),
            .. Of(ComponentKind.Xidi, Engines.Xidi, x64 ? "x64" : "Win32", [.. xidi]),
            .. Of(ComponentKind.DxWnd, Engines.DxWnd, "proxy", [.. loaders]),
            .. Of(ComponentKind.DxWnd, Engines.DxWnd, "", "dxwnd.dll"),
            .. Of(ComponentKind.DxWrapper, Engines.DxDirectDraw, "Stub", "DDraw.dll"),
            .. Of(ComponentKind.DxWrapper, Engines.DxDDrawCompat, "Stub", "DDraw.dll"),
            .. Of(ComponentKind.DxWrapper, Engines.DxDirect3D8, "Stub", "D3D8.dll"),
            .. Of(ComponentKind.DxWrapper, Engines.DxDirect3D9, "Stub", "D3D9.dll"),
            .. Of(ComponentKind.DxWrapper, can & Engines.DxWrapper, "", "dxwrapper.dll"),
            .. Of(ComponentKind.DDrawCompat, Engines.DDrawCompat, "", "DDraw.dll"),
            .. Of(ComponentKind.Gd3d11, Engines.Gd3d11, "", "DDraw.dll"),
            .. Of(ComponentKind.AltRenderer, Engines.AltRenderer, "", "DDraw.dll"),
            .. a.UnrealPackage is { } package ? Of(ComponentKind.UnrealRenderers, can & UnrealEngine.OfReleases, package, UnrealEngine.DllOf(can & UnrealEngine.OfReleases)) : [],
            .. UnrealEngine.OpenGlDrvFor(a.UnrealPackage) is { } drv ? OfExtra(drv, Engines.UnrealOpenGlDrv) : [],
            .. Of(ComponentKind.D2dx, Engines.D2dx, "", "Glide3x.dll"),
            .. Of(ComponentKind.D2gl, Engines.D2gl, "", "Glide3x.dll"),
            .. Of(ComponentKind.Dxvk, Engines.Dxvk, x64 ? "x64" : "x32", vulkan),
            .. Of(ComponentKind.SpecialK, Engines.SpecialK, "", "dxgi.dll").Select(p => p with { From = x64 ? "SpecialK64.dll" : "SpecialK32.dll" }),
            .. Of(ComponentKind.XLiveLessNess, Engines.XLiveLessNess, "", "xlive.dll"),
            .. OfExtra(ExtraKind.D3drm, Engines.D3drm),
            .. OfExtra(ExtraKind.GlideSplash, Engines.GlideSplash),
        ];
    }

    /// <summary>The files a choice would put into the game's folder.</summary>
    public static IEnumerable<string> Names(Engines engines, GameAnalysis a) => Plan(engines, a).Select(p => p.Name);

    /// <summary>Of these, the ones that can work behind a mod loader.</summary>
    public static IEnumerable<string> NamesBehindLoader(Engines engines, GameAnalysis a) => Plan(engines, a).Where(p => MayFollow(p.Engine) && ModLoader.CanCarry(p.Name)).Select(p => p.Name);

    /// <summary>DxWnd's loaders have to be loaded by the game itself, dxwrapper's tell from their own names what they stand for, and DDrawCompat and those for single games are to be there before the game draws.</summary>
    internal static bool MayFollow(Engines engine) => (engine & (Engines.DxWnd | Engines.DxWrapper | Engines.DDrawCompat | Engines.ForOneGame)) == 0;

    private static string PlaceOf(Engines dxWrapper) => dxWrapper switch { Engines.DxDirect3D8 => "D3D8.dll", Engines.DxDirect3D9 => "D3D9.dll", _ => "DDraw.dll" };

    /// <summary>The projects a choice needs.</summary>
    public static IEnumerable<ComponentKind> Needed(Engines engines, GameAnalysis a) => Plan(engines, a).Where(p => p.Kind is not null).Select(p => p.Kind!.Value).Distinct();
    public static IEnumerable<ExtraKind> NeededExtras(Engines engines, GameAnalysis a) => Plan(engines, a).Where(p => p.Extra is not null).Select(p => p.Extra!.Value).Distinct();

    public static IReadOnlyList<WrapperFile> Files(Engines engines, GameAnalysis a, ComponentStore store) =>
    [
        .. Plan(engines, a).Select(p => p.Extra is { } x
            ? new WrapperFile(p.Name, SourceFile.Of(store.ExtraFiles(x).First(f => Path.GetFileName(f) == p.Name)), p.Engine, Extra.Of(x).Version)
            : new WrapperFile(p.Name, SourceFile.Of(Path.Combine(store.Need(p.Kind!.Value), p.Dir, p.From)), p.Engine, store.InstalledVersion(p.Kind.Value) ?? "?")),
    ];

    /// <summary>What the renderers for single games bring besides their DLL: programs, shaders, pictures and texts.</summary>
    public static IReadOnlyList<TreeFile> Tree(Engines engines, GameAnalysis a, ComponentStore store) =>
    [
        .. from kind in Needed(engines, a)
           where (EnginesOf(kind) & Engines.ForGothic) != 0
           let folder = store.Need(kind)
           from file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
           let path = Path.GetRelativePath(folder, file)
           where !path.Equals("ddraw.dll", StringComparison.OrdinalIgnoreCase) && path != "release.json"
           select new TreeFile(path.StartsWith(@"Data\", StringComparison.OrdinalIgnoreCase) ? @"..\" + path : path, SourceFile.Of(file), EnginesOf(kind)),
        .. a.UnrealPackage is { } package && (engines & UnrealEngine.OfReleases) is not 0 and var renderer ? TreeOfUnreal(Path.Combine(store.Need(ComponentKind.UnrealRenderers), package), renderer) : [],
        .. engines.HasFlag(Engines.UnrealOpenGlDrv) && UnrealEngine.OpenGlDrvFor(a.UnrealPackage) is { } drv
            ? store.ExtraFiles(drv).Where(f => f.EndsWith(".int", StringComparison.OrdinalIgnoreCase)).Select(f => new TreeFile(Path.GetFileName(f), SourceFile.Of(f), Engines.UnrealOpenGlDrv)) : [],
        .. from kind in Needed(engines, a)
           where (EnginesOf(kind) & Engines.ForDiablo) != 0
           let folder = store.Need(kind)
           // (licences and instructions stay with the package)
           from file in Directory.EnumerateFiles(folder)
           where !Path.GetFileName(file).Equals("glide3x.dll", StringComparison.OrdinalIgnoreCase) && Path.GetExtension(file).ToLowerInvariant() is ".dll" or ".mpq" or ".ini"
           select new TreeFile(Path.GetFileName(file), SourceFile.Of(file), EnginesOf(kind)),
    ];

    /// <summary>The name under which the game offers the renderer, and its shaders.</summary>
    private static IEnumerable<TreeFile> TreeOfUnreal(string folder, Engines renderer) =>
        from file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        let path = Path.GetRelativePath(folder, file)
        where path.Equals(Path.ChangeExtension(UnrealEngine.DllOf(renderer), ".int"), StringComparison.OrdinalIgnoreCase) || renderer == Engines.UnrealDirect3D10 && path.Contains('\\')
        select new TreeFile(path, SourceFile.Of(file), renderer);

    /// <summary>
    /// The settings file to write along: dgVoodoo's for a game that has none yet, or whose 3dfx start screen or Special K
    /// is to come or go; DxWnd's where it does not name this program yet; dxwrapper's where it is to take over another interface. Null where there is nothing to write.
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
        if ((after & Engines.DxWrapper) is not 0 and var way)
        {
            var old = before & Engines.DxWrapper;
            if (way == old && File.Exists(OptionFile.PathOf(ComponentKind.DxWrapper, exe))) return null;
            var dx = OptionFile.ForGame(ComponentKind.DxWrapper, exe, store.Template(ComponentKind.DxWrapper));
            foreach (var (engine, option) in DxWrapperOptions.Ways) dx.Set(option, way == engine ? "1" : null);
            // (it has taken the mod loader's place, so it loads the mods; where another loader is left, they would be loaded twice)
            var loaders = Installer.GetState(exe).Loaders.Split('|', StringSplitOptions.RemoveEmptyEntries);
            bool Displaces(Engines e) => e != 0 && loaders is [var only] && only == PlaceOf(e);
            if (Displaces(way)) dx.Set(DxWrapperOptions.Mods, "1");
            else if (Displaces(old) || old == 0 && loaders.Length > 0) dx.Set(DxWrapperOptions.Mods, null);
            return dx;
        }
        if ((after & Engines.DgVoodoo) == 0) return null;
        var isNew = !File.Exists(OptionFile.PathOf(ComponentKind.DgVoodoo, exe));
        var splash = after.HasFlag(Engines.GlideSplash);
        var (special, hadSpecial) = (after.HasFlag(Engines.SpecialK), before.HasFlag(Engines.SpecialK));
        if (!isNew && splash == before.HasFlag(Engines.GlideSplash) && special == hadSpecial) return null;
        var file = OptionFile.ForGame(ComponentKind.DgVoodoo, exe, store.Template(ComponentKind.DgVoodoo));
        file.Set(DgVoodooOptions.Splash, splash ? "true" : null);
        if (special) file.Set(DgVoodooOptions.Presentation, DgVoodooOptions.ForSpecialK);
        else if (hadSpecial && file.Get(DgVoodooOptions.Presentation) == DgVoodooOptions.ForSpecialK) file.Set(DgVoodooOptions.Presentation, null);
        return file;
    }

    /// <summary>The settings files that were there before WiReWrap and come back, since what reads them is not chosen any more.</summary>
    public static IEnumerable<string> SettingsToBringBack(string exe, Engines after) =>
        OptionFile.Kinds.Where(k => (after & EnginesOf(k)) == 0).Select(k => OptionFile.PathOf(k, exe)).Where(f => File.Exists(f + Installer.SettingsBackup));

    /// <summary>The same with settings that somebody recommends.</summary>
    public static IReadOnlyList<OptionFile> Settings(string exe, Engines before, Engines after, ComponentStore store, IReadOnlyList<RecommendedSetting> wanted)
    {
        var files = new List<OptionFile>();
        if (Settings(exe, before, after, store) is { } first) files.Add(first);
        foreach (var group in wanted.GroupBy(s => s.Kind))
        {
            var file = files.Find(f => f.Kind == group.Key);
            if (file is null)
                files.Add(file = OptionFile.ForGame(group.Key, exe, store.Template(group.Key)));
            foreach (var s in group) file.Set(s.Option, s.Value);
        }
        return files;
    }
}
