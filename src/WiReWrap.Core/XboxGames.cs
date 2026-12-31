using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace WiReWrap.Core;

/// <summary>Games of the Xbox app. They lie in a folder that each drive names itself, and only Windows can start them.</summary>
internal static partial class XboxGames
{
    internal static IEnumerable<Candidate> Find(IEnumerable<string> drives) =>
        from drive in drives
        from folder in FoldersIn(Path.Combine(drive, ".GamingRoot"))
        let root = Path.Combine(drive, folder)
        where Directory.Exists(root)
        from game in Directory.GetDirectories(root)
        let content = Path.Combine(game, "Content")
        select new Candidate(Path.GetFileName(game), Directory.Exists(content) ? content : game, "Xbox");

    /// <summary>"RGBX", a count, then so many names in UTF-16, each with a zero at its end.</summary>
    private static string[] FoldersIn(string file)
    {
        if (!File.Exists(file)) return [];
        var b = File.ReadAllBytes(file);
        if (b.Length < 10 || !b.AsSpan().StartsWith("RGBX"u8)) return [];
        var count = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4)), 64);
        return [.. Encoding.Unicode.GetString(b, 8, (b.Length - 8) & ~1).Split('\0').Take(count).Select(n => n.TrimStart('\\', '/')).Where(n => n.Length > 0 && !Path.IsPathRooted(n))];
    }

    /// <summary>The address with which Windows starts the game, or null for a program that is no such game.</summary>
    internal static string? StartOf(string exe)
    {
        for (var dir = Path.GetDirectoryName(exe); dir is not null; dir = Path.GetDirectoryName(dir))
        {
            var manifest = Path.Combine(dir, "appxmanifest.xml");
            if (!File.Exists(manifest)) continue;
            try
            {
                // (this way, unlike from a path, no document type is taken: the file comes with the game)
                using var reader = XmlReader.Create(manifest);
                var root = XDocument.Load(reader).Root!;
                var identity = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Identity");
                var app = root.Descendants().FirstOrDefault(e => e.Name.LocalName == "Application")?.Attribute("Id")?.Value;
                return identity?.Attribute("Name")?.Value is { } name && identity.Attribute("Publisher")?.Value is { } publisher && app is not null && Plain().IsMatch(name) && Plain().IsMatch(app) ? $@"shell:AppsFolder\{name}_{HashOf(publisher)}!{app}" : null;
            }
            catch (XmlException e)
            {
                ErrorLog.Note(e, "Reading " + manifest);
                return null;
            }
        }
        return null;
    }

    /// <summary>What Windows allows in these names: nothing that could lead to another place.</summary>
    [GeneratedRegex(@"\A[A-Za-z0-9._-]+\z")] private static partial Regex Plain();

    /// <summary>The short form of a publisher in the names of packages: 64 bits of a hash, five at a time.</summary>
    internal static string HashOf(string publisher)
    {
        const string digits = "0123456789abcdefghjkmnpqrstvwxyz";
        var bits = (UInt128)BinaryPrimitives.ReadUInt64BigEndian(SHA256.HashData(Encoding.Unicode.GetBytes(publisher))) << 1;
        return string.Concat(Enumerable.Range(0, 13).Select(i => digits[(int)(bits >> (60 - 5 * i)) & 31]));
    }
}
