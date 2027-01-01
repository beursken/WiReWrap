using System.Text.Json;

namespace WiReWrap.Core;

/// <summary>A file that a wrapper needs besides its DLL, with its place below the game's folder.</summary>
public sealed record TreeFile(string Path, SourceFile Source, Engines Engine);

/// <summary>
/// Puts the many files of a wrapper into a game's folder and takes them out again. They are noted in a list of their own,
/// since the manifest is written after every single step. A file of the game's own goes into a folder for backups, and one
/// that somebody has changed since stays.
/// </summary>
internal static class FileTree
{
    public const string ListName = "WiReWrap-files.json", BackupFolder = "WiReWrap-backup";
    private const string Data = @"..\Data\";
    private static readonly string[] VideoKeys = ["FixBinkNew", "FixBink"];

    private sealed record Noted
    {
        public Engines Engine { get; init; }
        public Dictionary<string, string> Files { get; init; } = [];
        /// <summary>What SystemPack.ini said before LegacyAltRenderer, which turns these off by itself. Null where nothing is to be brought back.</summary>
        public Dictionary<string, string?>? Videos { get; init; }
        public bool HadSystemPack { get; init; }
    }

    /// <summary>Below the game's folder, or for Gothic in the folder Data beside it.</summary>
    internal static bool IsAllowed(string dir, string path)
    {
        var rest = path.StartsWith(Data, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(dir).Equals("System", StringComparison.OrdinalIgnoreCase) ? path[Data.Length..] : path;
        return rest.Length > 0 && rest.Split('\\').All(p => p.Trim('.', ' ').Length > 0 && p.IndexOfAny(Path.GetInvalidFileNameChars()) < 0) && !rest.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    private static string At(string dir, string path) => Path.GetFullPath(Path.Combine(dir, path));
    private static string BackupOf(string dir, string path) => Path.Combine(dir, BackupFolder, path.StartsWith(Data, StringComparison.OrdinalIgnoreCase) ? path[3..] : path);

    /// <summary>Null where the list cannot be read.</summary>
    private static Noted? Read(string dir)
    {
        try
        {
            var file = Path.Combine(dir, ListName);
            if (!File.Exists(file)) return new Noted();
            var n = new FileInfo(file).Length > 4 << 20 ? null : JsonSerializer.Deserialize<Noted>(File.ReadAllText(file));
            // (the list may have come with the game)
            return n is { Files: not null } && n.Files.All(f => f.Value is not null && IsAllowed(dir, f.Key)) ? n with { Files = new(n.Files, StringComparer.OrdinalIgnoreCase) } : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private static Noted Need(string dir) => Read(dir) ?? throw new UserException(Texts.F("{0} in the folder of the game cannot be read. Without it, WiReWrap cannot tell its own files from those of the game, so nothing was changed.", ListName));

    private static void Write(string dir, Noted n)
    {
        var file = Path.Combine(dir, ListName);
        if (File.Exists(file)) Installer.Unlock(file);
        if (n.Files.Count == 0) Patience.Delete(file);
        else Installer.WriteWhole(file, JsonSerializer.Serialize(n));
    }

    /// <summary>The programs of a wrapper that are gone. Of its pictures and the like only the names are looked at.</summary>
    public static (Engines Engine, IReadOnlyList<string> Files) Lost(string dir)
    {
        if (Read(dir) is not { Files.Count: > 0 } n) return (Engines.None, []);
        var lost = n.Files.Keys.Where(f => !File.Exists(At(dir, f))).Select(f => Path.GetFileName(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return lost.Count > 0 ? (n.Engine, lost) : (Engines.None, []);
    }

    internal static Engines EngineOf(string dir, string file) => Read(dir) is { } n && n.Files.Keys.Any(f => At(dir, f).Equals(file, StringComparison.OrdinalIgnoreCase)) ? n.Engine : Engines.None;

    /// <summary>All files that <see cref="Put"/> and <see cref="Clear"/> will change, make or take away.</summary>
    public static IEnumerable<string> Touched(string dir, IReadOnlyList<TreeFile> wanted)
    {
        if (Read(dir) is not { } n) return [];
        var next = wanted.ToDictionary(f => f.Path, f => f.Source.Sha256, StringComparer.OrdinalIgnoreCase);
        var names = next.Keys.Union(n.Files.Keys, StringComparer.OrdinalIgnoreCase).Where(f => IsAllowed(dir, f)).ToList();
        if (names.Count == 0) return [];
        return [.. names.Where(f => !next.TryGetValue(f, out var sha) || Installer.HashOf(At(dir, f)) != sha).SelectMany(f => new[] { At(dir, f), BackupOf(dir, f), Installer.FreeName(BackupOf(dir, f)) }),
            Path.Combine(dir, ListName), Path.Combine(dir, Gothic.SystemPack)];
    }

    /// <summary>The folders in which files are put or taken away, or the next above that is there.</summary>
    public static IEnumerable<string> Folders(string dir, IReadOnlyList<TreeFile> wanted) =>
        wanted.Select(f => f.Path).Concat(Read(dir)?.Files.Keys ?? Enumerable.Empty<string>()).Where(f => IsAllowed(dir, f)).SelectMany(f => new[] { At(dir, f), BackupOf(dir, f) })
            .Select(f => Path.GetDirectoryName(f)!).Distinct(StringComparer.OrdinalIgnoreCase).Select(Existing).Distinct(StringComparer.OrdinalIgnoreCase);

    private static string Existing(string folder)
    {
        while (!Directory.Exists(folder) && Path.GetDirectoryName(folder) is { } above) folder = above;
        return folder;
    }

    /// <summary>Puts the files there. What is there of an earlier version goes with <see cref="Clear"/>.</summary>
    public static void Put(string dir, IReadOnlyList<TreeFile> wanted)
    {
        if (wanted.Count == 0) return;
        if (wanted.Any(f => !IsAllowed(dir, f.Path))) throw new UserException(Texts.T("Unexpected file."));
        var old = Need(dir);
        var now = wanted.ToDictionary(f => f.Path, f => Installer.HashOf(At(dir, f.Path)), StringComparer.OrdinalIgnoreCase);
        // (the very same file was there before: it is the user's and stays)
        var ours = wanted.Where(f => old.Files.ContainsKey(f.Path) || now[f.Path] != f.Source.Sha256).ToList();
        if (ours.Count == 0) return;
        var files = new Dictionary<string, string>(old.Files, StringComparer.OrdinalIgnoreCase);
        foreach (var f in ours) files[f.Path] = f.Source.Sha256;
        var engine = wanted[0].Engine;
        // (noted first: cut short, what is there is still known)
        Write(dir, (engine == Engines.AltRenderer && old.Videos is null ? Remember(dir) : old) with { Engine = engine, Files = files });
        foreach (var f in ours.Where(f => now[f.Path] != f.Source.Sha256))
        {
            var to = At(dir, f.Path);
            var noted = old.Files.GetValueOrDefault(f.Path);
            var isChanged = now[f.Path] is not null && now[f.Path] != noted;
            // (what the user has changed stays: settings in any case, the rest where the wrapper itself brings nothing new)
            if (isChanged && noted is not null && (Path.GetExtension(f.Path).ToLowerInvariant() is ".ini" or ".conf" || noted == f.Source.Sha256 && !f.Path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))) continue;
            var data = File.ReadAllBytes(f.Source.Path);
            if (Installer.Hash(data) != f.Source.Sha256) throw new UserException(Texts.F("{0} was changed and is not installed.", f.Source.Path));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            if (File.Exists(to))
            {
                var backup = BackupOf(dir, f.Path);
                // (an update of the game or a mod may have put its own there since: then the backup is from before)
                if (isChanged && Installer.HashOf(backup) != now[f.Path])
                {
                    if (File.Exists(backup)) Patience.Move(backup, Installer.FreeName(backup));
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    Patience.Move(to, backup);
                }
                else Installer.Unlock(to);
            }
            ComponentStore.Guard(Path.GetFileName(to), () => Patience.Try(() => File.WriteAllBytes(to, data)));
        }
    }

    /// <summary>Takes out what is noted and not wanted any more, and brings back what was there before.</summary>
    public static void Clear(string dir, IReadOnlyList<TreeFile> wanted)
    {
        var n = Need(dir);
        var keep = wanted.Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gone = n.Files.Where(f => !keep.Contains(f.Key)).ToList();
        foreach (var (path, sha) in gone)
        {
            var (file, backup) = (At(dir, path), BackupOf(dir, path));
            if (Installer.HashOf(file) == sha)
            {
                Installer.Unlock(file);
                Patience.Delete(file);
            }
            if (!File.Exists(file) && File.Exists(backup))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                Patience.Move(backup, file);
            }
            n.Files.Remove(path);
        }
        if (n.Videos is not null && !wanted.Any(f => f.Engine == Engines.AltRenderer))
        {
            BringBack(dir, n);
            n = n with { Videos = null };
        }
        else if (gone.Count == 0) return;
        Write(dir, n);
        foreach (var d in gone.SelectMany(f => new[] { At(dir, f.Key), BackupOf(dir, f.Key) }).Select(f => Path.GetDirectoryName(f)!).Distinct(StringComparer.OrdinalIgnoreCase)) RemoveEmpty(d, dir);
    }

    /// <summary>Deletes the folder and those above it as long as nothing is in them, up to the one of the game.</summary>
    private static void RemoveEmpty(string folder, string dir)
    {
        for (var d = folder; d.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase); d = Path.GetDirectoryName(d)!)
        {
            if (!Directory.Exists(d)) continue;
            if (Directory.EnumerateFileSystemEntries(d).Any()) return;
            try { Directory.Delete(d); }
            // (an empty folder that somebody looks into does no harm)
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        }
    }

    // ---------------------------------------------------------------- what LegacyAltRenderer changes in SystemPack.ini at every start

    private static Noted Remember(string dir)
    {
        var file = Path.Combine(dir, Gothic.SystemPack);
        var ini = IniFile.Load(file, true, IniFile.Ansi);
        return new Noted { Videos = VideoKeys.ToDictionary(k => k, k => ini.Get("DEBUG", k)), HadSystemPack = File.Exists(file) };
    }

    private static void BringBack(string dir, Noted n)
    {
        var file = Path.Combine(dir, Gothic.SystemPack);
        if (!File.Exists(file)) return;
        var ini = IniFile.Load(file, true, IniFile.Ansi);
        var changed = false;
        foreach (var (key, before) in n.Videos!)
        {
            if (!VideoKeys.Contains(key) || before == "False" || ini.Get("DEBUG", key) != "False") continue;
            ini.Set("DEBUG", key, before);
            changed = true;
        }
        if (!changed) return;
        Installer.Unlock(file);
        var data = ini.ToBytes();
        if (!n.HadSystemPack && IniFile.Ansi.GetString(data).Trim() is "" or "[DEBUG]") Patience.Delete(file);
        else Patience.Try(() => File.WriteAllBytes(file, data));
    }
}
