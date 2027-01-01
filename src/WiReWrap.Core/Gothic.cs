using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>
/// Gothic 1 and 2 with one of their usual extensions. Union loads the DLLs in the folder Autorun, and with it a
/// dsound.dll beside the game is said to have no effect. SystemPack loads what is named in the file pre.load, and with
/// FixMss=1 it puts a surround sound of its own in reAL's place. Without either, the game opens DirectMusic first, which
/// brings Windows' dsound.dll with it: the one beside the game is then never loaded, unless reAL plays the music too (reDM).
/// </summary>
public static partial class Gothic
{
    public const string Autorun = "Autorun", PreLoad = "pre.load", SystemPack = "SystemPack.ini";
    private const string Dsound = "dsound.dll";

    /// <summary>Known by the DLL with which only these games read their archives.</summary>
    public static bool Is(string dir) => File.Exists(Path.Combine(dir, "vdfs32g.dll"));
    /// <summary>
    /// The program that the renderers made for Gothic know, the given one before others in its folder. They tell the
    /// "report version", which Union and SystemPack need as well, by the same numbers in its head.
    /// </summary>
    public static string? KnownProgram(string exe) =>
        new[] { "GothicMod.exe", "Gothic.exe", "Gothic2.exe" }.Select(n => Path.Combine(Path.GetDirectoryName(exe)!, n)).Prepend(exe).FirstOrDefault(IsReport) is { } known ? Path.GetFileName(known) : null;

    /// <summary>Where to get Union, whose installer brings the report version along.</summary>
    public const string ReportVersionPage = "https://gothic-modding-community.github.io/gmc/zengin/union/";

    /// <summary>
    /// The game and its version, "Gothic 1.08k", or null. The game writes it into its menu, so it stands in the program:
    /// "GOTHIC 1.08k_mod", "Gothic II - 2.6 (fix)". One that is packed only tells it in its properties, the letter as a number: 1.0.8.11.
    /// </summary>
    public static string? VersionOf(string exe)
    {
        if (FileMarks.ReadAll(exe) is not { } b) return null;
        if (MenuTitle().Match(Encoding.Latin1.GetString(b)) is { Success: true } m) return (m.Groups["two"].Success ? "Gothic II " : "Gothic ") + m.Groups["version"].Value;
        var v = FileVersionInfo.GetVersionInfo(exe);
        return (v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart) switch
        {
            (1, 0, > 0 and < 100 and var n, > 0 and <= 26 and var letter) => $"Gothic 1.{n:00}{(char)('a' + letter - 1)}",
            (1, 30, _, _) or (2, > 0, _, _) => $"Gothic II {v.FileMajorPart}.{v.FileMinorPart}",
            _ => null,
        };
    }

    [GeneratedRegex(@"GOTHIC (?<version>1\.\d\d[a-z]?)|Gothic (?<two>II) - (?<version>\d\.\d+)")] private static partial Regex MenuTitle();

    private static bool IsReport(string exe)
    {
        try
        {
            if (!File.Exists(exe)) return false;
            using var s = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var head = new byte[0x200];
            return s.ReadAtLeast(head, head.Length, false) == head.Length && (BitConverter.ToUInt32(head, 0x160) == 0x37A8D8 || BitConverter.ToUInt32(head, 0x168) == 0x3D4318);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static bool HasUnion(string dir) => Is(dir) && (Directory.Exists(Path.Combine(dir, Autorun)) || File.Exists(Path.Combine(dir, "Union.patch")));
    /// <summary>Whether one of the two loads the dsound.dll. A SystemPack.ini alone may be left over from one that a repair of the game has replaced.</summary>
    private static bool HasLoader(string dir) => HasUnion(dir) || new[] { "vdfs32g.dll", "shw32.dll" }.Any(n =>
        FileMarks.ReadAll(Path.Combine(dir, n)) is { } b && new[] { Encoding.Latin1, Encoding.Unicode }.Any(e => e.GetString(b).Contains("SystemPack", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Whether the dsound.dll beside this game stays without effect by itself.</summary>
    public static bool OpensMusicFirst(string exe) => Path.GetDirectoryName(exe)! is var dir && Is(dir) && !HasLoader(dir);

    /// <summary>The last reAL known to play only instruments that are not compressed. Those that are, reDM leaves out.</summary>
    private static readonly Version LastWithout = new(3, 3, 1);

    /// <summary>Whether instruments would be missing in this game's music with this version of reAL.</summary>
    public static bool LosesInstruments(string exe, string? real)
    {
        if (!Version.TryParse(real, out var v) || v > LastWithout) return false;
        var music = Path.Combine(Path.GetDirectoryName(exe)!, "..", "_work", "Data", "Music");
        try { return Directory.Exists(music) && Directory.EnumerateFiles(music, "*.dls", SearchOption.AllDirectories).Any(HasCompressed); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Whether a collection of instruments (DLS, a RIFF file) has sounds that are not plain PCM.</summary>
    private static bool HasCompressed(string file)
    {
        using var r = new BinaryReader(File.OpenRead(file), Encoding.Latin1);
        var s = r.BaseStream;
        while (s.Position + 12 <= s.Length)
        {
            var (id, size) = (new string(r.ReadChars(4)), r.ReadUInt32());
            var end = s.Position + size + (size & 1);
            // (a list is gone into: what follows its name are chunks again)
            if (id is "RIFF" or "LIST") end = s.Position + 4;
            else if (id == "fmt " && r.ReadUInt16() != 1) return true;
            s.Position = end;
        }
        return false;
    }

    public static string AutorunDsound(string dir) => Path.Combine(dir, Autorun, Dsound);

    /// <summary>
    /// Has SystemPack load reAL, or undoes that. A changed file is noted in the manifest until it is undone, with
    /// Original as null where there was none; what was so before is not noted and stays.
    /// </summary>
    internal static void LetSystemPackLoad(string dir, bool isWanted, Dictionary<string, Installer.Entry> manifest, Action save)
    {
        void Note(string name, bool hadFile)
        {
            if (manifest.TryAdd(name, new Installer.Entry("", "") { Engine = Engines.None, Original = hadFile ? "" : null })) save();
        }
        void Forget(string name)
        {
            if (manifest.Remove(name)) save();
        }

        var preLoad = Path.Combine(dir, PreLoad);
        var hadFile = File.Exists(preLoad);
        var text = hadFile ? Encoding.Latin1.GetString(File.ReadAllBytes(preLoad)) : "";
        var lines = text.Split('\n').ToList();
        var at = lines.FindIndex(l => l.Trim().Equals(Dsound, StringComparison.OrdinalIgnoreCase));
        if (isWanted && at < 0)
        {
            Note(PreLoad, hadFile);
            Write(preLoad, Encoding.Latin1.GetBytes(text.Length == 0 ? Dsound : Dsound + "\r\n" + text));
        }
        else if (!isWanted && manifest.TryGetValue(PreLoad, out var noted))
        {
            if (at >= 0)
            {
                lines.RemoveAt(at);
                if (lines.Count == 0 && noted.Original is null) Patience.Delete(preLoad);
                else Write(preLoad, Encoding.Latin1.GetBytes(string.Join('\n', lines)));
            }
            Forget(PreLoad);
        }

        var path = Path.Combine(dir, SystemPack);
        if (!isWanted && !manifest.ContainsKey(SystemPack)) return;
        if (!File.Exists(path))
        {
            // (SystemPack was uninstalled meanwhile)
            if (!isWanted) Forget(SystemPack);
            return;
        }
        var ini = IniFile.Load(path, true, IniFile.Ansi);
        var (from, to) = isWanted ? ("1", "0") : ("0", "1");
        if (isWanted && ini.Get("DEBUG", "FixMss") == from) Note(SystemPack, true);
        if (manifest.ContainsKey(SystemPack) && ini.Get("DEBUG", "FixMss") == from)
        {
            ini.Set("DEBUG", "FixMss", to);
            Write(path, ini.ToBytes());
        }
        if (!isWanted) Forget(SystemPack);
    }

    private static void Write(string path, byte[] data)
    {
        if (File.Exists(path)) Installer.Unlock(path);
        Patience.Try(() => File.WriteAllBytes(path, data));
    }
}
