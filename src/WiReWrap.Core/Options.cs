using System.Globalization;
using System.Text.RegularExpressions;
using static WiReWrap.Core.Make;

namespace WiReWrap.Core;

public enum OptionType { Bool, Choice, Number, Text, File, Folder }

public sealed record Choice(string Value, string Label);

/// <summary>One setting of a wrapper: where it stands in the ini file and how it is shown (in English, translated by the view).</summary>
public sealed record Option(string Section, string Key, string Group, string Title, string Help, OptionType Type, string Default)
{
    public IReadOnlyList<Choice> Choices { get; init; } = [];
    public double Min { get; init; }
    public double Max { get; init; }
    public bool Integer { get; init; } = true;
    /// <summary>What a File option looks for.</summary>
    public string Filter { get; init; } = "All files|*.*";
    /// <summary>Choices are suggestions: another value may be typed.</summary>
    public bool Editable { get; init; }
    public bool Advanced { get; init; }
    /// <summary>The setting is this bit of the number under its key.</summary>
    public uint Bit { get; init; }
    /// <summary>Bits under other keys that have to be on for any value but the default.</summary>
    public IReadOnlyList<(string Key, uint Bit)> With { get; init; } = [];
    /// <summary>The least value of a number whose 0 means that it is off.</summary>
    public double Least { get; init; }
    /// <summary>How a number other than 0 stands in the file: "flipstart" for "flipstart(60)", and "off" for 0.</summary>
    public string? Mode { get; init; }
    /// <summary>A page that tells where to get what is chosen here.</summary>
    public (string Text, string Address)? Link { get; init; }
    /// <summary>Meant for one game's file only.</summary>
    public bool PerGameOnly { get; init; }

    /// <summary>Whether two values mean the same.</summary>
    public bool Same(string a, string b) => Type == OptionType.Bool ? IsTrue(a) == IsTrue(b) : a.Equals(b, StringComparison.OrdinalIgnoreCase);
    public static bool IsTrue(string v) => v.ToLowerInvariant() is "true" or "1" or "yes" or "on";
    /// <summary>What the value is called, or the value itself.</summary>
    public string LabelOf(string v) => Type == OptionType.Bool ? IsTrue(v) ? Texts.T("On") : Texts.T("Off") : Choices.FirstOrDefault(c => Same(c.Value, v)) is { } c ? Texts.T(c.Label) : v;

    /// <summary>The whole number that lies so far from this value, within what is possible. What is no number counts as the default.</summary>
    public string StepFrom(string value, int by)
    {
        static double? Of(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;
        var to = Math.Clamp(Math.Round(Of(value) ?? Of(Default) ?? Min) + by, Min, Max);
        // (between off and the least value there is nothing)
        if (!IsOffOrEnough(to)) to = by > 0 ? Least : 0;
        return to.ToString(CultureInfo.InvariantCulture);
    }

    // (without a least value of its own, only Min counts: it can be negative)
    private bool IsOffOrEnough(double n) => Least <= 0 || n == 0 || n >= Least;

    /// <summary>Null if the value can stand in the file, else what is wrong with it.</summary>
    public string? Validate(string value)
    {
        if (value.AsSpan().IndexOfAny('\r', '\n') >= 0) return Texts.T("Line breaks are not possible.");
        if (Type != OptionType.Number) return null;
        if (Choices.Any(c => c.Value.Equals(value, StringComparison.OrdinalIgnoreCase))) return null;
        var ok = double.TryParse(value, NumberStyles.Float & ~NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var n)
                 && n >= Min && n <= Max && IsOffOrEnough(n) && (!Integer || n == Math.Floor(n));
        if (ok) return null;
        var (min, max) = ((Least > 0 ? Least : Min).ToString(CultureInfo.InvariantCulture), Max.ToString(CultureInfo.InvariantCulture));
        return Integer ? Texts.F("Please enter a whole number from {0} to {1}.", min, max) : Texts.F("Please enter a number (with a decimal point) from {0} to {1}.", min, max);
    }
}

/// <summary>Short ways to write down the usual kinds of options.</summary>
internal static class Make
{
    public static Option Flag(string section, string key, string group, string title, string help, bool on, bool advanced = false) =>
        new(section, key, group, title, help, OptionType.Bool, on ? "true" : "false") { Advanced = advanced };
    public static Option Pick(string section, string key, string group, string title, string help, string def, params (string V, string L)[] choices) =>
        new(section, key, group, title, help, OptionType.Choice, def) { Choices = [.. choices.Select(c => new Choice(c.V, c.L))] };
    public static Option Num(string section, string key, string group, string title, string help, string def, double min, double max, bool integer = true) =>
        new(section, key, group, title, help, OptionType.Number, def) { Min = min, Max = max, Integer = integer };
}

public static class RealOptions
{
    private const string S = "default";
    private const string Sound = "Sound", Out = "Output", Music = "Music", Compat = "Compatibility", Log = "Log";

    private static Option Flag(string key, string group, string title, string help, bool on, bool advanced = false) =>
        Make.Flag(S, key, group, title, help, on, advanced);
    private static Option Pick(string key, string group, string title, string help, string def, params (string V, string L)[] choices) =>
        Make.Pick(S, key, group, title, help, def, choices);
    private static Option Num(string key, string group, string title, string help, int def, int min, int max) =>
        Make.Num(S, key, group, title, help, def.ToString(), min, max);

    /// <summary>Every setting reAL 4.0 reads (src/config.c), with its own limits and defaults.</summary>
    public static IReadOnlyList<Option> All { get; } =
    [
        Pick("speakers", Sound, "Speakers", "“Automatic” follows the Windows setting.", "auto",
            ("auto", "Automatic"), ("stereo", "Stereo"), ("headphones", "Headphones"), ("quad", "Quadraphonic"), ("5.1", "5.1"), ("7.1", "7.1")),
        new(S, "hrtf", Sound, "HRTF (3D sound for headphones)", "Lets you hear on headphones where a sound comes from, also from behind and above. “Built in” works without anything else. “Automatic” only does something if you have a reAL_hrtf file.", OptionType.File, "auto")
        {
            Choices = [new("auto", "Automatic"), new("builtin", "Built in"), new("off", "Off")],
            Editable = true, Filter = "HRTF files|*.sofa;*.bin|All files|*.*", Link = ("Other HRTF files (SOFA)", "https://www.sofaconventions.org/mediawiki/index.php/Files"),
        },
        Flag("cmss", Sound, "CMSS-3D (surround from stereo)", "Spreads stereo sound (music, videos) over all speakers, or virtually over headphones.", false),
        Num("cmssintensity", Sound, "CMSS-3D level", "Volume of the rear channels: −100 is strongest, 99 weakest.", 0, -100, 99),
        Pick("resampler", Sound, "Sound quality (resampler)", "How sounds with a low sample rate are converted. “Clean” suits most games. “Bright” gives very old games with dull sounds (11 kHz) their treble back.", "sinc",
            ("sinc", "Clean (sinc)"), ("bright", "Bright"), ("linear", "Simple (linear)"), ("alchemy", "Like ALchemy (from reAL 3.3)")),
        Flag("a3d", Sound, "Aureal A3D", "For games with A3D 2.0, from reAL 4 also with A3D 1.x. Turn on for single games only: a game that also knows EAX may then use A3D instead. Also needs winmm.dll.", false),
        Num("a3dreflections", Sound, "A3D reflections (%)", "Volume of the echoes from walls.", 100, 0, 200),

        Num("latency", Out, "Latency (ms)", "If the sound crackles, enter 100, for example. With 0 it is 50, unless buffers and buffer length are changed.", 0, 0, 500),
        Num("buffers", Out, "Buffers", "As in ALchemy. More buffers help against crackling but add delay.", 4, 2, 64) with { Advanced = true },
        Num("duration", Out, "Buffer length (ms)", "As in ALchemy.", 25, 5, 500) with { Advanced = true },
        Num("maxvoicecount", Out, "Maximum voices", "How many simultaneous sounds are reported as hardware voices.", 128, 16, 1024) with { Advanced = true },
        new(S, "outrate", Out, "Sample rate", "A number in Hz (8000 to 192000) is possible as well.", OptionType.Number, "device")
        {
            Choices = [new("device", "Same as the device"), new("game", "Same as the game"), new("44100", "44100"), new("48000", "48000"), new("96000", "96000")],
            Editable = true, Min = 8000, Max = 192000, Advanced = true,
        },
        new(S, "outbits", Out, "16-bit output", "No use on Windows, meant for Wine.", OptionType.Choice, "device")
            { Choices = [new("device", "Same as the device"), new("16", "16-bit")], Advanced = true },
        Flag("dither", Out, "Dither at 16-bit", "Smooths quiet sounds with 16-bit output.", true, true),

        Flag("redm", Music, "reDM (its own DirectMusic)", "Plays DirectMusic through reAL instead of Microsoft’s components.", false),
        new(S, "gmdls", Music, "Instruments", "Another DLS file or SoundFont. Empty uses gm.dls from Windows.", OptionType.File, "")
            { Filter = "Instruments|*.dls;*.sf2|All files|*.*" },
        Flag("midi", Music, "MIDI through reAL", "For games that play their music through the MIDI functions of Windows.", false),
        Pick("midisynth", Music, "MIDI sound", "", "vista", ("vista", "Like Windows Vista and later"), ("xp", "Like Windows XP")),
        new(S, "midirate", Music, "MIDI sample rate", "11025 to 48000 Hz.", OptionType.Number, "22050")
            { Choices = [new("22050", "22050"), new("44100", "44100"), new("48000", "48000"), new("auto", "Same as the output")], Editable = true, Min = 11025, Max = 48000 },
        Flag("midireverb", Music, "MIDI reverb", "", false),
        Flag("disabledirectmusic", Music, "Turn DirectMusic off", "As in ALchemy: denies Microsoft’s DirectMusic the interfaces it needs.", false, true),

        Flag("fixes", Compat, "Bug fixes", "Off behaves exactly like ALchemy, including its bugs.", true),
        Pick("waveout", Compat, "waveOut through reAL", "Only takes effect with winmm.dll in the game folder.", "true", ("true", "Everything"), ("pcm", "Uncompressed only"), ("false", "Off")),
        Flag("enabled", Compat, "reAL active", "Off passes everything on to the DLL named below.", true, true),
        new(S, "realdsound", Compat, "Original dsound.dll", "Used for recording, and when reAL is turned off.", OptionType.File, "") { Filter = "DLL|*.dll|All files|*.*", Advanced = true },

        Pick("log", Log, "Log", "Writes reAL.log next to the game. Good for checking whether reAL is loaded.", "0",
            ("0", "Off"), ("1", "Basics"), ("2", "API calls"), ("3", "Everything (a lot)")),
        Flag("log3d", Log, "Log 3D calls", "", false, true),
        Flag("logeax", Log, "Log EAX calls", "", false, true),
        Flag("miditrace", Log, "Log MIDI calls", "", false, true),
        new(S, "logfile", Log, "Log file", "Empty writes reAL.log next to the game.", OptionType.Text, "") { Advanced = true },
    ];

    public static Option ReDm { get; } = All.First(o => o.Key == "redm");

    /// <summary>What applies to a game: its own value, or the one for all games.</summary>
    public static string? ValueFor(Option o, AppPaths paths, string exe) => OwnValue(o, exe) ?? Read(o, () => OptionFile.Global(ComponentKind.Real, paths));

    /// <summary>The game's own value.</summary>
    public static string? OwnValue(Option o, string exe) => Read(o, () => OptionFile.ForGame(ComponentKind.Real, exe));

    // (what cannot be read, since another program is just writing it, says nothing)
    private static string? Read(Option o, Func<OptionFile> open)
    {
        string? value = null;
        try { value = open().Get(o); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Reading the settings of reAL"); }
        return value;
    }
}

public static class AlsoftOptions
{
    private const string Out = "Output", Sound = "Sound", Eax = "EAX and effects", Surround = "Surround sound", Win = "Windows output", Limits = "Limits and performance", Rec = "Recording to a file", Game = "For this game only";

    private static Option Layout(string key, string title) =>
        new("decoder", key, Surround, $"Decoder file for {title}",
            "Only needed if your speakers stand at different distances. It tells OpenAL Soft how your speakers are set up. The project has templates (.ambdec): save one under another name, enter your distances with a text editor and choose the file here. Without a file, the usual setup applies.",
            OptionType.File, "") { Filter = "Decoder|*.ambdec|All files|*.*", Advanced = true, Link = ("Templates and what they are for", "https://github.com/kcat/openal-soft/tree/master/presets") };

    private static readonly (string, string)[] Filters = [("iir", "IIR (fast)"), ("fir256", "FIR 256"), ("fir512", "FIR 512 (more precise)")];

    /// <summary>The settings of alsoftrc.sample (1.25) that mean something on Windows.</summary>
    public static IReadOnlyList<Option> All { get; } =
    [
        Pick("general", "channels", Out, "Speakers", "“Automatic” follows the Windows setting. Only options that suit the choice are shown. Ambisonics needs a decoder of its own.", "",
            ("", "Automatic"), ("mono", "Mono"), ("stereo", "Stereo"), ("quad", "Quadraphonic"), ("surround51", "5.1"), ("surround61", "6.1"), ("surround71", "7.1"),
            ("surround714", "7.1.4"), ("3d71", "3D7.1"), ("ambi1", "Ambisonics, 1st order"), ("ambi2", "Ambisonics, 2nd order"), ("ambi3", "Ambisonics, 3rd order"), ("ambi4", "Ambisonics, 4th order")),
        Pick("general", "stereo-mode", Out, "Headphones or speakers", "“Automatic” asks Windows. With headphones you get HRTF, unless something else is chosen below.", "auto", ("auto", "Automatic"), ("speakers", "Speakers"), ("headphones", "Headphones")),
        Pick("general", "stereo-encoding", Out, "3D sound with two channels", "HRTF lets you hear on headphones where a sound comes from, also from behind and above. UHJ and TSME are for amplifiers that turn stereo into surround sound.", "",
            ("", "Automatic"), ("basic", "Plain stereo"), ("hrtf", "HRTF (for headphones)"), ("uhj", "UHJ (for amplifiers)"), ("tsme", "TSME (for amplifiers)")),
        new("general", "frequency", Out, "Sample rate", "The rate of the device is almost always best.", OptionType.Number, "")
            { Choices = [new("", "Same as the device"), new("44100", "44100"), new("48000", "48000"), new("96000", "96000"), new("192000", "192000")], Editable = true, Min = 8000, Max = 192000, Advanced = true },
        Num("general", "periods", Out, "Buffers", "If the sound crackles or drops out, raise this step by step. The sound then comes a little later.", "3", 2, 16),
        Num("general", "period_size", Out, "Buffer size (samples)", "64 to 8192. Smaller means less delay.", "512", 64, 8192) with { Advanced = true },
        new("general", "sample-type", Out, "Sample format", "The most precise one is float32.", OptionType.Choice, "float32")
            { Choices = [.. new[] { "int8", "uint8", "int16", "uint16", "int32", "uint32", "float32" }.Select(v => new Choice(v, v))], Advanced = true },
        new("general", "drivers", Out, "Driver order", "For example “wasapi,” or “-wasapi,”. Empty tries all of them. “wave” writes the sound to a file.", OptionType.Text, "") { Advanced = true },
        Num("general", "volume-adjust", Out, "Volume (dB)", "+6 is about twice as loud, −6 about half.", "0", -80, 24, false),
        Pick("general", "output-limiter", Out, "Limiter", "Lowers the volume for a moment where loud sounds would distort.", "", ("", "Automatic"), ("true", "On"), ("false", "Off")),
        new("general", "dither", Out, "Dither", "Adds very faint noise that hides rounding errors in quiet sounds.", OptionType.Choice, "") { Choices = [new("", "Automatic"), new("true", "On"), new("false", "Off")], Advanced = true },
        Num("general", "dither-depth", Out, "Dither bit depth", "0 follows the output format.", "0", 0, 24) with { Advanced = true },
        new("general", "ambi-format", Out, "Ambisonics format", "Has to match the decoder that follows.", OptionType.Choice, "ambix")
            { Choices = [.. new[] { "ambix", "fuma", "acn+fuma", "acn+n3d" }.Select(v => new Choice(v, v))], Advanced = true },

        Pick("general", "resampler", Sound, "Sound quality (resampler)", "How sounds with a low sample rate are converted. The list goes from simple to best; the better ones sound cleaner and need more processing time. “Good (Spline)” suits most games.", "spline",
            ("point", "None (rough)"), ("linear", "Simple (Linear)"), ("gaussian", "Good, softer (Gaussian)"), ("spline", "Good (Spline)"), ("fast_bsinc12", "Very good, fast (BSinc 12)"), ("bsinc12", "Very good (BSinc 12)"),
            ("fast_bsinc24", "Excellent, fast (BSinc 24)"), ("bsinc24", "Excellent (BSinc 24)"), ("fast_bsinc48", "Best, fast (BSinc 48)"), ("bsinc48", "Best (BSinc 48)")),
        Pick("general", "hrtf-mode", Sound, "HRTF quality", "The better it is, the more precisely you hear directions. Lower levels only help on slow computers.", "full",
            ("ambi1", "Low"), ("ambi2", "Medium"), ("ambi3", "Good"), ("ambi4", "Very good"), ("full", "Best")),
        Num("general", "hrtf-size", Sound, "HRTF filter length", "0 uses the full length.", "0", 0, 1024) with { Advanced = true },
        new("general", "default-hrtf", Sound, "HRTF data set", "Every ear hears differently. If directions sound wrong to you, enter the name of another data set from the folder below. Empty uses the built-in one.", OptionType.Text, "") { Advanced = true },
        new("general", "hrtf-paths", Sound, "Folder with HRTF files", "Folder with .mhr files. With a comma at the end, the usual folders are searched as well.", OptionType.Folder, "") { Advanced = true, Link = ("About these files", "https://github.com/kcat/openal-soft/blob/master/docs/hrtf.txt") },
        Pick("general", "cf_level", Sound, "Crossfeed", "Mixes left and right slightly on headphones, so that stereo sound is less tiring. Not together with HRTF.", "0",
            ("0", "Off"), ("1", "Weak"), ("2", "Medium"), ("3", "Strong"), ("4", "Weak (soft)"), ("5", "Medium (soft)"), ("6", "Strong (soft)")),
        Flag("general", "front-stablizer", Sound, "Use the centre speaker for sounds in front", "They then come more clearly from the middle.", false),

        Flag("eax", "enable", Eax, "EAX", "EAX 1 to 5 for OpenAL games.", true),
        Num("reverb", "boost", Eax, "Boost reverb (dB)", "+6 is about twice as loud, −6 about half.", "0", -24, 24, false),
        new("general", "default-reverb", Eax, "Force reverb", "Gives reverb even to games without effects.", OptionType.Choice, "")
        {
            Choices = [new("", "None"), .. "Generic,PaddedCell,Room,Bathroom,Livingroom,Stoneroom,Auditorium,ConcertHall,Cave,Arena,Hangar,CarpetedHallway,Hallway,StoneCorridor,Alley,Forest,City,Mountains,Quarry,Plain,ParkingLot,SewerPipe,Underwater,Drugged,Dizzy,Psychotic"
                .Split(',').Select(v => new Choice(v, v))],
        },
        new("general", "excludefx", Eax, "Exclude effects", "Separated by commas, for example “chorus,flanger”.", OptionType.Text, "") { Advanced = true },
        Flag("eax", "trace-commits", Eax, "Log EAX", "", false, true),

        Flag("decoder", "hq-mode", Surround, "High quality", "Treats low and high tones separately, so that directions become clearer.", true),
        Flag("decoder", "distance-comp", Surround, "Distance compensation", "Evens out speakers at different distances, as entered in the decoder file.", true, true),
        Flag("decoder", "nfc", Surround, "Near-field filter", "Simulates nearby sounds more precisely.", false, true),
        Num("decoder", "speaker-dist", Surround, "Speaker distance (m)", "How far the speakers are from you.", "1", 0.1, 10, false) with { Advanced = true },
        Layout("quad", "quadraphonic"), Layout("surround51", "5.1"), Layout("surround61", "6.1"), Layout("surround71", "7.1"), Layout("surround714", "7.1.4"), Layout("3d71", "3D7.1"),
        Pick("uhj", "decode-filter", Surround, "UHJ decoder filter", "For games with sounds in the UHJ format. The more precise filters need more processing time.", "iir", Filters) with { Advanced = true },
        Pick("uhj", "encode-filter", Surround, "UHJ encoder filter", "The more precise filters need more processing time.", "iir", Filters) with { Advanced = true },
        Pick("tsme", "encode-filter", Surround, "TSME encoder filter", "The more precise filters need more processing time.", "iir", Filters) with { Advanced = true },

        Flag("wasapi", "exclusive-mode", Win, "Exclusive mode", "Less delay, but other programs are silent meanwhile.", false),
        Flag("wasapi", "spatial-api", Win, "Windows spatial sound", "Experimental: output through the spatial sound interface of Windows.", false, true),
        Flag("wasapi", "allow-resampler", Win, "Allow resampling", "Windows converts the sound if the device needs another sample rate.", true, true),

        Num("general", "sources", Limits, "Maximum sound sources", "How many sounds a game can play at the same time.", "256", 1, 65536) with { Advanced = true },
        Num("general", "slots", Limits, "Maximum effect slots", "How many effects can run at the same time.", "64", 1, 1024) with { Advanced = true },
        Num("general", "sends", Limits, "Effects per sound", "How many effects can act on one sound.", "6", 0, 6) with { Advanced = true },
        Num("general", "rt-prio", Limits, "Real-time priority", "0 turns it off.", "1", 0, 99) with { Advanced = true },
        new("general", "disable-cpu-exts", Limits, "Turn CPU extensions off", "For example “sse4.1” or “all”. For troubleshooting only.", OptionType.Text, "") { Advanced = true },
        Flag("general", "trap-alc-error", Limits, "Stop on device errors", "For developers only.", false, true),
        Flag("general", "trap-al-error", Limits, "Stop on context errors", "For developers only.", false, true),

        new("wave", "file", Rec, "WAV file", "An existing file is overwritten.", OptionType.Text, "") { Advanced = true },
        Pick("wave", "format", Rec, "File format", "", "wav", ("wav", "WAV"), ("caf", "CAF")) with { Advanced = true },
        Flag("wave", "bformat", Rec, "Write as B-Format", "", false, true),

        new("game_compat", "default-error", Game, "Error value without a context", "Some games expect 0 here.", OptionType.Text, "0xA004") { PerGameOnly = true },
        Num("game_compat", "nfc-scale", Game, "Metres per game unit", "For the near-field filter.", "1", 0.0001, 100000, false) with { PerGameOnly = true },
        Flag("game_compat", "enable-sub-data-ext", Game, "AL_SOFT_buffer_sub_data", "For older games that need this extension.", false) with { PerGameOnly = true },
        Flag("game_compat", "reverse-x", Game, "Swap left and right", "", false) with { PerGameOnly = true },
        Flag("game_compat", "reverse-y", Game, "Swap up and down", "", false) with { PerGameOnly = true },
        Flag("game_compat", "reverse-z", Game, "Swap front and back", "", false) with { PerGameOnly = true },
        new("game_compat", "vendor-override", Game, "Reported vendor", "", OptionType.Text, "") { PerGameOnly = true, Advanced = true },
        new("game_compat", "version-override", Game, "Reported version", "", OptionType.Text, "") { PerGameOnly = true, Advanced = true },
        new("game_compat", "renderer-override", Game, "Reported renderer", "", OptionType.Text, "") { PerGameOnly = true, Advanced = true },
    ];
}

/// <summary>The settings of one ini file, for every game or for one.</summary>
public sealed partial class OptionFile
{
    public ComponentKind Kind { get; }
    public string Path { get; }
    private readonly IniFile _ini;
    // reAL also takes keys above the first section, and the files of DXVK and DDrawCompat have no sections
    private readonly bool _headless;
    private readonly bool _isUtf8;

    // the files of dgVoodoo, DxWnd and dxwrapper always hold every key: there the default is written instead of nothing
    private bool Complete => Kind is ComponentKind.DgVoodoo or ComponentKind.DxWnd or ComponentKind.DxWrapper;

    /// <param name="template">Where a file that is not there yet begins.</param>
    public OptionFile(ComponentKind kind, string path, string? template = null)
    {
        Kind = kind;
        Path = path;
        _headless = kind is ComponentKind.Real or ComponentKind.Dxvk or ComponentKind.DDrawCompat;
        var (ignoreCase, encoding, alsoft) = kind switch
        {
            ComponentKind.OpenAlSoft => (false, IniFile.Utf8, true),
            ComponentKind.Dxvk => (false, IniFile.Utf8, false),
            ComponentKind.SpecialK or ComponentKind.DDrawCompat => (true, IniFile.Utf8, false),
            _ => (true, IniFile.Ansi, false),
        };
        _isUtf8 = encoding == IniFile.Utf8;
        IniFile? ini = null;
        Patience.Try(() => ini = File.Exists(path) ? IniFile.Load(path, ignoreCase, encoding, alsoft)
            : kind == ComponentKind.DxWnd ? IniFile.Parse(DxWndOptions.Template, ignoreCase, encoding)
            : IniFile.Load(template ?? path, ignoreCase, encoding, alsoft));
        _ini = ini!;
    }

    public static IReadOnlyList<Option> OptionsOf(ComponentKind kind) => kind switch
    {
        ComponentKind.Real => RealOptions.All,
        ComponentKind.OpenAlSoft => AlsoftOptions.All,
        ComponentKind.DgVoodoo => DgVoodooOptions.All,
        ComponentKind.Xidi => XidiOptions.All,
        ComponentKind.DxWnd => DxWndOptions.All,
        ComponentKind.DxWrapper => DxWrapperOptions.All,
        ComponentKind.Dxvk => DxvkOptions.All,
        ComponentKind.SpecialK => SpecialKOptions.All,
        ComponentKind.DDrawCompat => DDrawCompatOptions.All,
        _ => [],
    };

    /// <summary>reAL and OpenAL Soft have settings for all games, which a game's own add to. The wrappers know only the file beside the game.</summary>
    public static bool HasGlobal(ComponentKind kind) => kind is ComponentKind.Real or ComponentKind.OpenAlSoft;

    public static string PathOf(ComponentKind kind, AppPaths paths) => kind switch
    {
        ComponentKind.Real => paths.RealIni,
        ComponentKind.OpenAlSoft => paths.AlsoftIni,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The projects with settings.</summary>
    public static IReadOnlyList<ComponentKind> Kinds { get; } = [.. Enum.GetValues<ComponentKind>().Where(k => OptionsOf(k).Count > 0)];

    /// <summary>Whether this is the name of a settings file beside a game. No others are written or deleted.</summary>
    public static bool IsName(string name) => Kinds.Any(k => System.IO.Path.GetFileName(PathOf(k, "game.exe")).Equals(name, StringComparison.OrdinalIgnoreCase));

    public static string PathOf(ComponentKind kind, string exe) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exe)!, kind switch
    {
        ComponentKind.Real => "reAL.ini",
        ComponentKind.OpenAlSoft => "alsoft.ini",
        ComponentKind.DgVoodoo => "dgVoodoo.conf",
        ComponentKind.Xidi => "Xidi.ini",
        ComponentKind.DxWnd => "dxwnd.dxw",
        ComponentKind.DxWrapper => "dxwrapper.ini",
        ComponentKind.Dxvk => "dxvk.conf",
        // (it is named after the DLL)
        ComponentKind.SpecialK => "dxgi.ini",
        ComponentKind.DDrawCompat => "DDrawCompat.ini",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    });

    public static OptionFile Global(ComponentKind kind, AppPaths paths) => new(kind, PathOf(kind, paths));
    public static OptionFile ForGame(ComponentKind kind, string exe, string? template = null) => new(kind, PathOf(kind, exe), template);

    /// <summary>The value in the file, or null where it says nothing.</summary>
    public string? Get(Option o)
    {
        var v = _ini.Get(o.Section, o.Key, _headless);
        if (o.Mode is not null) return InMode().Match(v ?? "") is { Success: true } m ? m.Groups[2].Value : v is null or "" || v.Equals("off", StringComparison.OrdinalIgnoreCase) ? null : v;
        if (o.Bit != 0 && v is not null) v = (Number(v) & o.Bit) != 0 ? "true" : "false";
        if (o.With.Any(w => (Number(_ini.Get(o.Section, w.Key)) & w.Bit) == 0)) return null;
        // (it writes down every setting itself, a limit of 60 as "60.000000", and one that is off as 0 or less)
        if (Kind == ComponentKind.SpecialK && o.Type == OptionType.Number && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) v = Math.Max(d, o.Min).ToString("0.###", CultureInfo.InvariantCulture);
        // (to OpenAL Soft an empty value takes back what an earlier file says)
        if (v is "" && Kind == ComponentKind.OpenAlSoft) return o.Default;
        return Complete && v is not null && v.Equals(o.Default, StringComparison.OrdinalIgnoreCase) ? null : v;
    }

    public void Set(Option o, string? value)
    {
        if (value is not null && !_isUtf8 && IniFile.Ansi.GetString(IniFile.Ansi.GetBytes(value)) != value)
            throw new UserException(Texts.F("“{0}” contains characters that {1} cannot read.", value, ComponentStore.NameOf(Kind)));
        if (value?.Contains('#') == true && Kind == ComponentKind.OpenAlSoft)
            throw new UserException(Texts.F("{0}: OpenAL Soft cannot read a value with “#”, since a comment begins there.", Texts.T(o.Title)));
        if (o.Bit != 0)
        {
            SetBit(o.Section, o.Key, o.Bit, (value ?? o.Default) == "true");
            return;
        }
        if (o.Mode is { } mode)
        {
            // (another way to do it that somebody has chosen in the file stays)
            if (InMode().Match(_ini.Get(o.Section, o.Key, _headless) ?? "") is { Success: true } now) mode = now.Groups[1].Value;
            // (written as "60", also where "60.0" was entered)
            var number = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0;
            _ini.Set(o.Section, o.Key, number == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{mode}({number:0})"), _headless);
            return;
        }
        if (o.With.Count > 0)
        {
            var on = value is not null && value != o.Default;
            foreach (var (key, bit) in o.With) SetBit(o.Section, key, bit, on);
            _ini.Set(o.Section, o.Key, on ? value : "0");
            return;
        }
        _ini.Set(o.Section, o.Key, value ?? (Complete ? o.Default : null), _headless);
    }

    [GeneratedRegex(@"^(\w+)\s*\(\s*(\d+)\s*\)$")] private static partial Regex InMode();

    // (DxWnd writes these numbers with a sign)
    private static uint Number(string? v) => long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? unchecked((uint)n) : 0;

    private void SetBit(string section, string key, uint bit, bool on)
    {
        var n = Number(_ini.Get(section, key));
        _ini.Set(section, key, unchecked((int)(on ? n | bit : n & ~bit)).ToString(CultureInfo.InvariantCulture));
    }

    internal byte[] ToBytes() => _ini.ToBytes();

    public void Save() => Elevation.SaveIni(Path, _ini);
}
