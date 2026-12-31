using static System.Environment;

namespace WiReWrap.Core;

/// <summary>What the project says about a game with XLiveLessNess.</summary>
public enum LiveState { Unlisted, Works, LosesProgress }

/// <summary>
/// Games for Windows LIVE could encrypt the saves of a game. XLiveLessNess cannot read those, and the service cannot
/// read what is saved with XLiveLessNess, so the saves are copied before one takes the place of the other.
/// </summary>
public static class LiveGames
{
    /// <param name="Root">Null for the folder of the game.</param>
    private sealed record Place(SpecialFolder? Root, string Folder);

    private sealed record Game(string Title, LiveState State, params Place[] Saves)
    {
        public string Key { get; } = GameDatabase.Key(Title);
    }

    private const SpecialFolder Documents = SpecialFolder.MyDocuments, Local = SpecialFolder.LocalApplicationData, Home = SpecialFolder.UserProfile;

    // (the states are those of the project's list for version 1.6.2.1, the places mostly after PCGamingWiki)
    private static readonly Game[] All =
    [
        new("Grand Theft Auto IV", LiveState.Works, new Place(Local, @"Rockstar Games\GTA IV\savegames")),
        new("GTA IV", LiveState.Works, new Place(Local, @"Rockstar Games\GTA IV\savegames")),
        new("GTAIV", LiveState.Works, new Place(Local, @"Rockstar Games\GTA IV\savegames")),
        new("Episodes from Liberty City", LiveState.Unlisted, new Place(Local, @"Rockstar Games\GTA IV\savegames")),
        new("Fable III", LiveState.Works, new Place(Home, @"Saved Games\Lionhead Studios\Fable 3")),
        new("DiRT 2", LiveState.Works, new Place(Documents, @"My Games\DiRT2\savegame")),
        new("DiRT 3", LiveState.Works, new Place(Documents, @"My Games\DiRT3\savegame")),
        new("Halo 2", LiveState.Works, new Place(Local, @"Microsoft\Halo 2\Saved Games"), new Place(Home, @"Saved Games\Halo 2")),
        new("Crash Time 4", LiveState.Works, new Place(SpecialFolder.CommonApplicationData, @"Synetic\SavedGame")),
        new("Tron Evolution", LiveState.Works, new Place(Documents, @"Disney Interactive Studios\Tron Evolution\SaveData")),
        new("Juiced 2", LiveState.Works, new Place(Documents, @"My Games\Juiced2_HIN"), new Place(SpecialFolder.ApplicationData, @"THQ\Juiced2\Save")),
        new("Hour of Victory", LiveState.Works),
        new("Section 8 Prejudice", LiveState.Works),
        new("Stormrise", LiveState.Works),
        new("Gears of War", LiveState.LosesProgress, new Place(Documents, @"My Games\Gears of War for Windows\WarGame\SaveData"), new Place(null, @"WarGame\Checkpoints")),
        new("FUEL", LiveState.Works, new Place(Documents, @"My Games\FUEL")),
        new("Kane & Lynch", LiveState.Works, new Place(Local, "kaneandlynch")),
        new("Lost Planet 2", LiveState.Works, new Place(Documents, @"capcom\LOST PLANET 2")),
        new("Lost Planet", LiveState.Unlisted, new Place(Local, @"capcom\lostplanet")),
        new("Battlestations Pacific", LiveState.Works, new Place(Documents, @"Battlestations-Pacific\save")),
        new("Operation Raccoon City", LiveState.Works, new Place(Documents, @"CAPCOM\RERC")),
        new("Universe at War", LiveState.Works, new Place(Documents, @"Sega\UAWEA")),
        new("Red River", LiveState.Works),
        new("Dragon Rising", LiveState.Unlisted, new Place(Documents, @"My Games\OFDR\Profiles")),
        new("Fallout 3", LiveState.Unlisted, new Place(Documents, @"My Games\Fallout3\Saves")),
        new("BioShock 2", LiveState.Unlisted, new Place(Documents, @"Bioshock2\SaveGames")),
        new("Resident Evil 5", LiveState.Unlisted, new Place(Documents, @"capcom\RESIDENT EVIL 5")),
        new("Batman Arkham Asylum", LiveState.Unlisted, new Place(Documents, @"Eidos\Batman Arkham Asylum\SaveData"), new Place(Documents, @"Square Enix\Batman Arkham Asylum GOTY\SaveData")),
        new("Batman Arkham City", LiveState.Unlisted, new Place(Documents, @"WB Games\Batman Arkham City GOTY\SaveData")),
        new("Red Faction Guerrilla", LiveState.Unlisted, new Place(Documents, @"My Games\Red Faction Guerrilla\Saves")),
        new("Bulletstorm", LiveState.Unlisted, new Place(Documents, @"My Games\BulletStorm\StormGame\SaveData")),
        new("Viva Pinata", LiveState.Unlisted, new Place(Local, @"Saved Games\Microsoft Games\Viva Pinata\Saves")),
        new("FlatOut Ultimate Carnage", LiveState.Unlisted, new Place(Local, @"FlatOut Ultimate Carnage\Savegame")),
        new("Dead Rising 2", LiveState.Unlisted, new Place(Documents, @"My Games\Dead Rising 2\saves")),
        new("Dark Souls", LiveState.Unlisted, new Place(Documents, @"NBGI\DarkSouls")),
        new("Virtua Tennis 4", LiveState.Unlisted, new Place(Documents, @"Virtua Tennis 4\Saved Games")),
        new("F1 2010", LiveState.Unlisted, new Place(Documents, @"My Games\FormulaOne\savegame")),
        new("Dawn of War II", LiveState.Unlisted, new Place(Documents, @"My Games\Dawn of War 2\Saved Games")),
    ];

    /// <summary>The service's own folder, with the profiles. What was bought lies there too, but is big and can be fetched again.</summary>
    private const string Service = @"Microsoft\XLive", Bought = "DLC";

    // (a title may have more around it: "Colin McRae: DiRT 2"; the longest name in it is the right one. A number behind it makes it another game: "Dark Souls III")
    private static Game? Find(string title) => GameDatabase.Key(title) is var key ? All.Where(g => key.IndexOf(g.Key, StringComparison.Ordinal) is >= 0 and var at && (at + g.Key.Length == key.Length || !char.IsDigit(key[at + g.Key.Length]))).MaxBy(g => g.Key.Length) : null;

    /// <summary>Whether a 32-bit game in this folder finds the service.</summary>
    internal static bool HasService(string folder)
    {
        const string file = "xlive.dll";
        return File.Exists(Path.Combine(GetFolderPath(SpecialFolder.SystemX86), file))
            || Path.Combine(folder, file) is var own && File.Exists(own) && System.Diagnostics.FileVersionInfo.GetVersionInfo(own).ProductName != "XLiveLessNess";
    }

    public static LiveState StateOf(string title) => Find(title)?.State ?? LiveState.Unlisted;

    /// <summary>The folders with saves of this game that are there. Empty where their place is not known.</summary>
    public static IReadOnlyList<string> SavesOf(string title, string gameDir, AppPaths paths) =>
        [.. (Find(title)?.Saves ?? []).Select(p => Path.Combine(p.Root is { } root ? paths.Known(root) : gameDir, p.Folder)).Where(Directory.Exists)];

    /// <summary>Where the copies for this game lie, one folder for each time.</summary>
    public static string BackupsOf(string title, AppPaths paths) =>
        Path.Combine(paths.SavesDir, string.Concat(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim(' ', '.') is { Length: > 0 } name ? name : "_");

    /// <summary>Copies the saves and the service's profiles. What cannot be copied keeps the game from being changed.</summary>
    /// <returns>The new folder, or null if there is nothing to copy.</returns>
    public static string? Backup(string title, string gameDir, AppPaths paths, CancellationToken stop = default)
    {
        var local = paths.Known(Local);
        var from = SavesOf(title, gameDir, paths).Append(Path.Combine(local, Service)).Where(d => Directory.Exists(d) && FilesIn(d).Any()).ToList();
        if (from.Count == 0) return null;
        var target = Path.Combine(BackupsOf(title, paths), DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture));
        var temp = target + ".new";
        try
        {
            foreach (var dir in from)
            {
                // (C:\Users\… becomes C\Users\…, which says where each belongs)
                var place = Path.Combine(temp, dir.Replace(":", "").TrimStart('\\'));
                foreach (var file in FilesIn(dir))
                {
                    stop.ThrowIfCancellationRequested();
                    var to = Path.Combine(place, Path.GetRelativePath(dir, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    File.Copy(file, to);
                }
            }
            Patience.Try(() => Directory.Move(temp, target));
            return target;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new UserException(Texts.F("The saves of {0} could not be backed up, so nothing was changed: {1}", title, e.Message), e);
        }
        finally { if (Directory.Exists(temp)) ErrorLog.TryDelete(temp); }
    }

    private static IEnumerable<string> FilesIn(string dir)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint };
        var bought = Path.Combine(dir, Bought) + Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(dir, "*", options).Where(f => !dir.EndsWith(Service, StringComparison.OrdinalIgnoreCase) || !f.StartsWith(bought, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Where XLiveLessNess looks for the settings of a player that nobody has set, in its folder for all games.</summary>
    internal const string Defaults = @"XLiveLessNess\profile\defaults";

    /// <summary>Puts the package's own values there, as games may ask for them. What is there stays.</summary>
    public static void PutDefaults(ComponentStore store, AppPaths paths)
    {
        var to = Directory.CreateDirectory(Path.Combine(paths.Known(Local), Defaults)).FullName;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(store.Need(ComponentKind.XLiveLessNess), Defaults)))
            if (Path.Combine(to, Path.GetFileName(file)) is var own && !File.Exists(own)) File.Copy(file, own);
    }
}
