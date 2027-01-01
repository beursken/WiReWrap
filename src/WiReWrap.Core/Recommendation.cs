using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WiReWrap.Core;

public sealed record RecommendedSetting(ComponentKind Kind, Option Option, string Value);

/// <summary>
/// What to set up for a game, from the program's own list or from a file somebody has passed on. Such a file can name
/// only what this program offers anyway: no addresses or commands, of files and registry keys only what games keep there
/// themselves, and none but the listed values for the wrappers.
/// </summary>
public sealed record Recommendation(string Name, Engines Engines, IReadOnlyList<RecommendedSetting> Settings, IReadOnlyList<GameFix> Fixes, string Why, string Source, string Tested)
{
    private const int MaxBytes = 64 * 1024;

    /// <summary>Concluded from the game's files, not from what somebody has reported.</summary>
    public bool IsSupposed { get; init; }
    /// <summary>Only of use if the game has trouble.</summary>
    public bool IsForTrouble { get; init; }
    /// <summary>What goes for more than two speakers instead: EAX without A3D, whose strength is headphones and two speakers.</summary>
    public Recommendation? InSurround { get; init; }

    private sealed record Entry
    {
        public required string Name { get; init; }
        /// <summary>Other titles of the game.</summary>
        public string[]? Titles { get; init; }
        /// <summary>Names of <see cref="Core.Engines"/>. "DgVoodoo" stands for the parts that the game itself knows.</summary>
        public string[]? Install { get; init; }
        /// <summary>By project: "section/key" or, for a single bit of a number, "section/key:bit".</summary>
        public Dictionary<string, Dictionary<string, string>>? Options { get; init; }
        /// <summary>Values in the game's own settings files and registry keys.</summary>
        public GameFix[]? Fixes { get; init; }
        public string? Why { get; init; }
        /// <summary>The reason to leave out A3D with more than two speakers.</summary>
        public string? Surround { get; init; }
        public string? Source { get; init; }
        /// <summary>When and with which versions. Empty where nobody has tried it for this project.</summary>
        public string? Tested { get; init; }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        RespectNullableAnnotations = true, Converters = { new JsonStringEnumConverter(null, false) },
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // ---------------------------------------------------------------- the program's own list

    private sealed record List(EaxRule[] Eax, Entry[] Games);

    private static readonly Lazy<(EaxRule[] Eax, GameDatabase Titles, Dictionary<string, Recommendation> ByName)> Embedded = new(() =>
    {
        using var s = typeof(Recommendation).Assembly.GetManifestResourceStream("recommendations.json")!;
        var list = JsonSerializer.Deserialize<List>(s, Json)!;
        return (list.Eax, new GameDatabase([.. list.Games.Select(e => new GameInfo { Name = e.Name, Aliases = e.Titles ?? [] })]), list.Games.ToDictionary(e => e.Name, From));
    });

    public static IReadOnlyList<EaxRule> EaxRules => Embedded.Value.Eax;

    public static IReadOnlyCollection<Recommendation> All => Embedded.Value.ByName.Values;

    public static Recommendation? For(string title, GameInfo? info)
    {
        var (_, titles, byName) = Embedded.Value;
        // (the list of games knows better than a title without its year)
        return (info is not null && GameDatabase.HasYear(info.Name) ? titles.Match(info.Name, exact: true) : titles.Match(title) ?? titles.Match(info?.Name)) is { } g ? byName[g.Name] : null;
    }

    private static Recommendation Guess(Engines engines, string why, bool isForTrouble = false) => new("", engines, [], [], why, "", "") { IsSupposed = true, IsForTrouble = isForTrouble };

    private static readonly Recommendation
        Live = Guess(Engines.XLiveLessNess, Texts.Mark("The game needs Games for Windows LIVE (xlive.dll), which is missing on this PC. Without it, the game does not start.")) with { Source = "https://gitlab.com/GlitchyScripts/xlivelessness" },
        Glide = Guess(Engines.DgGlide, Texts.Mark("The game seems to draw only with Glide, which was made for graphics cards by 3dfx. Any other card needs a wrapper for it.")),
        Direct3D8 = Guess(Engines.DgDirect3D8, Texts.Mark("The game draws with Direct3D 8. If it does not start, stutters or draws wrongly, dgVoodoo 2 often helps. If it runs well, leave it as it is."), true),
        DirectDraw = Guess(Engines.DgDirectDraw, Texts.Mark("The game draws with DirectDraw or Direct3D 1 to 7. If it does not start, is slow or shows wrong colours, dgVoodoo 2 often helps. If it runs well, leave it as it is."), true);

    /// <summary>For a game in no list, what its files suggest.</summary>
    /// <param name="hasOther">Another wrapper for the graphics is there already.</param>
    private static Recommendation? Suppose(GameAnalysis a, bool hasOther) => a switch
    {
        { LacksLive: true } => Live,
        not { Bits: Bits.X86, Emulator: null, Newer: 0, OpenGl: false, DrawsOtherwise: false } => null,
        _ when hasOther => null,
        _ => (a.Graphics & Engines.DgVoodoo) switch
        {
            Engines.DgGlide => Glide,
            // (a game that knows several mostly draws with the newest, and Direct3D 9 still works well)
            var g when g.HasFlag(Engines.DgDirect3D9) => null,
            var g when g.HasFlag(Engines.DgDirect3D8) => Direct3D8,
            var g when g.HasFlag(Engines.DgDirectDraw) => DirectDraw,
            _ => null,
        },
    };

    public static Recommendation? For(string title, GameInfo? info, GameAnalysis a, InstallState state)
    {
        if (For(title, info) is { } known) return known;
        string[] files = ["ddraw.dll", "d3d8.dll", "d3d9.dll", "dxgi.dll", "opengl32.dll", "dxwnd.dll", "dxwrapper.dll", "glide.dll", "glide2x.dll", "glide3x.dll"];
        var foreign = state.ForeignWrappers.Split('|').Intersect(files, StringComparer.OrdinalIgnoreCase).Any();
        return Suppose(a, foreign || (state.Engines & Wrappers.Drawing & ~Engines.DgVoodoo) != 0);
    }

    // ---------------------------------------------------------------- as a file

    public static Recommendation Load(string file)
    {
        if (new FileInfo(file).Length > MaxBytes) throw NotOne();
        return Parse(File.ReadAllBytes(file));
    }

    internal static Recommendation Parse(byte[] data)
    {
        try
        {
            var e = JsonSerializer.Deserialize<Entry>(data.AsSpan().StartsWith("\uFEFF"u8) ? data.AsSpan(3) : data, Json) ?? throw NotOne();
            // (a link in it would be a stranger's)
            return From(e) with { Name = Short(e.Name), Why = Short(e.Why), InSurround = null, Tested = Short(e.Tested), Source = "" };
        }
        catch (JsonException x) { throw NotOne(x); }
    }

    private static UserException NotOne(Exception? inner = null) => new(Texts.T("This file is not a configuration saved by WiReWrap."), inner!);
    private static UserException Unknown(string what) => new(Texts.F("This configuration contains something that WiReWrap does not know: {0}", Short(what)));

    private static string Short(string? s)
    {
        s = string.Concat((s ?? "").Select(c => char.IsControl(c) ? ' ' : c)).Trim();
        return s.Length <= 300 ? s : s[..300] + " …";
    }

    private static Recommendation From(Entry e)
    {
        var engines = Engines.None;
        foreach (var name in e.Install ?? [])
            engines |= Names.TryGetValue(name ?? "", out var one) ? one : throw Unknown(name ?? "");
        var settings = new List<RecommendedSetting>();
        foreach (var (project, options) in e.Options ?? [])
        {
            if (!Projects.Contains(project)) throw Unknown(project);
            var kind = Enum.Parse<ComponentKind>(project);
            foreach (var (key, value) in options ?? [])
            {
                var option = OptionFile.OptionsOf(kind).FirstOrDefault(o => CanPassOn(kind, o) && IdOf(o) == key) ?? throw Unknown($"{project} {key}");
                settings.Add(new(kind, option, IsValid(option, value) ? value : throw Unknown($"{project} {key} = {value}")));
            }
        }
        foreach (var fix in e.Fixes ?? [])
            // (a part that is left out is null here, whatever the type says)
            if (fix is not { Place: not null, Key: not null, Value: not null, CanPassOn: true }) throw Unknown($"{fix?.Place} {fix?.Key} = {fix?.Value}");
        var r = new Recommendation(e.Name, engines, settings, [.. (e.Fixes ?? []).Select(f => f with { Why = f.Why.Length == 0 ? "" : Short(f.Why) })], e.Why ?? "", e.Source ?? "", e.Tested ?? "");
        return e.Surround is null ? r : r with
        {
            InSurround = r with { Engines = engines & ~Engines.RealWinmm, Settings = [.. settings.Select(s => s is { Kind: ComponentKind.Real, Option.Key: "a3d" } ? s with { Value = "false" } : s)], Why = e.Surround },
        };
    }

    /// <summary>What is set up for a game and what its settings files say, to pass on. Settings for speakers and the like stay out: they belong to the listener's equipment.</summary>
    public static Recommendation Of(string title, string exe, Engines engines, IEnumerable<GameFix> fixes, string note, string tested) =>
        new(title, engines, [.. from kind in OptionFile.Kinds
                                where (engines & EnginesOf(kind)) != 0
                                let file = OptionFile.ForGame(kind, exe)
                                from o in OptionFile.OptionsOf(kind)
                                where CanPassOn(kind, o)
                                let read = file.Get(o)
                                let v = read is not null && o.Type == OptionType.Bool ? Option.IsTrue(read) ? "true" : "false" : read
                                where v is not null && v != o.Default && IsValid(o, v)
                                select new RecommendedSetting(kind, o, v)], [.. fixes.Where(f => f.CanPassOn)], note, "", tested);

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(new Entry
    {
        Name = Name,
        Install = [.. Names.Where(n => n.Value != Engines.DgVoodoo && Engines.HasFlag(n.Value)).Select(n => n.Key)],
        Options = Settings.Count == 0 ? null : Settings.GroupBy(s => s.Kind).ToDictionary(g => g.Key.ToString(), g => g.ToDictionary(s => IdOf(s.Option), s => s.Value)),
        Fixes = Fixes.Count == 0 ? null : [.. Fixes],
        Why = Why.Length == 0 ? null : Why,
        Tested = Tested,
    }, Json);

    private static readonly Dictionary<string, Engines> Names =
        Enum.GetValues<Engines>().Where(e => e == Engines.DgVoodoo || uint.IsPow2((uint)e)).ToDictionary(e => e.ToString());

    private static readonly HashSet<string> Projects = [.. OptionFile.Kinds.Where(k => EnginesOf(k) != 0).Select(k => k.ToString())];

    // (the settings of OpenAL Soft belong to the listener's equipment)
    private static Engines EnginesOf(ComponentKind kind) => kind == ComponentKind.OpenAlSoft ? Engines.None : Wrappers.EnginesOf(kind);

    /// <summary>What reAL has for single games. The rest belongs to the listener's equipment.</summary>
    private static readonly HashSet<string> RealForGames = ["redm", "a3d", "resampler", "midi", "waveout", "disabledirectmusic"];

    // (whether mods are loaded depends on the folder, see Wrappers.Settings)
    private static bool CanPassOn(ComponentKind kind, Option o) => kind == ComponentKind.Real ? RealForGames.Contains(o.Key) : o.Type is OptionType.Bool or OptionType.Choice or OptionType.Number && o != DxWrapperOptions.Mods;

    private static string IdOf(Option o) => $"{o.Section}/{o.Key}" + (o.Bit == 0 ? "" : $":{o.Bit:x}");

    private static bool IsValid(Option o, string? value) => value is not null && o.Type switch
    {
        OptionType.Bool => value is "true" or "false",
        OptionType.Choice => o.Choices.Any(c => c.Value == value),
        _ => o.Validate(value) is null,
    };

    // ---------------------------------------------------------------- for one game

    public bool IsFor(string title) => GameDatabase.Key(title) == GameDatabase.Key(Name);

    /// <summary>The part that this program file can use and does not have of its own.</summary>
    public Engines EnginesFor(GameAnalysis a, Engines installed)
    {
        var e = Engines;
        if ((e & Engines.DgVoodoo) == Engines.DgVoodoo) e = e & ~Engines.DgVoodoo | Wrappers.DgVoodooFor(a);
        e &= Wrappers.Possible(a.Bits) | a.Bits switch { Bits.X86 => Engines.Sound, Bits.X64 => Engines.OpenAlSoft, _ => Engines.None };
        if (e.HasFlag(Engines.Real)) e &= ~Engines.Dsoal;
        // (a file that somebody has passed on may come from another version of the game)
        if (a.UnrealPackage is null) e &= ~Engines.ForUnreal;
        if (UnrealEngine.OpenGlDrvFor(a.UnrealPackage) is null) e &= ~Engines.UnrealOpenGlDrv;
        if (!a.IsDiabloII) e &= ~Engines.ForDiablo;
        if (!a.IsGothic) e &= ~Engines.ForGothic;
        var own = (a.LargeAddress ? Engines.LargeAddress : 0) | (a.OneCore ? Engines.OneCore : 0);
        return e & ~(own & ~installed);
    }

    /// <summary>The choice with the recommended engines in it. The sound stays as it is where nothing is said about it.</summary>
    public static Engines Merge(Engines choice, Engines recommended)
    {
        if ((recommended & Engines.Sound) != 0) choice = choice & ~Engines.Sound | recommended & Engines.Sound;
        foreach (var e in Names.Values.Where(e => e != Engines.DgVoodoo && (e & Engines.Sound) == 0 && recommended.HasFlag(e)))
            choice = Wrappers.Adjust(choice | e, e);
        return choice;
    }

    /// <summary>The settings that go with what is to be set up.</summary>
    public IReadOnlyList<RecommendedSetting> SettingsFor(Engines engines) => [.. Settings.Where(s => (engines & EnginesOf(s.Kind)) != 0)];

    /// <summary>Settings that the files beside the game have otherwise, with what stands there now. Files that are not there yet do not count.</summary>
    public static IReadOnlyList<(RecommendedSetting Setting, string Now)> Differences(string exe, IEnumerable<RecommendedSetting> settings) =>
        [.. from g in settings.GroupBy(s => s.Kind)
            where File.Exists(OptionFile.PathOf(g.Key, exe))
            let file = OptionFile.ForGame(g.Key, exe)
            from s in g
            let now = file.Get(s.Option) ?? s.Option.Default
            where !s.Option.Same(now, s.Value)
            select (s, now)];

    /// <summary>Whether the game is set up this way.</summary>
    public bool IsFollowed(string exe, GameAnalysis a, Engines installed)
    {
        var e = EnginesFor(a, installed);
        return e != Engines.None && (installed & e) == e
            && SettingsFor(e).All(s => File.Exists(OptionFile.PathOf(s.Kind, exe))) && Differences(exe, SettingsFor(e)).Count == 0;
    }
}
