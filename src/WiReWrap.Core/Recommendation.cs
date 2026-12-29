using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WiReWrap.Core;

public sealed record RecommendedSetting(ComponentKind Kind, Option Option, string Value);

/// <summary>
/// What to set up for a game, from the program's own list or from a file somebody has passed on. Such a file can name
/// only what this program offers anyway: no files, addresses or commands, and none but the listed values.
/// </summary>
public sealed record Recommendation(string Name, Engines Engines, IReadOnlyList<RecommendedSetting> Settings, string Why, string Source, string Tested)
{
    private const int MaxBytes = 64 * 1024;

    private sealed record Entry
    {
        public required string Name { get; init; }
        /// <summary>Other titles of the game.</summary>
        public string[]? Titles { get; init; }
        /// <summary>Names of <see cref="Core.Engines"/>. "DgVoodoo" stands for the parts that the game itself knows.</summary>
        public string[]? Install { get; init; }
        /// <summary>By project: "section/key" or, for a single bit of a number, "section/key:bit".</summary>
        public Dictionary<string, Dictionary<string, string>>? Options { get; init; }
        public string? Why { get; init; }
        public string? Source { get; init; }
        /// <summary>When and with which versions. Empty where nobody has tried it for this project.</summary>
        public string? Tested { get; init; }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // ---------------------------------------------------------------- the program's own list

    private static readonly Lazy<(GameDatabase Titles, Dictionary<string, Recommendation> ByName)> Embedded = new(() =>
    {
        using var s = typeof(Recommendation).Assembly.GetManifestResourceStream("recommendations.json")!;
        var entries = JsonSerializer.Deserialize<List<Entry>>(s, Json)!;
        return (new GameDatabase([.. entries.Select(e => new GameInfo { Name = e.Name, Aliases = e.Titles ?? [] })]), entries.ToDictionary(e => e.Name, From));
    });

    public static IReadOnlyCollection<Recommendation> All => Embedded.Value.ByName.Values;

    public static Recommendation? For(string title, GameInfo? info)
    {
        var (titles, byName) = Embedded.Value;
        return (titles.Match(title) ?? titles.Match(info?.Name)) is { } g ? byName[g.Name] : null;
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
            return From(e) with { Name = Short(e.Name), Why = Short(e.Why), Tested = Short(e.Tested), Source = "" };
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
                var option = OptionFile.OptionsOf(kind).FirstOrDefault(o => CanPassOn(o) && IdOf(o) == key) ?? throw Unknown($"{project} {key}");
                settings.Add(new(kind, option, IsValid(option, value) ? value : throw Unknown($"{project} {key} = {value}")));
            }
        }
        return new(e.Name, engines, settings, e.Why ?? "", e.Source ?? "", e.Tested ?? "");
    }

    /// <summary>What is set up for a game and what its settings files say, to pass on. Sound settings stay out: they belong to the listener's equipment.</summary>
    public static Recommendation Of(string title, string exe, Engines engines, string tested) =>
        new(title, engines, [.. from kind in OptionFile.Kinds
                                where (engines & EnginesOf(kind)) != 0
                                let file = OptionFile.ForGame(kind, exe)
                                from o in OptionFile.OptionsOf(kind)
                                where CanPassOn(o)
                                let v = file.Get(o)
                                where v is not null && v != o.Default && IsValid(o, v)
                                select new RecommendedSetting(kind, o, v)], "", "", tested);

    public byte[] ToBytes() => JsonSerializer.SerializeToUtf8Bytes(new Entry
    {
        Name = Name,
        Install = [.. Names.Where(n => n.Value != Engines.DgVoodoo && Engines.HasFlag(n.Value)).Select(n => n.Key)],
        Options = Settings.Count == 0 ? null : Settings.GroupBy(s => s.Kind).ToDictionary(g => g.Key.ToString(), g => g.ToDictionary(s => IdOf(s.Option), s => s.Value)),
        Tested = Tested,
    }, Json);

    private static readonly Dictionary<string, Engines> Names =
        Enum.GetValues<Engines>().Where(e => e == Engines.DgVoodoo || uint.IsPow2((uint)e)).ToDictionary(e => e.ToString());

    private static readonly HashSet<string> Projects = [.. OptionFile.Kinds.Where(k => EnginesOf(k) != 0).Select(k => k.ToString())];

    private static Engines EnginesOf(ComponentKind kind) => kind switch
    {
        ComponentKind.DgVoodoo => Engines.DgVoodoo,
        ComponentKind.Xidi => Engines.Xidi,
        ComponentKind.DxWnd => Engines.DxWnd,
        ComponentKind.DxWrapper => Engines.DxWrapper,
        _ => Engines.None,
    };

    // (whether mods are loaded depends on the folder, see Wrappers.Settings)
    private static bool CanPassOn(Option o) => o.Type is OptionType.Bool or OptionType.Choice or OptionType.Number && o != DxWrapperOptions.Mods;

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
            where !now.Equals(s.Value, StringComparison.OrdinalIgnoreCase)
            select (s, now)];

    /// <summary>Whether the game is set up this way.</summary>
    public bool IsFollowed(string exe, GameAnalysis a, Engines installed)
    {
        var e = EnginesFor(a, installed);
        return e != Engines.None && (installed & e) == e
            && SettingsFor(e).All(s => File.Exists(OptionFile.PathOf(s.Kind, exe))) && Differences(exe, SettingsFor(e)).Count == 0;
    }
}
