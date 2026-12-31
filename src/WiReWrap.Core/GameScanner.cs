using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WiReWrap.Core;

/// <summary>A game found on this computer. <see cref="Info"/> is null for one the user added that is in no list.</summary>
public sealed record FoundGame(string Title, string Folder, string Exe, IReadOnlyList<string> Executables, string Source, GameInfo? Info);

/// <summary>A place where something is installed, with the title it goes by there.</summary>
public sealed record Candidate(string Title, string Folder, string Source, string? Exe = null);

/// <summary>Looks through the stores' libraries, the registry and the usual folders for games of the database.</summary>
public sealed partial class GameScanner(GameDatabase database)
{
    public IReadOnlyList<FoundGame> Scan(IEnumerable<string> extraFolders, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        var sources = new Func<IEnumerable<Candidate>>[]
        {
            Steam, Gog, Epic, Ubisoft, Xbox, Itch, Uninstall, VendorKeys, UsualFolders, () => extraFolders.SelectMany(f => Folders(f, 3, OwnFolder)),
        };
        // (the sources are the first half of the way, the folders they name the second)
        int read = 0, looked = 0;
        // the sources side by side, then the few folders that carry a known name; the order of the sources is kept
        var candidates = sources.AsParallel().AsOrdered().WithCancellation(stop)
            .SelectMany(s =>
            {
                var hits = Safe(s()).Where(c =>
                {
                    stop.ThrowIfCancellationRequested();
                    return Info(c) is not null;
                }).ToList();
                progress?.Report(Interlocked.Increment(ref read) / 2.0 / sources.Length);
                return hits;
            })
            .ToList()
            .DistinctBy(c => (Clean(c.Folder).ToUpperInvariant(), Info(c))).ToList();
        var games = candidates.AsParallel().AsOrdered().WithCancellation(stop)
            .Select(c =>
            {
                var game = Resolve(c);
                progress?.Report(0.5 + Interlocked.Increment(ref looked) / 2.0 / candidates.Count);
                return game;
            })
            .OfType<FoundGame>().ToList();

        var found = new Dictionary<string, FoundGame>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in games)
        {
            // the same folder under two names (store and registry): the first, better source stays
            if (found.Values.Any(o => o.Info == g.Info && Inside(o.Folder, g.Folder))) continue;
            found.TryAdd(g.Exe, g);
        }
        return [.. found.Values.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    public const string PlainFolder = "Folder", OwnFolder = "Your folder", ByHand = "Added by hand", RegistryKeys = "Registry", InstalledPrograms = "Installed programs";

    private GameInfo? Info(Candidate c) => database.Match(c.Title) ?? database.Match(Path.GetFileName(c.Folder.TrimEnd('\\', '/')));

    internal FoundGame? Resolve(Candidate c)
    {
        // (a store may name a folder without its drive)
        if (!Path.IsPathFullyQualified(c.Folder)) return null;
        var info = Info(c);
        if (info is null || !Directory.Exists(c.Folder) || IsShared(c.Folder)) return null;
        var exes = GameAnalyzer.FindExecutables(c.Folder, info.Name, c.Exe);
        if (exes.Count == 0) return null;
        // a folder's name alone is weak: with a 64-bit program in it, it is a later game of the same name (of some, that is known)
        if ((info.X86 || c.Source is PlainFolder or OwnFolder && info.Api != "openal") && PeFile.Read(exes[0]).Bits == Bits.X64) return null;
        return new FoundGame(info.Name, Clean(c.Folder), exes[0], exes, c.Source, info);
    }

    private static readonly HashSet<string> SharedFolders = new(new[]
    {
        Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.CommonDocuments,
        Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.CommonApplicationData,
        Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86,
    }.Select(f => Clean(Environment.GetFolderPath(f))), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the folder belongs to many programs, or to Windows. Some old setups give one of these as the place of their
    /// game, and any program in it would then pass for the game.
    /// </summary>
    internal static bool IsShared(string folder) => Clean(folder) is var f && (Path.GetDirectoryName(f) is null || SharedFolders.Contains(f) || GameFolders.Shared.Contains(Path.GetFileName(f))
        || IsIn(f, Environment.GetFolderPath(Environment.SpecialFolder.Windows)));

    /// <summary>What a game that is in no list is called: by its program, or by its folder where many programs have that name.</summary>
    private static string TitleOf(string exe)
    {
        var name = Path.GetFileNameWithoutExtension(exe);
        if (!CommonProgram().IsMatch(name)) return name;
        var dir = Path.GetDirectoryName(exe);
        while (dir is not null && CommonFolder().IsMatch(Path.GetFileName(dir))) dir = Path.GetDirectoryName(dir);
        return dir is null || IsShared(dir) ? name : Path.GetFileName(dir);
    }

    /// <summary>A game the user points at.</summary>
    /// <param name="title">The title it is known by from an earlier search.</param>
    public FoundGame FromExe(string exe, string? title = null)
    {
        var dir = Path.GetDirectoryName(exe)!;
        // (the exe often lies in a folder such as System or bin: the game's name is further up)
        var info = database.Match(title);
        var at = dir;
        for (var i = 0; i < 3 && info is null && at is not null; i++, at = Path.GetDirectoryName(at)) info = database.Match(Path.GetFileName(at));
        info ??= database.Match(Path.GetFileNameWithoutExtension(exe));
        if (info is { X86: true } && PeFile.Read(exe).Bits == Bits.X64) info = null;
        return new FoundGame(title ?? info?.Name ?? TitleOf(exe), dir, exe, [exe], ByHand, info);
    }

    // ---------------------------------------------------------------- the stores

    /// <summary>The folders in which Steam keeps its games ("steamapps").</summary>
    internal static IEnumerable<string> SteamLibraries()
    {
        var root = ReadString(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath")
                   ?? ReadString(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        if (root is null) yield break;
        var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Clean(root) };
        // (the client keeps the list in two places, and one may be missing)
        foreach (var vdf in new[] { "steamapps", "config" }.Select(d => Path.Combine(root, d, "libraryfolders.vdf")).Where(File.Exists))
            foreach (Match m in VdfPath().Matches(Read(vdf))) libs.Add(Clean(m.Groups[1].Value.Replace(@"\\", @"\")));
        foreach (var apps in libs.Select(l => Path.Combine(l, "steamapps")).Where(Directory.Exists)) yield return apps;
    }

    private static IEnumerable<Candidate> Steam() =>
        SteamLibraries().SelectMany(apps => Directory.GetFiles(apps, "appmanifest_*.acf").Select(acf => SteamGame(apps, acf)).OfType<Candidate>());

    private static Candidate? SteamGame(string apps, string acf)
    {
        var text = Read(acf);
        var dir = VdfDir().Match(text).Groups[1].Value;
        return dir.Length > 0 ? new Candidate(VdfName().Match(text).Groups[1].Value, Path.Combine(apps, "common", dir), "Steam") : null;
    }

    /// <summary>The folder of the game with this number, if it is installed.</summary>
    internal static string? SteamFolder(string id, IEnumerable<string> libraries) =>
        libraries.Select(apps => (apps, Acf: Path.Combine(apps, $"appmanifest_{id}.acf"))).Where(x => File.Exists(x.Acf)).Select(x => SteamGame(x.apps, x.Acf)?.Folder).FirstOrDefault(Directory.Exists);

    /// <summary>The store that is still installing or updating the game, or null. What is missing by then, no wrapper can make up for.</summary>
    public static string? InstallingStore(string exe)
    {
        static bool Has(string dir, string pattern) => Directory.EnumerateFiles(dir, pattern, new EnumerationOptions()).Any();
        try
        {
            for (var d = new FileInfo(exe).Directory; d is { Exists: true, Parent: { } parent }; d = parent)
            {
                // (Galaxy calls its files so until all are there)
                if (Has(d.FullName, "goggame-*")) return Directory.GetDirectories(d.FullName).Prepend(d.FullName).Any(x => Has(x, "*.download")) ? "GOG Galaxy" : null;
            }
            return SteamEntries(exe).Any(e => int.TryParse(VdfState().Match(e.Text).Groups[1].Value, out var state) && (state & SteamInstalled) == 0) ? "Steam" : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Looking whether a game is complete"); }
        return null;
    }
    private const int SteamInstalled = 4;

    /// <summary>What Steam has noted on the game to which the program belongs.</summary>
    private static IEnumerable<(string Id, string Text)> SteamEntries(string exe)
    {
        for (var d = new FileInfo(exe).Directory; d is { Parent: { } parent }; d = parent)
            if (parent is { Name: var common, Parent: { } apps } && common.Equals("common", StringComparison.OrdinalIgnoreCase) && apps.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase))
                return apps.GetFiles("appmanifest_*.acf").Select(f => (Id: SteamId().Match(f.Name).Groups[1].Value, Text: Read(f.FullName)))
                    .Where(e => e.Id.Length > 0 && VdfDir().Match(e.Text).Groups[1].Value.Equals(d.Name, StringComparison.OrdinalIgnoreCase));
        return [];
    }

    /// <summary>
    /// The address with which Steam starts the game, for a program that cannot be started without it, or null.
    /// Early games on Steam are packed: all they ask Windows for is kernel32.dll, and started directly they only say "Failed to find Steam".
    /// </summary>
    public static string? SteamStart(string exe)
    {
        try { return PeFile.Read(exe).Imports is { Count: 1 } imports && imports.Contains("kernel32.dll") && SteamEntries(exe).Select(e => e.Id).FirstOrDefault() is { } id ? "steam://rungameid/" + id : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Looking whether a game needs Steam"); return null; }
    }

    /// <summary>The same for a program that only its store can start, whichever it is.</summary>
    public static (string Store, string Address)? StoreStart(string exe)
    {
        if (SteamStart(exe) is { } steam) return ("Steam", steam);
        try { return XboxGames.StartOf(exe) is { } xbox ? ("Xbox", xbox) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Looking whether a game needs Xbox"); return null; }
    }

    private static IEnumerable<Candidate> Gog()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
        foreach (var id in k?.GetSubKeyNames() ?? [])
        {
            using var g = k!.OpenSubKey(id);
            if (g?.GetValue("path") is string path)
                yield return new Candidate(g.GetValue("gameName") as string ?? "", path, "GOG", g.GetValue("exe") as string);
        }
    }

    private static IEnumerable<Candidate> Epic()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
        if (!Directory.Exists(dir)) yield break;
        foreach (var file in Directory.GetFiles(dir, "*.item"))
        {
            string? name = null, path = null;
            try
            {
                using var doc = JsonDocument.Parse(Read(file));
                name = doc.RootElement.GetProperty("DisplayName").GetString();
                path = doc.RootElement.GetProperty("InstallLocation").GetString();
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { ErrorLog.Note(e, "Reading " + file); }
            if (path is not null) yield return new Candidate(name ?? "", path, "Epic Games");
        }
    }

    private static IEnumerable<Candidate> Ubisoft()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs");
        foreach (var id in k?.GetSubKeyNames() ?? [])
        {
            using var g = k!.OpenSubKey(id);
            if (g?.GetValue("InstallDir") is string path)
                yield return new Candidate(Path.GetFileName(path.TrimEnd('\\', '/')), path, "Ubisoft Connect");
        }
    }

    private static IEnumerable<Candidate> Xbox() => XboxGames.Find(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName));

    /// <summary>The app and its preview, each with a database of its own.</summary>
    private static IEnumerable<Candidate> Itch() =>
        new[] { "itch", "kitch" }.SelectMany(app => ItchLibrary.Read(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), app, "db", "butler.db")));

    private static IEnumerable<Candidate> Uninstall()
    {
        const string key = @"Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var (hive, path) in new[]
                 {
                     (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\" + key), (Registry.LocalMachine, @"SOFTWARE\" + key), (Registry.CurrentUser, @"SOFTWARE\" + key),
                 })
        {
            using var k = hive.OpenSubKey(path);
            foreach (var id in k?.GetSubKeyNames() ?? [])
            {
                using var p = k!.OpenSubKey(id);
                if (p?.GetValue("DisplayName") is not string name) continue;
                var dir = (p.GetValue("InstallLocation") as string)?.Trim('"', ' ');
                var icon = (p.GetValue("DisplayIcon") as string)?.Split(',')[0].Trim('"', ' ');
                if (string.IsNullOrEmpty(dir) && icon is not null) dir = Path.GetDirectoryName(icon);
                // (the icon is mostly the game's own: that tells it from an older program left beside it)
                if (!string.IsNullOrEmpty(dir)) yield return new Candidate(name, dir,
                    // (the store by Electronic Arts leaves nothing else that could be read)
                    p.GetValue("UninstallString") is string u && u.Contains(@"\EAInstaller\", StringComparison.OrdinalIgnoreCase) ? "EA app" : InstalledPrograms, icon);
            }
        }
    }

    /// <summary>
    /// Older games leave their folder under their maker's own key, HKLM\SOFTWARE\(maker)\...\(game): this is where
    /// ALchemy looked as well.
    /// </summary>
    private static IEnumerable<Candidate> VendorKeys()
    {
        foreach (var (hive, path) in new[] { (Registry.LocalMachine, @"SOFTWARE\WOW6432Node"), (Registry.CurrentUser, @"SOFTWARE") })
        {
            using var root = hive.OpenSubKey(path);
            if (root is null) continue;
            foreach (var c in Walk(root, "", 0)) yield return c;
        }

        static IEnumerable<Candidate> Walk(RegistryKey key, string name, int depth)
        {
            if (depth > 0)
                foreach (var v in key.GetValueNames())
                {
                    if (!PathValue().IsMatch(v) || key.GetValue(v) is not string s) continue;
                    s = s.Trim('"', ' ');
                    if (s.Length < 4 || s[1] != ':') continue;
                    var dir = s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(s) : s;
                    if (dir is not null) yield return new Candidate(name, dir, RegistryKeys);
                }
            if (depth >= 4) yield break;
            foreach (var sub in key.GetSubKeyNames())
            {
                if (depth == 0 && sub is "Microsoft" or "Classes" or "Policies" or "WOW6432Node" or "Wow6432Node") continue;
                RegistryKey? k = null;
                try { k = key.OpenSubKey(sub); }
                catch (System.Security.SecurityException) { }
                if (k is null) continue;
                using (k)
                    // (a key such as "1.0" says nothing: the name above it stays)
                    foreach (var c in Walk(k, sub.Any(char.IsLetter) ? sub : name, depth + 1)) yield return c;
            }
        }
    }

    // ---------------------------------------------------------------- folders

    private static IEnumerable<Candidate> UsualFolders()
    {
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            var root = drive.RootDirectory.FullName;
            foreach (var c in Folders(root, 1, PlainFolder)) yield return c;
            foreach (var name in new[] { "Games", "Spiele", "GOG Games", "Program Files (x86)", "Program Files", "Programme" })
                foreach (var c in Folders(Path.Combine(root, name), 3, PlainFolder)) yield return c;
        }
    }

    private static IEnumerable<Candidate> Folders(string root, int depth, string source)
    {
        string[] subs;
        try { subs = Directory.Exists(root) ? Directory.GetDirectories(root) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { yield break; }
        if (source == OwnFolder) yield return new Candidate(Path.GetFileName(root), root, source);
        foreach (var s in subs)
        {
            yield return new Candidate(Path.GetFileName(s), s, source);
            if (depth > 1)
                foreach (var c in Folders(s, depth - 1, source))
                    yield return c;
        }
    }

    // ---------------------------------------------------------------- small things

    /// <summary>One unreadable source must not end the whole search.</summary>
    private static IEnumerable<Candidate> Safe(IEnumerable<Candidate> all)
    {
        using var e = all.GetEnumerator();
        while (true)
        {
            try
            {
                if (!e.MoveNext()) yield break;
            }
            catch (Exception x)
            {
                ErrorLog.Note(x, "Looking for games");
                yield break;
            }
            yield return e.Current;
        }
    }

    /// <summary>A store may just be writing one of its files: the others are read all the same.</summary>
    private static string Read(string file)
    {
        try { return File.ReadAllText(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Note(e, "Looking for games");
            return "";
        }
    }

    private static bool Inside(string a, string b) => IsIn(a, b) || IsIn(b, a);

    /// <summary>Whether it is the folder or lies in it. That may be a whole drive, whose name ends with a backslash already.</summary>
    public static bool IsIn(string path, string folder) =>
        (Clean(path).TrimEnd('\\') + "\\").StartsWith(Clean(folder).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private static string Clean(string path)
    {
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { return path; }
    }

    private static string? ReadString(RegistryKey hive, string key, string value)
    {
        using var k = hive.OpenSubKey(key);
        return k?.GetValue(value) as string;
    }

    [GeneratedRegex(@"^(game|launch(er)?|start(er)?|main|play|run|client|app(lication)?|program|engine)[ _-]?(32|64|x86|x64)?$", RegexOptions.IgnoreCase)]
    private static partial Regex CommonProgram();
    [GeneratedRegex(@"^(bin(aries)?|system|win|x|release|retail|exe|program|game)[ _-]?(32|64|86)?$", RegexOptions.IgnoreCase)]
    private static partial Regex CommonFolder();
    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex VdfPath();
    [GeneratedRegex("\"name\"\\s+\"([^\"]*)\"")]
    private static partial Regex VdfName();
    [GeneratedRegex("\"StateFlags\"\\s+\"(\\d+)\"")]
    private static partial Regex VdfState();
    [GeneratedRegex(@"^appmanifest_(\d+)\.acf$", RegexOptions.IgnoreCase)]
    private static partial Regex SteamId();
    [GeneratedRegex("\"installdir\"\\s+\"([^\"]*)\"")]
    private static partial Regex VdfDir();
    [GeneratedRegex(@"path|dir|folder|location|^exe|^$", RegexOptions.IgnoreCase)]
    private static partial Regex PathValue();
}
