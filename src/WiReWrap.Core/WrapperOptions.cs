using static WiReWrap.Core.Make;

namespace WiReWrap.Core;

/// <summary>The settings of dgVoodoo 2 that players need, from its dgVoodoo.conf. The file explains the rest.</summary>
public static class DgVoodooOptions
{
    private const string Card = "Graphics card", Picture = "Picture", Window = "Screen and window", Glide = "Glide (3dfx)", Compat = "Compatibility";

    private static readonly (string, string)[] Resolutions =
        [("unforced", "As the game asks"), ("2x", "2x"), ("3x", "3x"), ("4x", "4x"), ("desktop", "As the desktop"), ("max_fhd", "Up to Full HD"), ("max_qhd", "Up to QHD"), ("max", "Highest possible")];
    private static readonly (string, string)[] Smoothing = [("appdriven", "As the game asks"), ("off", "Off"), ("2x", "2x"), ("4x", "4x"), ("8x", "8x"), ("16x", "16x")];

    public static Option FrameLimit { get; } = new("GeneralExt", "FPSLimit", Picture, "Limit frames per second", "0 means no limit. Helps games that run too fast.", OptionType.Number, "0") { Min = 0, Max = 1000 };

    /// <summary>How the finished picture reaches the screen. Special K needs a certain way, or the two work against each other.</summary>
    internal static Option Presentation { get; } = new("GeneralExt", "PresentationModel", "", "", "", OptionType.Text, "auto");
    internal const string ForSpecialK = "flip_discard";

    public static Option Splash { get; } = Flag("Glide", "3DfxSplashScreen", Glide, "3dfx start screen", "Needs the 3dfx files, which can be ticked on the page of the game.", false);

    public static IReadOnlyList<Option> All { get; } =
    [
        Pick("DirectX", "VideoCard", Card, "Virtual graphics card", "On rendering errors, try the GeForce 9800 GT with suitable video memory: dgVoodoo’s own card offers more than some games can handle.", "internal3D",
            ("internal3D", "dgVoodoo’s own"), ("geforce_9800_gt", "GeForce 9800 GT"), ("geforce_fx_5700_ultra", "GeForce FX 5700 Ultra"), ("geforce_ti_4800", "GeForce4 Ti 4800"),
            ("ati_radeon_8500", "ATI Radeon 8500"), ("matrox_parhelia-512", "Matrox Parhelia-512"), ("svga", "SVGA (without 3D)")),
        new("DirectX", "VRAM", Card, "Video memory (MB)", "For example 512 or 1024 with the GeForce 9800 GT. Very old games can stumble over large values.", OptionType.Number, "256")
        {
            Min = 1, Max = 4096, Editable = true, Choices = [.. new[] { "16", "32", "64", "128", "256", "512", "1024", "2048", "4096" }.Select(v => new Choice(v, v))],
        },
        Pick("General", "OutputAPI", Card, "Output through", "Try another one if the picture stays black or the game crashes.", "bestavailable",
            ("bestavailable", "Best available"), ("d3d11_fl11_0", "Direct3D 11"), ("d3d11_fl10_1", "Direct3D 11 (level 10.1)"), ("d3d11_fl10_0", "Direct3D 11 (level 10.0)"),
            ("d3d12_fl11_0", "Direct3D 12 (level 11.0)"), ("d3d12_fl12_0", "Direct3D 12 (level 12.0)"), ("d3d11warp", "Software (very slow)")) with { Advanced = true },
        Flag("DirectX", "DisableD3DTnLDevice", Card, "Hide hardware T&L", "For games that draw wrongly with it.", false, true),

        Pick("DirectX", "Resolution", Picture, "Resolution", "Draws in more detail than the game knows.", "unforced", Resolutions),
        Pick("DirectX", "Antialiasing", Picture, "Edge smoothing (MSAA)", "", "appdriven", Smoothing),
        Pick("DirectX", "Filtering", Picture, "Texture filtering", "", "appdriven",
            ("appdriven", "As the game asks"), ("pointsampled", "None"), ("bilinear", "Bilinear"), ("trilinear", "Trilinear"), ("4", "Anisotropic 4x"), ("8", "Anisotropic 8x"), ("16", "Anisotropic 16x")),
        Flag("DirectX", "ForceVerticalSync", Picture, "Always wait for the screen (VSync)", "", false),
        FrameLimit,
        Flag("DirectX", "dgVoodooWatermark", Picture, "dgVoodoo watermark", "Shows in the corner of the picture that dgVoodoo is at work.", true),

        Flag("DirectX", "AppControlledScreenMode", Window, "The game decides between window and full screen", "Turn this off to choose yourself.", true),
        Pick("General", "FullScreenMode", Window, "Show the game", "Most games can be put into a window this way. A game that runs in a window by itself cannot be brought to full screen here.", "true", ("true", "In full screen"), ("false", "In a window")),
        Pick("General", "ScalingMode", Window, "Scaling", "How a picture that is smaller than the screen is shown in full screen.", "unspecified",
            ("unspecified", "Left to the graphics driver"), ("centered", "Centred, not scaled"), ("stretched", "Fills the screen"), ("stretched_ar", "Fills the screen, keeps the aspect ratio"),
            ("stretched_4_3", "4:3"), ("stretched_4_3_crt", "4:3, like a tube monitor")),
        Flag("General", "CaptureMouse", Window, "Keep the mouse in the window", "", true),
        Flag("General", "CenterAppWindow", Window, "Centre the window", "", false),

        Pick("Glide", "VideoCard", Glide, "3dfx card", "", "voodoo_2",
            ("voodoo_graphics", "Voodoo Graphics"), ("voodoo_rush", "Voodoo Rush"), ("voodoo_2", "Voodoo2"), ("voodoo_banshee", "Voodoo Banshee"), ("other_greater", "Voodoo3 or later")),
        Pick("Glide", "Resolution", Glide, "Resolution with Glide", "", "unforced", Resolutions),
        Pick("Glide", "Antialiasing", Glide, "Edge smoothing with Glide", "", "appdriven", Smoothing),
        Splash,
        Flag("Glide", "3DfxWatermark", Glide, "3dfx watermark", "Needs the 3dfx files, which can be ticked on the page of the game.", true),

        Flag("DirectXExt", "MSD3DDeviceNames", Compat, "Microsoft’s device names", "For games that refuse to start with another Direct3D device.", false),
        Flag("DirectX", "FastVideoMemoryAccess", Compat, "Fast access to video memory", "For slow games that write into the picture themselves. Can cause errors.", false),
        Flag("DirectXExt", "DeferredScreenModeSwitch", Compat, "Switch to full screen later", "For games that crash at the start.", false),
        Pick("DirectXExt", "DefaultEnumeratedResolutions", Compat, "Offered resolutions", "Some games crash when there are too many.", "all", ("all", "All"), ("classics", "Classic ones only"), ("none", "None")),
        Pick("DirectXExt", "DepthBuffersBitDepth", Compat, "Depth buffer", "More bits can help if surfaces flicker at a distance.", "appdriven", ("appdriven", "As the game asks"), ("forcemin24bit", "At least 24 bits"), ("force32bit", "32 bits")) with { Advanced = true },
    ];
}

/// <summary>The settings of Xidi, from its documentation. What maps single buttons is left to its file.</summary>
public static class XidiOptions
{
    private const string Pad = "Controller", Sticks = "Sticks and triggers", Compat = "Compatibility", Log = "Log";
    private static readonly Choice[] YesNo = [new("yes", "On"), new("no", "Off")];

    private static Option Percent(string key, string title, string help, int def, int min, int max, bool advanced = false) =>
        new("Properties", key, Sticks, title, help, OptionType.Number, def.ToString()) { Min = min, Max = max, Advanced = advanced };

    public static IReadOnlyList<Option> All { get; } =
    [
        new("Mapper", "Type", Pad, "Behaves like", "If buttons or sticks do the wrong thing in the game, try another one.", OptionType.Choice, "StandardGamepad")
        {
            Choices = [new("StandardGamepad", "Ordinary gamepad"), new("ExtendedGamepad", "Gamepad with analogue triggers"), new("DigitalGamepad", "Gamepad without sticks"),
                new("XInputNative", "Xbox controller, triggers separate"), new("XInputSharedTriggers", "Xbox controller, as in Windows")],
        },
        new("Properties", "ForceFeedbackEffectStrengthPercent", Pad, "Rumble strength (%)", "", OptionType.Number, "100") { Min = 0, Max = 100 },
        Percent("DeadzonePercentStickLeft", "Dead zone, left stick (%)", "Raise this if the game moves by itself.", 0, 0, 45),
        Percent("DeadzonePercentStickRight", "Dead zone, right stick (%)", "", 0, 0, 45),
        Percent("DeadzonePercentTriggerLT", "Dead zone, left trigger (%)", "", 0, 0, 45, true),
        Percent("DeadzonePercentTriggerRT", "Dead zone, right trigger (%)", "", 0, 0, 45, true),
        Percent("SaturationPercentStickLeft", "Full deflection, left stick (%)", "Lower this if the stick does not reach the edge in the game.", 100, 55, 100),
        Percent("SaturationPercentStickRight", "Full deflection, right stick (%)", "", 100, 55, 100),
        Percent("CircleToSquarePercentStickLeft", "Square range, left stick (%)", "For games that expect full deflection in the corners.", 0, 0, 100),
        Percent("CircleToSquarePercentStickRight", "Square range, right stick (%)", "", 0, 0, 100),
        new("Workarounds", "UseShortVirtualControllerNames", Compat, "Short controller names", "For games that cut off long names.", OptionType.Choice, "no") { Choices = YesNo },
        new("Workarounds", "IgnoreEnumObjectsCallbackReturnCode", Compat, "Always report all buttons and axes", "For games that find only some of them.", OptionType.Choice, "no") { Choices = YesNo, Advanced = true },
        new("Log", "Enabled", Log, "Write a log", "Xidi puts it on the desktop.", OptionType.Choice, "no") { Choices = YesNo },
        new("Log", "Level", Log, "Level of detail", "", OptionType.Number, "1") { Min = 1, Max = 4, Advanced = true },
    ];
}

/// <summary>
/// The settings of DxWnd that players need. DxWnd keeps most of them as bits of a few numbers in dxwnd.dxw, the file
/// its own “Proxy” menu writes beside a game.
/// </summary>
public static class DxWndOptions
{
    private const string S = "target", Window = "Screen and window", Compat = "Compatibility", Pointer = "Mouse";

    private static Option Bit(string key, uint bit, string group, string title, string help, bool on = false, bool advanced = false) =>
        new(S, key, group, title, help, OptionType.Bool, on ? "true" : "false") { Bit = bit, Advanced = advanced };

    public static Option FrameLimit { get; } = new(S, "maxfps0", Window, "Highest frame rate", "For games that run too fast on new computers. 0 means no limit.", OptionType.Number, "0")
        { Min = 0, Max = 1000, With = [("flagg0", 0x00001000), ("flags0", LimitFrequency)] };

    /// <summary>The program it is meant for: DxWnd leaves others in the folder alone.</summary>
    internal static Option Target { get; } = new(S, "path0", "", "", "", OptionType.Text, "");

    public static IReadOnlyList<Option> All { get; } =
    [
        Bit("flagg0", 0x08000000, Window, "Run in a window", "Without this DxWnd only works around quirks.", true),
        new(S, "coord0", Window, "Size of the window", "", OptionType.Choice, "1")
        {
            Choices = [new("1", "Width and height below"), new("2", "Desktop without the taskbar"), new("3", "Whole screen")],
        },
        new(S, "sizx0", Window, "Width", "", OptionType.Number, "800") { Min = 320, Max = 16384 },
        new(S, "sizy0", Window, "Height", "", OptionType.Number, "600") { Min = 200, Max = 16384 },
        Bit("flagg0", 0x00000010, Window, "Keep the proportions", "Uses width and height as the proportions, for example 800 and 600 for 4:3."),
        Bit("flagi0", 0x00008000, Window, "Black background", "Hides the desktop behind the window."),
        FrameLimit,
        Bit("flag0", 0x00000004, Pointer, "Keep the mouse pointer in the window", ""),
        new(S, "winver0", Compat, "Windows version the game sees", "", OptionType.Choice, "-1")
        {
            Choices = [new("-1", "The real one"), new("0", "Windows 95"), new("1", "Windows 98"), new("2", "Windows Me"), new("3", "Windows 2000"), new("4", "Windows XP"), new("6", "Windows Vista"), new("7", "Windows 7")],
            With = [("flagg0", 0x00400000)],
        },
        Bit("flagh0", 0x00000200, Compat, "Use only one processor core", "Against crashes and stuttering in games from before 2005."),
        Bit("flagg0", 0x10000000, Compat, "Report little memory", "For games that refuse to start because memory or disk space is too large for them."),
    ];

    private const uint LimitFrequency = 0x00000008;

    /// <summary>What DxWnd 2.06.16 presets for a new game in its own window, but centred on the screen.</summary>
    internal const string Template = """
        [target]
        path0=
        ver0=0
        coord0=1
        posx0=50
        posy0=50
        sizx0=800
        sizy0=600
        initresw0=800
        initresh0=600
        flag0=673185824
        flagg0=1207959552
        flagh0=22
        flagi0=4325380
        flagj0=4224
        flagk0=65536
        flagm0=33554432
        flagn0=17825796
        flagp0=8192
        flagr0=128
        flagv0=-2147483648
        flagw0=1048576
        maxfps0=0
        renderer0=3
        maxddinterface0=7
        slowratio0=2
        winver0=0
        """;
}

/// <summary>The settings of dxwrapper that players need, from its documentation. Its file holds many more.</summary>
public static class DxWrapperOptions
{
    private const string Window = "Screen and window", Picture = "Picture", Compat = "Compatibility", Log = "Log";

    private static Option Flag(string section, string key, string group, string title, string help, bool advanced = false) =>
        Pick(section, key, group, title, help, "0", ("1", "On"), ("0", "Off")) with { Advanced = advanced };

    private static Option Way(string key) => new("Compatibility", key, "", "", "", OptionType.Text, "0");

    /// <summary>What dxwrapper takes over; chosen on the page of the game.</summary>
    internal static IReadOnlyList<(Engines Engine, Option Option)> Ways { get; } =
        [(Engines.DxDirectDraw, Way("Dd7to9")), (Engines.DxDDrawCompat, Way("DDrawCompat")), (Engines.DxDirect3D8, Way("D3d8to9")), (Engines.DxDirect3D9, Way("EnableD3d9Wrapper"))];

    public static Option FrameLimit { get; } = new("d3d9", "LimitPerFrameFPS", Picture, "Highest frame rate", "For games that run too fast on new computers. 0 means no limit.", OptionType.Number, "0") { Max = 1000 };

    internal static Option Mods { get; } = Flag("Plugins", "LoadPlugins", Compat, "Load mods (.asi files)",
        "From the folder of the game and its subfolders “scripts” and “plugins”. Only where no mod loader does this already.");

    public static IReadOnlyList<Option> All { get; } =
    [
        Flag("d3d9", "EnableWindowMode", Window, "Run in a window", ""),
        Flag("d3d9", "WindowModeBorder", Window, "Window with a frame", ""),
        Flag("d3d9", "FullscreenWindowMode", Window, "Full screen as a window without a frame", "Makes switching to other programs easier."),
        Flag("Dd7to9", "DdrawUseNativeResolution", Window, "Enlarge to the resolution of the screen", ""),
        Flag("Dd7to9", "DdrawMaintainAspectRatio", Window, "Keep the proportions when enlarging", ""),
        Pick("d3d9", "AntiAliasing", Picture, "Edge smoothing (MSAA)", "Some games draw wrongly with it.", "0", ("0", "As the game asks"), ("2", "2x"), ("4", "4x"), ("8", "8x"), ("16", "16x")),
        Flag("d3d9", "EnableVSync", Picture, "Always wait for the screen (VSync)", ""),
        FrameLimit,
        Pick("d3d9", "ShowFPSCounter", Picture, "Show frames per second", "", "0", ("0", "Off"), ("1", "Top left"), ("2", "Top right"), ("4", "Bottom left"), ("3", "Bottom right")),
        Flag("Dd7to9", "DdrawRemoveScanlines", Picture, "Fill the blank lines in videos", ""),
        Pick("Compatibility", "WinVersionLie", Compat, "Windows version the game sees", "", "off",
            ("off", "The real one"), ("95", "Windows 95"), ("nt4", "Windows NT 4"), ("98", "Windows 98"), ("2000", "Windows 2000"), ("xp", "Windows XP")),
        Flag("Compatibility", "SingleProcAffinity", Compat, "Use only one processor core", "Against crashes and stuttering in games from before 2005."),
        Flag("Compatibility", "FixPerfCounterUptime", Compat, "Hide how long the computer has been running", "Against stuttering in games that cannot cope with more than a day."),
        Flag("Compatibility", "HandleExceptions", Compat, "Catch certain crashes", "For example when an old game measures the speed of the processor."),
        Mods,
        Flag("Dd7to9", "DdrawLimitDisplayModeCount", Compat, "Offer fewer resolutions", "Some games crash when there are too many.", true),
        Pick("ddraw", "DdrawOverrideBitMode", Compat, "Colour depth", "", "0", ("0", "As the game asks"), ("16", "16 bits"), ("32", "32 bits")) with { Advanced = true },
        Pick("General", "DisableLogging", Log, "Write a log", "", "0", ("0", "On"), ("1", "Off")),
    ];
}

/// <summary>The settings of DXVK that players need, for its dxvk.conf. The project's own file explains the rest.</summary>
public static class DxvkOptions
{
    private const string Picture = "Picture", Window = "Screen and window", Compat = "Compatibility", Show = "Display";
    // (the file has no sections)
    private const string S = "";

    private static Option Three(string key, string group, string title, string help, string on, string off) =>
        Pick(S, key, group, title, help, "Auto", ("Auto", "Automatic"), ("True", on), ("False", off));

    public static Option FrameLimit { get; } = new(S, "d3d9.maxFrameRate", Picture, "Highest frame rate", "For games that run too fast on new computers. 0 means no limit.", OptionType.Number, "0") { Max = 1000 };

    public static IReadOnlyList<Option> All { get; } =
    [
        Pick(S, "d3d9.presentInterval", Picture, "Vertical sync", "Against torn images.", "-1", ("-1", "As the game asks"), ("0", "Off"), ("1", "On")),
        FrameLimit,
        Pick(S, "d3d9.samplerAnisotropy", Picture, "Texture filter", "Sharper textures at a distance.", "-1", ("-1", "As the game asks"), ("0", "Off"), ("2", "2x"), ("4", "4x"), ("8", "8x"), ("16", "16x")),
        Three("dxvk.tearFree", Picture, "Without torn images", "Also where the game has turned vertical sync off. Not every graphics driver can do this.", "Always", "Never") with { Advanced = true },

        Flag(S, "dxvk.allowFse", Window, "Real fullscreen", "For variable refresh rates (G-Sync, FreeSync). Switching to other programs may then no longer work.", false),
        Pick(S, "d3d9.forceAspectRatio", Window, "Offer only this aspect ratio", "For games that break if they see very wide screens.", "", ("", "All"), ("4:3", "4:3"), ("16:9", "16:9"), ("16:10", "16:10")),
        Num(S, "d3d9.forceRefreshRate", Window, "Offer only this refresh rate (Hz)", "For games that choose the lowest one. 0 means all.", "0", 0, 1000),

        Num(S, "d3d9.maxAvailableMemory", Compat, "Reported video memory (MB)", "Some games stumble over large values.", "4096", 1, 65536),
        Flag(S, "d3d9.modeCountCompatibility", Compat, "Offer only a few resolutions", "Some games crash when there are too many.", false),
        Flag(S, "d3d9.deviceLossOnFocusLoss", Compat, "Tell the game when it goes into the background", "Some games wait for this after switching to another program.", false, true),
        Flag(S, "d3d9.forceSamplerTypeSpecConstants", Compat, "Correct wrong texture types", "Repairs the picture in some old games.", false, true),
        Flag(S, "d3d8.shadowPerspectiveDivide", Compat, "Shadows as on the GeForce 3 and 4", "For games with Direct3D 8 that come from the Xbox.", false, true),
        Num(S, "d3d9.maxFrameLatency", Compat, "Images prepared in advance", "Fewer may make mouse and keyboard respond faster. 0 leaves it to the game.", "0", 0, 16) with { Advanced = true },

        Pick(S, "dxvk.hud", Show, "Show in the picture", "Shows in the game whether DXVK is at work.", "", ("", "Nothing"), ("fps", "Frame rate"), ("devinfo,fps,api,version", "Graphics card, versions and frame rate")),
    ];
}

/// <summary>The settings of DDrawCompat that players need, from its documentation. The game's own window for them (Shift+F11) has more.</summary>
public static class DDrawCompatOptions
{
    private const string Picture = "Picture", Window = "Screen and window", Compat = "Compatibility", Log = "Log";
    // (the file has no sections)
    private const string S = "";

    public static Option FrameLimit { get; } = new(S, "FpsLimiter", Picture, "Highest frame rate", "From 10 to 200, only in full screen. 0 means no limit.", OptionType.Number, "0") { Max = 200, Least = 10, Mode = "flipstart" };

    public static Option LogLevel { get; } = Pick(S, "LogLevel", Log, "Write a log", "", "info", ("info", "On"), ("none", "Off"));

    public static IReadOnlyList<Option> All { get; } =
    [
        FrameLimit,
        Pick(S, "ResolutionScale", Picture, "Resolution", "Draws 3D graphics in more detail than the game knows.", "app(1)", ("app(1)", "As the game asks"), ("app(2)", "2x"), ("app(4)", "4x"), ("display(1)", "As the desktop")),
        Pick(S, "Antialiasing", Picture, "Edge smoothing (MSAA)", "Some games draw wrongly with it.", "off", ("off", "Off"), ("msaa2x", "2x"), ("msaa4x", "4x"), ("msaa8x", "8x")),
        Pick(S, "TextureFilter", Picture, "Texture filtering", "", "app",
            ("app", "As the game asks"), ("point", "None"), ("bilinear", "Bilinear"), ("trilinear", "Trilinear"), ("af4x", "Anisotropic 4x"), ("af8x", "Anisotropic 8x"), ("af16x", "Anisotropic 16x")),
        Pick(S, "VSync", Picture, "Vertical sync", "Against torn images.", "app", ("app", "As the game asks"), ("off", "Off"), ("on", "On")),

        Pick(S, "FullscreenMode", Window, "Full screen", "A window without a frame makes switching to other programs easier.", "borderless", ("borderless", "Window without a frame"), ("exclusive", "Real fullscreen")),
        Pick(S, "DisplayAspectRatio", Window, "Aspect ratio of the picture", "", "app", ("app", "As the game asks"), ("display", "Fills the screen"), ("4:3", "4:3"), ("16:9", "16:9")),
        Pick(S, "DisplayFilter", Window, "Enlarge the picture", "", "bilinear(0)", ("bilinear(0)", "Smooth"), ("point", "Sharp pixels"), ("integer", "Sharp pixels, whole steps only")),
        Pick(S, "DesktopColorDepth", Window, "Colour depth in a window", "For games that refuse to run in a window with 32 bits.", "initial", ("initial", "As the desktop"), ("8", "8 bits (256 colours)"), ("16", "16 bits"), ("32", "32 bits")),

        Pick(S, "AltTabFix", Compat, "Switching to other programs", "If parts of the picture are missing after coming back to the game.", "off",
            ("off", "As the game does it"), ("keepvidmem", "Keep the video memory"), ("noactivateapp", "Do not tell DirectDraw")),
        Pick(S, "CpuAffinity", Compat, "Processor cores", "Old games often have trouble with several cores.", "1", ("1", "One"), ("all", "All")),
        Pick(S, "SupportedResolutions", Compat, "Offered resolutions", "Some games crash when there are too many.", "native, 640x480, 800x600, 1024x768", ("native, 640x480, 800x600, 1024x768", "All"), ("640x480, 800x600, 1024x768", "Classic ones only")),
        Pick(S, "AlternatePixelCenter", Compat, "Shift the picture by half a pixel", "Against thin lines between tiles and blurred text.", "off", ("off", "Off"), ("on", "On")) with { Advanced = true },
        Pick(S, "SoftwareDevice", Compat, "Software drawing", "Lets the graphics card do what the game would work out itself.", "rgb", ("rgb", "As the game does it"), ("hal", "Through the graphics card")) with { Advanced = true },

        LogLevel,
    ];
}

/// <summary>The settings of Special K that players need, for its dxgi.ini. It has many more, in a window of its own inside the game.</summary>
public static class SpecialKOptions
{
    private const string Picture = "Picture", Window = "Screen and window", Input = "Mouse and keyboard";

    public static Option FrameLimit { get; } = new("Render.FrameRate", "TargetFPS", Picture, "Highest frame rate", "For games that run too fast on new computers. 0 means no limit.", OptionType.Number, "0") { Max = 1000 };
    public static Option Hdr { get; } = Flag("SpecialK.HDR", "Use16BitSwapChain", Picture, "HDR for games without it", "Needs a screen with HDR that is turned on in Windows. Brightness and colours are set in the game: Ctrl+Shift+Backspace opens the window of Special K.", false);

    public static IReadOnlyList<Option> All { get; } =
    [
        FrameLimit,
        new("Render.FrameRate", "BackgroundFPS", Picture, "Highest frame rate in the background", "While another program is in front. 0 means the same as above.", OptionType.Number, "0") { Max = 1000 },
        Pick("Render.FrameRate", "PresentationInterval", Picture, "Vertical sync", "Against torn images.", "-1", ("-1", "As the game asks"), ("0", "Off"), ("1", "On")),
        Hdr,

        Flag("Window.System", "Borderless", Window, "Window without a frame", "Makes switching to other programs easier. The game itself has to run in a window.", false),
        Flag("Window.System", "Fullscreen", Window, "Enlarge the window to the whole screen", "", false),
        Flag("Window.System", "Center", Window, "Centre the window", "", false),
        Flag("Window.System", "RenderInBackground", Window, "Keep running in the background", "The game does not notice that another program is in front.", false),
        Flag("Window.System", "MuteInBackground", Window, "Silent in the background", "", false),

        Flag("Window.System", "ConfineCursor", Input, "Keep the mouse in the window", "", false),
        Flag("Window.System", "FixMouseCoords", Input, "Correct the mouse in an enlarged window", "If the pointer does not hit what it points at.", false, true),
        Flag("Window.System", "FixStuckAltTabKeys", Input, "Release keys after switching to another program", "If the game takes a key for pressed that no longer is.", true, true),
    ];
}
