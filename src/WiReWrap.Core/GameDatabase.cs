using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

public sealed record GameInfo
{
    public required string Name { get; init; }
    public int[] Eax { get; init; } = [];
    /// <summary>"openal", "dsound" or null where the lists do not say.</summary>
    public string? Api { get; init; }
    public string Note { get; init; } = "";
    /// <summary>A later game, for 64-bit Windows only, has the same name.</summary>
    public bool X86 { get; init; }
    /// <summary>The version sold by GOG cannot use EAX. The one on disc can.</summary>
    public bool GogWithoutEax { get; init; }
    public string[] Aliases { get; init; } = [];
}

/// <summary>The games of the two wiki lists, found again under the titles stores and folders give them.</summary>
public sealed partial class GameDatabase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Dictionary<string, GameInfo> _byKey = [];

    public IReadOnlyList<GameInfo> Games { get; }

    public GameDatabase(IReadOnlyList<GameInfo> games)
    {
        Games = games;
        foreach (var g in games)
            _byKey.TryAdd(Key(g.Name), g);
        foreach (var g in games)
            foreach (var a in g.Aliases)
                _byKey.TryAdd(Key(a), g);
    }

    public static GameDatabase LoadEmbedded()
    {
        using var s = typeof(GameDatabase).Assembly.GetManifestResourceStream("games.json")!;
        return new GameDatabase(JsonSerializer.Deserialize<List<GameInfo>>(s, Json)!);
    }

    /// <summary>
    /// Finds a game by title. Only additions that name the same game ("GOTY Edition", "Gold", a year) are looked
    /// past; "Remake", "Remastered", "Definitive" or another number make it another game.
    /// </summary>
    /// <param name="exact">Looks past nothing.</param>
    public GameInfo? Match(string? title, bool exact = false)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        var words = Words(title);
        if (words.Count == 0) return null;
        if (_byKey.TryGetValue(string.Concat(words), out var g)) return g;
        while (!exact && words.Count > 1 && (Harmless.Contains(words[^1]) || YearWord().IsMatch(words[^1])))
        {
            words.RemoveAt(words.Count - 1);
            if (_byKey.TryGetValue(string.Concat(words), out g)) return g;
        }
        return null;
    }

    /// <summary>Whether the title ends with a year, which may tell it from another game: Unreal Tournament 2004.</summary>
    public static bool HasYear(string title) => Words(title) is [.., var last] && YearWord().IsMatch(last);

    /// <summary>What a title is known by, however it is written. One of signs only stands for itself.</summary>
    public static string Key(string title) => string.Concat(Words(title)) is { Length: > 0 } key ? key : title;

    private static readonly HashSet<string> Harmless =
    [
        "edition", "goty", "game", "year", "gold", "complete", "platinum", "deluxe", "classic", "directors", "cut",
        "collection", "digital", "special", "anthology", "demo", "steam", "gog", "com", "windows", "pc", "english", "german",
        "deutsch", "multiplayer", "singleplayer",
    ];

    private static readonly Dictionary<string, string> Roman = new()
    {
        ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5", ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9",
    };

    private static List<string> Words(string title)
    {
        var sb = new StringBuilder();
        // (a name may hold half of a sign, which cannot be taken apart)
        if (title.Any(char.IsSurrogate)) title = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(title));
        foreach (var c in Initials().Replace(Parens().Replace(title, " "), m => m.Value.Replace(".", "")).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is '\'' or '’' or '™' or '®' or '©') continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : c is '²' ? '2' : ' ');
        }
        return [.. sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not ("the" or "and" or "of" or "a"))
            .Select(w => Roman.GetValueOrDefault(w, w))];
    }

    [GeneratedRegex(@"\(.*?\)")]
    private static partial Regex Parens();
    /// <summary>F.E.A.R. is one word, and its A no article.</summary>
    [GeneratedRegex(@"(?<![\p{L}\p{N}])(\p{L}\.){2,}")]
    private static partial Regex Initials();
    [GeneratedRegex(@"^(19|20)\d\d$")]
    private static partial Regex YearWord();
}
