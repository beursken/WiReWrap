namespace WiReWrap.Core;

/// <summary>Why something is not offered.</summary>
/// <param name="IsCertain">It cannot work. Otherwise it only makes no sense as far as can be told, and may be tried all the same.</param>
public sealed record Obstacle(string Text, bool IsCertain)
{
    /// <summary>The user can do something about it, so it is shown and not left out.</summary>
    public bool CanChange { get; init; }
}

/// <summary>The games that the list can be limited to.</summary>
public enum GameFilter { All, Eax, Sound, Graphics, Other, SetUp }

/// <summary>Tells what makes sense for a game on this computer, from its program, its folder and what the computer has.</summary>
public static class Suitability
{
    private static readonly Version OldestVulkan = new(1, 4), OldestDirect3D = new(10, 0), Direct3D11 = new(11, 0), Direct3D101 = new(10, 1);

    /// <summary>What speaks against a part for this game, or null.</summary>
    /// <param name="pc">Null as long as it is not known.</param>
    /// <param name="antiCheat">The protection against cheating that was found.</param>
    /// <param name="info">What the list of the games with EAX says.</param>
    public static Obstacle? Of(Engines part, GameAnalysis a, Computer? pc, IReadOnlyList<string> antiCheat, GameInfo? info = null)
    {
        static Obstacle Never(string text) => new(text, true);
        static Obstacle Hardly(string text) => new(text, false);

        // ---- what cannot be
        var isMark = (part & Engines.Marks) != 0;
        if (a.Bits is not (Bits.X86 or Bits.X64)) return Never(Texts.T("The program file cannot be read."));
        if (a.Bits == Bits.X64 && (isMark || part is Engines.Real or Engines.RealWinmm || (part & ~Engines.Sound) != 0 && (part & Wrappers.Possible(a.Bits)) == 0))
            return Never(Texts.T("Only for 32-bit games."));
        if (part == Engines.Dxvk && pc is { Cards.Count: > 0 })
        {
            if (pc.Vulkan(a.Bits) is not { } v) return Never(Texts.T("The driver of the graphics card does not bring Vulkan."));
            if (v < OldestVulkan) return Never(Texts.F("Needs Vulkan {0}, the driver of the graphics card brings {1}. A newer driver may help.", OldestVulkan, v.ToString(2)));
        }
        if (part == Engines.SpecialK && Wrappers.SpecialKNeeds(a) is null) return Never(Texts.T("Only for games with Direct3D 10 to 12, or for older ones that dgVoodoo 2 can draw."));
        if (part == Engines.XLiveLessNess && !a.Live) return Never(Texts.T("Only for games with Games for Windows LIVE."));
        if ((part == Engines.SpecialK || (part & Engines.DgVoodoo) != 0) && pc?.Direct3D is { } level && level < OldestDirect3D) return Never(Texts.F("Needs a graphics card with Direct3D {0}.", OldestDirect3D));

        if ((part & Engines.ForGothic) != 0 && !a.IsGothic) return Never(Texts.T("Only for Gothic 1 and 2."));
        if (part == Engines.Gd3d11 && pc?.Direct3D is { } can && can < Direct3D11) return Never(Texts.F("Needs a graphics card with Direct3D {0}.", Direct3D11));

        if ((part & Engines.ForUnreal) != 0)
        {
            if (!a.IsUnreal) return Never(Texts.T("Only for Unreal, Unreal Tournament, Deus Ex and a few other games with Unreal Engine 1."));
            if (a.UnrealPackage is null) return Never(Texts.T("Not made for this version of the game. The newer patches by OldUnreal bring renderers of their own.")) with { CanChange = true };
            if (part == Engines.UnrealOpenGlDrv)
            {
                if (UnrealEngine.OpenGlDrvFor(a.UnrealPackage) is null) return Never(Texts.T("Not made for this game."));
                if (pc is { Cards.Count: > 0 } && !pc.Cards.Any(c => new[] { "NVIDIA", "GeForce", "AMD", "Radeon" }.Any(n => c.Name.Contains(n, StringComparison.OrdinalIgnoreCase))))
                    return Never(Texts.T("Needs a graphics card by NVIDIA or AMD."));
            }
            if (part == Engines.UnrealDirect3D10 && pc?.Direct3D is { } has && has < OldestDirect3D) return Never(Texts.F("Needs a graphics card with Direct3D {0}.", OldestDirect3D));
        }
        if ((part & Engines.ForDiablo) != 0 && !a.IsDiabloII) return Never(Texts.T("Only for Diablo II."));
        if (part == Engines.D2dx && pc?.Direct3D is { } knows && knows < Direct3D101) return Never(Texts.F("Needs a graphics card with Direct3D {0}.", Direct3D101));

        // ---- what makes no sense
        if (a.Emulator is { } emulator) return Hardly(Texts.F("The game runs in {0}, which does this itself.", emulator));
        if (antiCheat.Count > 0 && (isMark || part is Engines.Dxvk or Engines.SpecialK or Engines.XLiveLessNess or Engines.DDrawCompat)) return Hardly(Texts.F("The game has protection against cheating ({0}), which can take this for cheating.", string.Join(", ", antiCheat)));
        if (isMark && a.Protection is { } protection) return Hardly(Texts.F("The program is copy-protected ({0}) and may not start once it is changed.", protection));

        var old = a.Graphics & (Engines.DgVoodoo | Engines.D3drm);
        var drawsKnown = (old & Engines.DgVoodoo) != 0 || a.Newer != 0 || a.OpenGl;
        const Engines direct = Engines.DgDirectDraw | Engines.DgDirect3D8 | Engines.DgDirect3D9;
        var modern = drawsKnown && (old & Engines.DgVoodoo) == 0;
        static Obstacle Absent() => Hardly(Texts.T("Not recognised in the game."));
        if ((part & Engines.ForGothic) != 0)
            return a.IsKnownGothic ? null : Hardly(a.GothicProgram is { } other
                ? Texts.F("Most likely does not know this program. Choose {0} above instead.", other)
                : Texts.T("Most likely does not know this version of the game.")) with { CanChange = true };
        return part switch
        {
            // (some games name Direct3D 9 nowhere and use it all the same)
            Engines.Dxvk when !Wrappers.CanUseDxvk(a) => Hardly(Texts.T("Only for games with Direct3D 8 or 9.")),
            Engines.Real or Engines.Dsoal when a is { OpenAl: true, DirectSound: false } && !a.Recommended.HasFlag(Engines.Real) => Hardly(Texts.T("The game plays through OpenAL and not through DirectSound.")),
            Engines.OpenAlSoft when a is { OpenAl: false, DirectSound: true } && !a.Recommended.HasFlag(Engines.OpenAlSoft) => Hardly(Texts.T("The game plays through DirectSound and not through OpenAL.")),
            // (up to EAX 4 a game can do without OpenAL, and then nothing of it is in its files)
            Engines.OpenAlSoft when !a.OpenAl && !a.Recommended.HasFlag(Engines.OpenAlSoft) && info is { Api: not "openal", Eax.Length: > 0 } && info.Eax.Max() <= 4 => Hardly(Texts.T("No OpenAL was recognised in the game.")),
            Engines.RealWinmm when pc?.Sound is { IsSurround: true } && !a.Recommended.HasFlag(Engines.RealWinmm) && info is { Eax.Length: > 0 } => Hardly(Texts.T("With more than two speakers, EAX suits the game better than A3D.")),
            Engines.DgVoodoo when modern => Hardly(DrawsWith(a)),
            Engines.DgDirectDraw or Engines.DgDirect3D8 or Engines.DgDirect3D9 or Engines.DgGlide or Engines.D3drm when drawsKnown && (old & part) == 0 => Absent(),
            Engines.DxWnd when modern && !a.OpenGl => Hardly(DrawsWith(a)),
            Engines.DxWrapper when drawsKnown && (old & direct) == 0 => old == Engines.DgGlide ? Absent() : Hardly(DrawsWith(a)),
            Engines.DDrawCompat when drawsKnown && !old.HasFlag(Engines.DgDirectDraw) => Hardly(Texts.T("Only for games with DirectDraw or Direct3D 1 to 7.")),
            Engines.DInputTo8 when a.Input != 0 && !a.Input.HasFlag(InputApis.DirectInput) => Hardly(Texts.T("The game does not use DirectInput 1 to 7.")),
            Engines.Xidi when drawsKnown && a.Input == 0 => Hardly(Texts.T("The game asks for no controller that Xidi could stand in for.")),
            Engines.OneCore when a.Newer != 0 && (old & direct & ~Engines.DgDirect3D9) == 0 => Hardly(Texts.T("Only useful for much older games.")),
            _ => null,
        };
    }

    private static string DrawsWith(GameAnalysis a) => Texts.F("The game draws with {0}, which this does not replace.", string.Join(", ", new[]
    {
        a.OpenGl ? "OpenGL" : null, a.Newer.HasFlag(NewDirect3D.Direct3D10) ? "Direct3D 10" : null, a.Newer.HasFlag(NewDirect3D.Direct3D11) ? "Direct3D 11" : null, a.Newer.HasFlag(NewDirect3D.Direct3D12) ? "Direct3D 12" : null,
        a.Graphics.HasFlag(Engines.DgGlide) ? "Glide" : null,
    }.OfType<string>()));

    /// <summary>Whether wrappers of this kind have something to do in the game, which is less than that they would run there.</summary>
    /// <param name="advised">What the program's own list recommends for this game.</param>
    public static bool IsFor(GameFilter kind, GameAnalysis a, GameInfo? info, Engines advised) => kind switch
    {
        GameFilter.All => true,
        GameFilter.Eax => info is not null && !a.IsWithoutEax,
        // (for a game in no list, that the interface is only supposed is not enough)
        GameFilter.Sound => (advised & Engines.Sound) != 0 || a.Supported && (info is not null || a.DirectSound || a.OpenAl),
        GameFilter.Graphics or GameFilter.Other => Fitting(kind, a, advised) != 0,
        _ => false,
    };

    /// <summary>The wrappers for graphics, or the others, that have something to do in the game.</summary>
    public static Engines Fitting(GameFilter kind, GameAnalysis a, Engines advised)
    {
        var fits = Engines.None;
        if (kind == GameFilter.Graphics)
        {
            fits = advised & (Wrappers.Drawing | Engines.D3drm);
            fits |= Remedies.ForThisGame(a);
            // (what draws with something newer as well, or with OpenGL, asks the old interfaces only about the graphics card)
            if (a is { Emulator: null, Newer: 0, OpenGl: false, DrawsOtherwise: false } && (a.Graphics & (Engines.DgDirectDraw | Engines.DgDirect3D8 | Engines.DgGlide | Engines.D3drm)) != 0)
                fits |= a.Graphics | (a.Graphics.HasFlag(Engines.DgDirectDraw) ? Engines.DDrawCompat : 0);
        }
        else if (kind == GameFilter.Other)
        {
            fits = advised & (Engines.DInputTo8 | Engines.Xidi | Engines.SpecialK | Engines.XLiveLessNess);
            if (a.Live) fits |= Engines.XLiveLessNess;
            if (a is { Emulator: null, Newer: not 0 } && Wrappers.SpecialKNeeds(a) is not null) fits |= Engines.SpecialK;
            if (a is { Emulator: null, Newer: 0 })
                fits |= (a.Input.HasFlag(InputApis.DirectInput) ? Engines.DInputTo8 | Engines.Xidi : 0) | (a.Input.HasFlag(InputApis.WinMm) ? Engines.Xidi : 0);
        }
        return fits & Wrappers.Possible(a.Bits);
    }

    // ---------------------------------------------------------------- single settings

    /// <summary>What on this computer speaks against a setting, or null.</summary>
    public static string? Of(Option o, Computer? pc)
    {
        if (pc is null) return null;
        if (o == SpecialKOptions.Hdr && pc.Screens.Count > 0)
            return !pc.CanHdr ? Texts.T("Not possible here: no screen that is turned on can do HDR.")
                : !pc.HdrOn ? Texts.T("Not possible at the moment: HDR is turned off in Windows. Turn it on under “System > Display > HDR”.") : null;
        return null;
    }

    /// <summary>What speaks against a sound profile, or null.</summary>
    public static string? Of(Profile p, Computer? pc) => HasChannels(p.Id, pc) ? null : TooFew(pc!.Sound!);

    private static string TooFew(SoundOutput s) => Texts.F("Not possible at the moment: Windows plays through “{0}” ({1}). More speakers are set up in the sound settings of Windows.", s.Name, SpeakersOf(s.Channels));

    /// <summary>Whether a value can be chosen: more speakers than Windows has set up would stay silent.</summary>
    public static bool IsPossible(ComponentKind kind, Option o, string value, Computer? pc) => !IsSpeakers(kind, o) || HasChannels(value, pc);

    private static bool HasChannels(string speakers, Computer? pc) => pc?.Sound is not { Channels: > 0 } sound
        || speakers switch { "quad" => 4, "5.1" or "surround51" => 6, "surround61" => 7, "7.1" or "surround71" or "3d71" => 8, "surround714" => 12, _ => 0 } <= sound.Channels;

    /// <summary>Why values are missing in a list, or null.</summary>
    public static string? WhyFewer(ComponentKind kind, Option o, Computer? pc) => pc is not null && o.Choices.Any(c => !IsPossible(kind, o, c.Value, pc))
        ? Texts.F("Windows plays through “{0}” ({1}). More speakers can be chosen here once they are set up in the sound settings of Windows.", pc.Sound!.Name, SpeakersOf(pc.Sound.Channels)) : null;

    private static bool IsSpeakers(ComponentKind kind, Option o) => (kind, o.Key) is (ComponentKind.Real, "speakers") or (ComponentKind.OpenAlSoft, "channels");

    public static string SpeakersOf(int channels) => channels switch
    {
        1 => Texts.T("Mono"), 2 => Texts.T("Stereo"), 4 => Texts.T("Quadraphonic"), 6 => "5.1", 7 => "6.1", 8 => "7.1", 12 => "7.1.4", _ => Texts.F("{0} channels", channels),
    };
}
