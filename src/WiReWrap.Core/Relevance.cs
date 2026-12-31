namespace WiReWrap.Core;

/// <summary>Tells which settings do nothing with what is chosen elsewhere, so that they need not be shown.</summary>
/// <param name="valueOf">What holds for a setting at the moment, the default included.</param>
/// <param name="pc">Null as long as it is not known.</param>
/// <param name="parts">What is set up for the game, or none if this is not about a single game.</param>
public sealed class Relevance(ComponentKind kind, Func<Option, string> valueOf, Computer? pc, Engines parts)
{
    private Option Find(string section, string key, uint bit = 0) => OptionFile.OptionsOf(kind).First(o => o.Section == section && o.Key == key && o.Bit == bit);
    /// <summary>The value as it is written among the choices: in a file that somebody has made it may stand in other letters.</summary>
    private string Value(string section, string key, uint bit = 0) => Find(section, key, bit) is var o && valueOf(o).Trim() is var v && o.Choices.FirstOrDefault(c => o.Same(c.Value, v)) is { } known ? known.Value : v;
    private bool IsOn(string section, string key, uint bit = 0) => Option.IsTrue(Value(section, key, bit));
    private string Because(string section, string key, uint bit = 0) => Texts.F("Has no effect at the moment because of “{0}”.", Texts.T(Find(section, key, bit).Title));

    /// <summary>Why the setting does nothing at the moment, or null if it does something or that cannot be told.</summary>
    public string? WhyIdle(Option o) => kind switch
    {
        ComponentKind.Real => Real(o),
        ComponentKind.OpenAlSoft => Alsoft(o),
        ComponentKind.DgVoodoo => DgVoodoo(o),
        ComponentKind.DxWnd => DxWnd(o),
        ComponentKind.DxWrapper => DxWrapper(o),
        ComponentKind.SpecialK when o.Key == "Fullscreen" && !IsOn("Window.System", "Borderless") => Because("Window.System", "Borderless"),
        ComponentKind.Xidi when o is { Section: "Log", Key: "Level" } && !IsOn("Log", "Enabled") => Because("Log", "Enabled"),
        _ => null,
    };

    private int? WindowsChannels => pc?.Sound is { Channels: > 0 } s ? s.Channels : null;

    private string? Real(Option o)
    {
        const string S = "default";
        int? channels = Value(S, "speakers") switch { "auto" => WindowsChannels, "stereo" or "headphones" => 2, "quad" => 4, "5.1" => 6, "7.1" => 8, _ => null };
        return o.Key switch
        {
            "hrtf" when channels > 2 => Because(S, "speakers"),
            "cmssintensity" when !IsOn(S, "cmss") => Because(S, "cmss"),
            "a3dreflections" when !IsOn(S, "a3d") => Because(S, "a3d"),
            "buffers" or "duration" when Value(S, "latency") != "0" => Because(S, "latency"),
            "midisynth" or "midirate" or "midireverb" when !IsOn(S, "midi") => Because(S, "midi"),
            "log3d" or "logeax" or "miditrace" or "logfile" when Value(S, "log") == "0" => Because(S, "log"),
            "gmdls" when !IsOn(S, "midi") && !IsOn(S, "redm") => Because(S, "redm"),
            _ => null,
        };
    }

    // (as in aluInitRenderer of OpenAL Soft: what is not stereo goes through a decoder, and never through HRTF)
    private string? Alsoft(Option o)
    {
        const string S = "general";
        var speakers = Value(S, "channels");
        // (how the project calls the layout, and thus the decoder file for it)
        // (the spatial sound of Windows has speakers of its own, and of a value that is not among the choices nothing is known)
        var layout = speakers.Length > 0 ? Find(S, "channels").Choices.Any(c => c.Value == speakers) ? speakers : null : IsOn("wasapi", "spatial-api") ? null : WindowsChannels switch { 1 => "mono", 2 => "stereo", 4 => "quad", 6 => "surround51", 7 => "surround61", 8 => "surround71", 12 => "surround714", _ => null };
        if (layout is not null)
        {
            var isStereo = layout == "stereo";
            var hasDecoder = !isStereo && layout != "mono" && !layout.StartsWith("ambi");
            if (o.Section == S && o.Key is "stereo-mode" or "stereo-encoding" or "cf_level" || IsHrtf(o)) { if (!isStereo) return Because(S, "channels"); }
            else if (o.Key == "ambi-format" && !layout.StartsWith("ambi")) return Because(S, "channels");
            else if (o.Key == "front-stablizer" && (!hasDecoder || layout == "quad")) return Because(S, "channels");
            else if (o.Section == "decoder" && o.Key != "nfc" && (!hasDecoder && (o.Key != "speaker-dist" || !layout.StartsWith("ambi")))) return Because(S, "channels");
            else if (IsLayout(o) && o.Key != layout) return Because(S, "channels");
            else if (o.Section == "decoder" && o.Key == "distance-comp" && Value("decoder", layout).Length == 0) return Because("decoder", layout);
            else if (o.Section == "decoder" && o.Key == "speaker-dist" && hasDecoder && Value("decoder", layout).Length > 0) return Because("decoder", layout);
            else if (o.Key == "nfc" && layout == "mono") return Because(S, "channels");
            // (two channels have it with UHJ, and with HRTF that goes by way of Ambisonics)
            else if (o.Key == "nfc" && isStereo && Value(S, "stereo-encoding") is var way and not ("" or "uhj") && (way != "hrtf" || Value(S, "hrtf-mode") == "full"))
                return Because(S, way == "hrtf" ? "hrtf-mode" : "stereo-encoding");
        }
        var method = Value(S, "stereo-encoding");
        return (o.Section, o.Key) switch
        {
            _ when IsHrtf(o) && method is not ("" or "hrtf") => Because(S, "stereo-encoding"),
            (S, "cf_level") when method is "hrtf" or "uhj" or "tsme" => Because(S, "stereo-encoding"),
            ("uhj", "encode-filter") when method != "uhj" => Because(S, "stereo-encoding"),
            ("tsme", "encode-filter") when method != "tsme" => Because(S, "stereo-encoding"),
            ("decoder", "speaker-dist") or ("game_compat", "nfc-scale") when !IsOn("decoder", "nfc") => Because("decoder", "nfc"),
            (S, "dither-depth") when Value(S, "dither") == "false" => Because(S, "dither"),
            ("wave", _) when !Value(S, "drivers").Contains("wave", StringComparison.OrdinalIgnoreCase) => Because(S, "drivers"),
            _ => null,
        };
    }

    private static bool IsHrtf(Option o) => o is { Section: "general", Key: "hrtf-mode" or "hrtf-size" or "default-hrtf" or "hrtf-paths" };
    private static bool IsLayout(Option o) => o is { Section: "decoder", Type: OptionType.File };

    private string? DgVoodoo(Option o)
    {
        if (o.Section == "Glide" && parts != 0 && !parts.HasFlag(Engines.DgGlide)) return Texts.T("Has no effect: Glide is not ticked for this game.");
        var isLeftToGame = IsOn("DirectX", "AppControlledScreenMode");
        // (Glide knows no such choice of the game)
        if (o.Key == "FullScreenMode") return isLeftToGame && !parts.HasFlag(Engines.DgGlide) ? Because("DirectX", "AppControlledScreenMode") : null;
        return !isLeftToGame && o.Key == (IsOn("General", "FullScreenMode") ? "CenterAppWindow" : "ScalingMode") ? Because("General", "FullScreenMode") : null;
    }

    private string? DxWnd(Option o)
    {
        const string S = "target";
        const uint window = 0x08000000, proportions = 0x00000010;
        var isSize = o.Key is "sizx0" or "sizy0";
        if ((isSize || o.Key == "coord0" || o is { Key: "flagg0", Bit: proportions } or { Key: "flagi0" }) && !IsOn(S, "flagg0", window)) return Because(S, "flagg0", window);
        return isSize && Value(S, "coord0") is "2" or "3" && !IsOn(S, "flagg0", proportions) ? Because(S, "coord0") : null;
    }

    private string? DxWrapper(Option o)
    {
        if (parts != 0 && (o.Section switch
        {
            "Dd7to9" or "ddraw" => Engines.DxDirectDraw,
            "d3d9" => Engines.DxDirectDraw | Engines.DxDirect3D8 | Engines.DxDirect3D9,
            _ => parts,
        } & parts) == 0) return Texts.T("Has no effect with the parts of dxwrapper that are ticked for this game.");
        return o.Key switch
        {
            "WindowModeBorder" when !IsOn("d3d9", "EnableWindowMode") => Because("d3d9", "EnableWindowMode"),
            "DdrawMaintainAspectRatio" when !IsOn("Dd7to9", "DdrawUseNativeResolution") => Because("Dd7to9", "DdrawUseNativeResolution"),
            _ => null,
        };
    }
}
