using System.Text.Json;

namespace WiReWrap.Core;

/// <summary>What a project offered when it was last asked.</summary>
public sealed record CheckedRelease(Release Release, DateTimeOffset At);

/// <summary>What the program itself remembers.</summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Null follows Windows.</summary>
    public string? Language { get; set; }
    public bool CheckUpdatesOnStart { get; set; } = true;
    public List<string> ExtraFolders { get; set; } = [];
    public List<string> ManualGames { get; set; } = [];
    /// <summary>Folder of a game to the program the user picked there.</summary>
    public Dictionary<string, string> ChosenExe { get; set; } = [];

    /// <summary>Settings files of games in which EAX was turned on, with the values they had before.</summary>
    public Dictionary<string, Dictionary<string, string>> EaxBefore { get; set; } = [];

    /// <summary>Program files of games, with what was set up before the last change.</summary>
    public Dictionary<string, Engines> Before { get; set; } = [];

    /// <summary>Settings files beside games that WiReWrap has made. Those that were there already are not in here.</summary>
    public List<string> OwnFiles { get; set; } = [];

    /// <summary>The last answers of the projects, by name, so that they need not be asked at every start.</summary>
    public Dictionary<string, CheckedRelease> Checked { get; set; } = [];

    /// <summary>Whether a project has not been asked today.</summary>
    public bool IsDue(string name, DateTime now) => !Checked.TryGetValue(name, out var c) || c.At.LocalDateTime.Date != now.Date;

    public void Remember(string name, Release release) => Checked[name] = new CheckedRelease(release, DateTimeOffset.Now);

    public bool IsOwn(string file) => OwnFiles.Contains(file, StringComparer.OrdinalIgnoreCase);
    public void SetOwn(string file, bool own)
    {
        OwnFiles.RemoveAll(f => f.Equals(file, StringComparison.OrdinalIgnoreCase));
        if (own) OwnFiles.Add(file);
    }

    public static AppSettings Load(AppPaths paths)
    {
        try
        {
            if (File.Exists(paths.StateFile)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(paths.StateFile)) ?? new();
        }
        catch (Exception e) when (e is JsonException or IOException) { }
        return new();
    }

    public void Save(AppPaths paths)
    {
        Directory.CreateDirectory(paths.DataDir);
        File.WriteAllText(paths.StateFile, JsonSerializer.Serialize(this, Json));
    }
}
