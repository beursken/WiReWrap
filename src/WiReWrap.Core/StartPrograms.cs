using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace WiReWrap.Core;

/// <summary>With which program the stores start their games. Often it is only a starter, and the game itself is another program.</summary>
internal static class StartPrograms
{
    /// <summary>The program in the folder of the game, or null if the store's word leads elsewhere or to nothing.</summary>
    internal static string? In(string folder, string? program)
    {
        if (string.IsNullOrWhiteSpace(program) || !program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            var file = Path.GetFullPath(Path.IsPathFullyQualified(program) ? program : Path.Combine(folder, program.TrimStart('\\', '/')));
            return GameScanner.IsIn(file, Path.GetFullPath(folder)) && File.Exists(file) ? file : null;
        }
        catch (Exception e) when (e is ArgumentException or IOException) { return null; }
    }

    // ---------------------------------------------------------------- EA app and Xbox: a file that comes with the game

    internal static string? OfEa(string folder) => Read(Path.Combine(folder, "__Installer", "installerdata.xml"), root => root.Descendants().Where(e => e.Name.LocalName == "launcher")
        .Where(l => l.Elements().FirstOrDefault(e => e.Name.LocalName == "trial")?.Value.Trim() is not ("1" or "true"))
        // ("[HKEY_LOCAL_MACHINE\SOFTWARE\...\Install Dir]game.exe")
        .Select(l => l.Elements().FirstOrDefault(e => e.Name.LocalName == "filePath")?.Value is { } path ? path[(path.LastIndexOf(']') + 1)..].Trim() : null));

    internal static string? OfXbox(string folder) => Read(Path.Combine(folder, "MicrosoftGame.config"), root => root.Descendants().Where(e => e.Name.LocalName == "Executable").Select(e => e.Attribute("Name")?.Value));

    private static string? Read(string file, Func<XElement, IEnumerable<string?>> programs)
    {
        if (!File.Exists(file)) return null;
        try
        {
            using var reader = XmlReader.Create(file);
            return programs(XDocument.Load(reader).Root!).FirstOrDefault(p => p is not null);
        }
        catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException)
        {
            ErrorLog.Note(e, "Reading " + file);
            return null;
        }
    }

    /// <summary>What the itch app has found in the folder of a game, as it writes it down.</summary>
    internal static string? OfItch(string verdict)
    {
        try
        {
            if (verdict.Length == 0) return null;
            using var doc = JsonDocument.Parse(verdict);
            return doc.RootElement.GetProperty("candidates").EnumerateArray().Where(c => c.GetProperty("flavor").GetString() == "windows").Select(c => c.GetProperty("path").GetString()).FirstOrDefault();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    // ---------------------------------------------------------------- Steam

    private const uint SteamMark = 0x0756442A;
    private const int Head = 44, HashLength = 20;

    /// <summary>
    /// What Steam knows of the games with these numbers. It keeps that in many files (appcache\appinfo\appinfo_xx.vdf), each with a
    /// head, a table of the games, the names of all values, and the values themselves.
    /// </summary>
    internal static Dictionary<uint, string> OfSteam(string steam, IReadOnlySet<uint> ids)
    {
        var found = new Dictionary<uint, string>();
        var dir = Path.Combine(steam, "appcache", "appinfo");
        if (!Directory.Exists(dir)) return found;
        foreach (var file in Directory.EnumerateFiles(dir, "appinfo_*.vdf"))
            try { ReadSteam(File.ReadAllBytes(file), ids, found); }
            // (the client may be writing, or has changed the format: the games are found without it)
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException) { ErrorLog.Note(e, "Reading " + file); }
        return found;
    }

    private static void ReadSteam(ReadOnlySpan<byte> file, IReadOnlySet<uint> ids, Dictionary<uint, string> found)
    {
        if (UInt(file) != SteamMark) throw new InvalidDataException("Steam keeps its list of games in a format that is not known.");
        int count = Int(file[16..]), tableLength = Int(file[20..]), namesLength = Int(file[28..]);
        var table = file.Slice(Head, tableLength);
        var names = file.Slice(Head + tableLength, namesLength);
        var values = file[(Head + tableLength + namesLength)..];
        string[]? keys = null;
        for (var i = 0; i < count; i++)
        {
            var id = UInt(table);
            if (ids.Contains(id))
            {
                keys ??= Encoding.UTF8.GetString(names).Split('\0');
                var at = values.Slice(Int(table[4..]), Int(table[8..]))[HashLength..];
                if (ProgramOf(ReadValues(ref at, keys, 0)) is { } program) found[id] = program;
            }
            // (the rest of an entry is mostly, but not always, of the same length)
            table = table[(16 + Int(table[12..]))..];
        }
    }

    private static string? ProgramOf(Dictionary<string, object> game)
    {
        static Dictionary<string, object> Part(Dictionary<string, object> of, string name) => of.GetValueOrDefault(name) as Dictionary<string, object> ?? [];
        static string Text(Dictionary<string, object> of, string name) => of.GetValueOrDefault(name) as string ?? "";
        return Part(Part(Part(game, "appinfo"), "config"), "launch").Values.OfType<Dictionary<string, object>>()
            .Where(l => Text(l, "executable").EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            .Where(l => Part(l, "config") is var c && Text(c, "oslist") is var os && (os.Length == 0 || os.Contains("windows"))
                // (what only testers get)
                && Text(c, "BetaKey") is var beta && (beta.Length == 0 || beta.Split(',', StringSplitOptions.TrimEntries).Contains("default")))
            .OrderBy(l => Text(l, "type") is "" or "default" ? 0 : 1)
            .Select(l => Text(l, "executable")).FirstOrDefault();
    }

    private static Dictionary<string, object> ReadValues(ref ReadOnlySpan<byte> at, string[] keys, int depth)
    {
        const byte Group = 0, Letters = 1, End = 8;
        if (depth > 32) throw new InvalidDataException("Too many levels.");
        var all = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        while (at.Length > 0)
        {
            var kind = at[0];
            at = at[1..];
            if (kind == End) break;
            var number = Int(at);
            if (number < 0 || number >= keys.Length) throw new InvalidDataException("A name is missing.");
            at = at[4..];
            switch (kind)
            {
                case Group: all[keys[number]] = ReadValues(ref at, keys, depth + 1); break;
                case Letters:
                    var length = at.IndexOf((byte)0);
                    all[keys[number]] = Encoding.UTF8.GetString(at[..length]);
                    at = at[(length + 1)..];
                    break;
                // (numbers and colours, of which nothing is needed)
                case 2 or 3 or 4 or 6: at = at[4..]; break;
                case 7 or 10: at = at[8..]; break;
                default: throw new InvalidDataException($"A value of the kind {kind} is not known.");
            }
        }
        return all;
    }

    private static uint UInt(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadUInt32LittleEndian(b);
    private static int Int(ReadOnlySpan<byte> b) => BinaryPrimitives.ReadInt32LittleEndian(b);
}
