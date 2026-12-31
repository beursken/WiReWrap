using System.Buffers.Binary;
using System.IO.Enumeration;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>A film of a game that can be set aside, so that the game starts without it.</summary>
/// <param name="File">Where the game looks for it.</param>
/// <param name="Length">As the file itself says, or null where its format does not.</param>
/// <param name="IsKnown">The list names it for this game: it starts without it. Of the others only the name speaks for it.</param>
public sealed record IntroVideo(string File, TimeSpan? Length, bool IsKnown, bool IsSkipped);

/// <summary>A film to set aside or to bring back.</summary>
public sealed record VideoMove(string File, bool Skip);

/// <summary>A film that was set aside, and the program it was done for.</summary>
public sealed record SkippedVideo(string Exe, string File);

/// <summary>
/// The films with logos and the like at the start of a game. Nothing is deleted: a film is given another name in its own
/// folder, and the files alone say which are set aside. An update or a repair of the game may bring one back.
/// </summary>
public static partial class IntroVideos
{
    internal const string Aside = ".WiReWrap-skipped";
    private const int MaxDepth = 7, MaxFolders = 4000;

    private static readonly HashSet<string> Extensions = new([".bik", ".bk2", ".smk", ".avi", ".wmv", ".mpg", ".mpeg", ".sfd", ".vp6", ".mp4", ".ogv", ".webm"], StringComparer.OrdinalIgnoreCase);

    public static bool IsVideo(string file) => Extensions.Contains(Path.GetExtension(file));

    /// <summary>What can be set aside for a game, and what already is. The list's first, each group in order of name.</summary>
    /// <param name="folder">Of the game as a whole; its program may lie further down.</param>
    public static IReadOnlyList<IntroVideo> Find(string exe, string folder, GameInfo? info)
    {
        var (game, extra) = (GameFolders.Of(exe), GameExtras.For(info));
        var found = new List<IntroVideo>();
        foreach (var path in Files(RootOf(exe, folder)))
        {
            var isAside = path.EndsWith(Aside, StringComparison.OrdinalIgnoreCase);
            var file = isAside ? path[..^Aside.Length] : path;
            if (!IsVideo(file) || !game.Holds(file)) continue;
            // (both are there: the game has brought its own back)
            if (isAside && File.Exists(file)) continue;
            var isKnown = extra?.Intros.Any(i => Fits(file, i)) == true;
            // (some games do not start if one is missing)
            if (!isAside && !isKnown && (extra?.NeedsVideos == true || !Name().IsMatch(Path.GetFileNameWithoutExtension(file)))) continue;
            if (!TryRead(path, out var length)) continue;
            // (a long one tells the story)
            if (!isAside && !isKnown && length > TimeSpan.FromMinutes(4)) continue;
            found.Add(new(file, length, isKnown, isAside));
        }
        return [.. found.OrderByDescending(v => v.IsKnown).ThenBy(v => v.File, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Whether the end of the path is as the list says, with * and ? in it.</summary>
    internal static bool Fits(string file, string place)
    {
        var (parts, wanted) = (file.Split('\\'), place.Split('\\'));
        return parts.Length > wanted.Length && wanted.Zip(parts[^wanted.Length..]).All(p => FileSystemName.MatchesSimpleExpression(p.First, p.Second));
    }

    /// <summary>The folder of the game. Of one that was added by hand only its program is known, which often lies in a folder of its own.</summary>
    internal static string RootOf(string exe, string folder)
    {
        var dir = Path.GetDirectoryName(exe)!;
        if (GameScanner.IsIn(exe, folder) && !folder.TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase)) return folder;
        for (var up = 0; up < 2 && ProgramFolder().IsMatch(Path.GetFileName(dir)) && Path.GetDirectoryName(dir) is { } above
            && Path.GetPathRoot(above) != above && !GameFolders.Shared.Contains(Path.GetFileName(above)); up++) dir = above;
        return dir;
    }

    internal static IEnumerable<string> Files(string root)
    {
        // (of a drive, only what lies on top)
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var isDrive = Path.GetPathRoot(root) == root;
        var folders = new Queue<(string Dir, int Depth)>([(root, 0)]);
        for (var n = 0; n < MaxFolders && folders.TryDequeue(out var f); n++)
        {
            string[] files, below;
            try
            {
                files = Directory.GetFiles(f.Dir, "*", options);
                below = isDrive || f.Depth == MaxDepth ? [] : Directory.GetDirectories(f.Dir, "*", options);
            }
            // (gone in the meantime, or the disc was taken out)
            catch (IOException e) { ErrorLog.Note(e, "Looking through a game"); continue; }
            foreach (var file in files) yield return file;
            // (what tools for mods have put away there is not what the game plays)
            foreach (var d in below.Where(d => !Path.GetFileName(d).Contains("backup", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(d).Equals("tslpatchdata", StringComparison.OrdinalIgnoreCase)))
                folders.Enqueue((d, f.Depth + 1));
        }
    }

    // ---------------------------------------------------------------- what is in a file

    /// <summary>Whether the file really is a film, by its first bytes, and how long it is.</summary>
    internal static bool TryRead(string file, out TimeSpan? length)
    {
        length = null;
        var b = new byte[8192];
        int n;
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            n = s.ReadAtLeast(b, b.Length, throwOnEndOfStream: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        if (n < 64) return false;
        uint At(int i) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(i));
        double seconds;
        // Bink: frames, then frames per second as a fraction
        if (b.AsSpan().StartsWith("BIK"u8) || b.AsSpan().StartsWith("KB2"u8)) seconds = (double)At(8) * At(32) / At(28);
        // Smacker: the time of a frame, in milliseconds or, below zero, in hundredths of them
        else if (b.AsSpan().StartsWith("SMK2"u8) || b.AsSpan().StartsWith("SMK4"u8)) seconds = At(12) * ((int)At(16) switch { 0 => 0.1, > 0 and var ms => ms / 1000.0, var h => -(double)h / 100000 });
        // AVI: microseconds of a frame, frames
        else if (b.AsSpan().StartsWith("RIFF"u8) && b.AsSpan(8).StartsWith("AVI "u8)) seconds = b.AsSpan(24).StartsWith("avih"u8) ? (double)At(32) * At(48) / 1e6 : 0;
        // Windows Media: in units of 100 ns, with the time for filling the buffer in ms
        else if (b.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11]))
        {
            var at = b.AsSpan(0, n).IndexOf((ReadOnlySpan<byte>)[0xA1, 0xDC, 0xAB, 0x8C, 0x47, 0xA9, 0xCF, 0x11, 0x8E, 0xE4, 0x00, 0xC0, 0x0C, 0x20, 0x53, 0x65]);
            seconds = at >= 0 && at + 88 <= n ? BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(at + 64)) / 1e7 - At(at + 80) / 1000.0 : 0;
        }
        // VP6 of Electronic Arts: frames, then frames per second as a fraction
        else if (b.AsSpan(0, 64).IndexOf("MVhd"u8) is >= 0 and var m) seconds = (double)At(m + 16) * At(m + 28) / At(m + 24);
        // (MPEG, MP4, Ogg and WebM do not say it at the beginning)
        else if (b.AsSpan().StartsWith((ReadOnlySpan<byte>)[0, 0, 1, 0xBA]) || b.AsSpan().StartsWith((ReadOnlySpan<byte>)[0, 0, 1, 0xB3]) || b.AsSpan(4).StartsWith("ftyp"u8)
            || b.AsSpan().StartsWith("OggS"u8) || b.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3])) seconds = 0;
        else return false;
        // (nonsense in a header is no length)
        if (seconds is > 0 and < 86400) length = TimeSpan.FromSeconds(seconds);
        return true;
    }

    // ---------------------------------------------------------------- setting aside and bringing back

    /// <summary>Whether there is anything to do for it.</summary>
    internal static bool IsToMove(VideoMove move) => File.Exists(move.Skip ? move.File : move.File + Aside) && (move.Skip || !File.Exists(move.File));

    /// <summary>All of them or none. A film that is already as it should be is left alone.</summary>
    internal static void Move(IReadOnlyList<VideoMove> moves)
    {
        var done = new Stack<(string From, string To)>();
        try
        {
            foreach (var (file, skip) in moves)
            {
                var aside = file + Aside;
                if (skip && File.Exists(file))
                {
                    // (an older one from before a repair of the game)
                    if (File.Exists(aside)) Installer.Unlock(aside);
                    Patience.Move(file, aside, overwrite: true);
                    done.Push((file, aside));
                }
                else if (!skip && File.Exists(aside))
                {
                    if (File.Exists(file))
                    {
                        Installer.Unlock(aside);
                        Patience.Delete(aside);
                        continue;
                    }
                    Patience.Move(aside, file);
                    done.Push((aside, file));
                }
            }
        }
        catch
        {
            foreach (var (from, to) in done)
                try { Patience.Move(to, from); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Bringing back " + Path.GetFileName(from)); }
            throw;
        }
    }

    /// <summary>Whether such a job may be done for this program: a film, in the folder of its game.</summary>
    internal static bool IsAllowed(VideoMove move, string exe) => IsVideo(move.File) && Path.IsPathFullyQualified(move.File) && Path.GetFullPath(move.File) == move.File && GameFolders.Of(exe).Holds(move.File);

    /// <summary>Names of films with logos, legal notices and the like.</summary>
    [GeneratedRegex(@"logo|intro(?!duc)|legal|copyright|esrb|pegi|disclaimer|splash|bumper|nvidia|twimtbp|(^|[^a-z])(ati|amd|intel|thx|eax|ubi(soft)?|eidos|sierra|activision|atari|thq|vivendi|jowood|publisher|developer|warning)([^a-z]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    [GeneratedRegex(@"^(system\d*|bin(aries)?|bin[ _-]?\w{0,6}|win(32|64)|x86|x64|gamedata|exe|release|retail|program|app)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ProgramFolder();
}
