using System.Text.Json;
using System.Text.Json.Serialization;

namespace WiReWrap.Core;

/// <summary>What a project offered when it was last asked.</summary>
public sealed record CheckedRelease(Release? Release, DateTimeOffset At);

/// <summary>Where the window was, in the pixels of the screen.</summary>
public sealed record WindowPlace(int Left, int Top, int Right, int Bottom, bool IsMaximized);

/// <summary>What the program itself remembers.</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, RespectNullableAnnotations = true };

    /// <summary>Null follows Windows.</summary>
    public string? Language { get; set; }
    public WindowPlace? Window { get; set; }
    /// <summary>Which games the list shows.</summary>
    public GameFilter Show { get; set; }
    /// <summary>The beta version whose warning the user has seen.</summary>
    public string? BetaSeen { get; set; }
    /// <summary>Whether the user has been offered an entry in the Start menu.</summary>
    public bool StartMenuOffered { get; set; }
    public bool CheckUpdatesOnStart { get; set; } = true;
    public List<string> ExtraFolders { get; set; } = [];
    public List<string> ManualGames { get; set; } = [];
    /// <summary>Titles of those among them that were found by a search before: their folders alone may not tell the game.</summary>
    public Dictionary<string, string> ManualTitles { get; set; } = [];
    /// <summary>Folder of a game to the program the user picked there.</summary>
    public Dictionary<string, string> ChosenExe { get; set => field = AnyCase(value); } = AnyCase<string>([]);

    /// <summary>Settings files of games in which EAX was turned on, with the values they had before.</summary>
    public Dictionary<string, Dictionary<string, string>> EaxBefore { get; set; } = [];

    /// <summary>The same for games with Unreal Engine 1 that were told to use another renderer.</summary>
    public Dictionary<string, Dictionary<string, string>> RendererBefore { get; set; } = [];

    /// <summary>Values that were changed in the settings files and registry keys of games. Replaced as a whole: a search on another thread reads it.</summary>
    public IReadOnlyList<AppliedFix> Fixes { get; set; } = [];

    /// <summary>Films of games that were set aside. The files themselves have the last word.</summary>
    public IReadOnlyList<SkippedVideo> SkippedVideos { get; set; } = [];

    /// <summary>Of the values, what the last change to a game took back, so that it can be undone.</summary>
    public IReadOnlyList<AppliedFix> TakenBack { get; set; } = [];

    /// <summary>What the user has written down for games, by the key of the title, or by the program file where the game is in no list.</summary>
    public Dictionary<string, OwnGame> Own { get; set; } = [];

    /// <summary>Program files of games, with what was set up before the last change.</summary>
    public Dictionary<string, Engines> Before { get; set => field = AnyCase(value); } = AnyCase<Engines>([]);

    /// <summary>Program files of games whose compatibility settings of Windows were changed here.</summary>
    public Dictionary<string, CompatibilityChange> Compatibility { get; set => field = AnyCase(value); } = AnyCase<CompatibilityChange>([]);

    /// <summary>Program files of games for which a remedy is being looked for.</summary>
    public Dictionary<string, Search> Searches { get; set => field = AnyCase(value); } = AnyCase<Search>([]);

    /// <summary>For paths, which may be written otherwise the next time.</summary>
    private static Dictionary<string, T> AnyCase<T>(Dictionary<string, T> from)
    {
        var to = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, value) in from) to[path] = value;
        return to;
    }

    /// <summary>Settings files beside games that WiReWrap has made. Those that were there already are not in here.</summary>
    public List<string> OwnFiles { get; set; } = [];

    /// <summary>The last answers of the projects, by name, so that they need not be asked at every start.</summary>
    public Dictionary<string, CheckedRelease> Checked { get; set; } = [];

    /// <summary>When a project last took no more questions. Nobody is asked unasked again on that day.</summary>
    public DateTimeOffset? LimitedAt { get; set; }

    /// <summary>Whether a project has not been asked today.</summary>
    public bool IsDue(string name, DateTime now) => !IsToday(LimitedAt, now) && !(Checked.TryGetValue(name, out var c) && IsToday(c.At, now));

    private static bool IsToday(DateTimeOffset? at, DateTime now) => at?.LocalDateTime.Date == now.Date;

    public void Remember(string name, Release? release) => Checked[name] = new CheckedRelease(release, DateTimeOffset.Now);

    public bool IsOwn(string file) => OwnFiles.Contains(file, StringComparer.OrdinalIgnoreCase);
    public void SetOwn(string file, bool own)
    {
        OwnFiles.RemoveAll(f => f.Equals(file, StringComparison.OrdinalIgnoreCase));
        if (own) OwnFiles.Add(file);
    }

    /// <summary>Where a damaged file was put, so that the next save does not write over it.</summary>
    [JsonIgnore] public string? SetAside { get; private set; }
    /// <summary>The file is there but could not be read. Nothing is saved then: it would replace what is in it.</summary>
    [JsonIgnore] public bool IsUnreadable { get; private set; }

    public static AppSettings Load(AppPaths paths)
    {
        try
        {
            if (!File.Exists(paths.StateFile)) return new();
            try { return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(paths.StateFile), Json) ?? throw new JsonException(); }
            catch (JsonException e)
            {
                ErrorLog.Note(e, "Reading the settings");
                var aside = Path.Combine(paths.DataDir, "settings-damaged.json");
                File.Move(paths.StateFile, aside, true);
                return new() { SetAside = aside };
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Note(e, "Reading the settings");
            return new() { IsUnreadable = true };
        }
    }

    public void Save(AppPaths paths) => Write(paths, ToJson());

    /// <summary>What <see cref="Write"/> puts into the file, so that this can be done on another thread.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    public void Write(AppPaths paths, string json)
    {
        if (IsUnreadable) return;
        Directory.CreateDirectory(paths.DataDir);
        Installer.WriteWhole(paths.StateFile, json);
    }
}
