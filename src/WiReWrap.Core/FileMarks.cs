using System.Diagnostics;
using System.Text;

namespace WiReWrap.Core;

/// <summary>Tells which sound DLL a file is, by the marks inside it (as reAL's own configurator does).</summary>
public static class FileMarks
{
    internal const long MaxSize = 32 << 20;

    /// <summary>reAL's version ("3.2.2"; "" for one that does not say), or null for a file that is not reAL's.</summary>
    public static string? RealVersion(string path)
    {
        if (ReadAll(path) is not { } b) return null;
        if (b.AsSpan().IndexOf("reAL_winmm_bind"u8) < 0 && b.AsSpan().IndexOf("reAL.ini"u8) < 0) return null;
        return TextAfter(b, "reAL-version:"u8);
    }

    /// <summary>OpenAL Soft's version, or null for another file.</summary>
    public static string? OpenAlSoftVersion(string path)
    {
        if (ReadAll(path) is not { } b || b.AsSpan().IndexOf("OpenAL Soft"u8) < 0) return null;
        var v = TextAfter(b, "ALSOFT "u8);
        return v.Length > 0 ? v : null;
    }

    /// <summary>
    /// What a game has to be started with so that it runs itself. Blizzard's newer ones otherwise start Battle.net and end;
    /// they name the switch against it in their help.
    /// </summary>
    /// <param name="engines">What is set up: the wrappers for Diablo II are used only where the game draws with Glide.</param>
    public static string StartArguments(string exe, Engines engines = Engines.None) => string.Join(' ', new[]
    {
        ReadAll(exe) is { } b && b.AsSpan().IndexOf("Do not check for the presence of Blizzard Launcher"u8) >= 0 ? "-launch" : null,
        (engines & Engines.ForDiablo) != 0 ? DiabloII.GlideSwitch : null,
    }.OfType<string>());

    /// <summary>
    /// The program that has to start the game, or null if it starts by itself. Some games for Games for Windows
    /// LIVE ask the program that started them, through a pipe with its number: Universe at War otherwise only says
    /// "Game verifier failed to initialize".
    /// </summary>
    public static string? StarterOf(string exe)
    {
        var pipe = Encoding.Unicode.GetBytes(@"\\.\pipe\%08x");
        if (ReadAll(exe) is not { } game || game.AsSpan().IndexOf(pipe) < 0) return null;
        var name = Encoding.Unicode.GetBytes(Path.GetFileName(exe));
        // (the starter is the smaller one; it may lie there twice)
        return Directory.EnumerateFiles(Path.GetDirectoryName(exe)!, "*.exe").Order(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(f => ReadAll(f) is { } b && b.Length < game.Length && b.AsSpan().IndexOf(pipe) >= 0 && b.AsSpan().IndexOf(name) >= 0);
    }

    /// <summary>A few words on a DLL that is neither.</summary>
    public static string Describe(string path)
    {
        var dir = Path.GetDirectoryName(path)!;
        if (Path.GetFileName(path).Equals("dsound.dll", StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(dir, Wrappers.Dsoal))) return "DSOAL";
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            var name = $"{v.CompanyName} {v.ProductName}".Trim();
            if (name.Contains("Creative", StringComparison.OrdinalIgnoreCase)) return "Creative";
            return name.Length > 0 ? name : Texts.Mark("unknown origin");
        }
        catch (IOException) { return Texts.Mark("unknown origin"); }
    }

    public static byte[]? ReadAll(string path)
    {
        try
        {
            var f = new FileInfo(path);
            if (!f.Exists || f.Length > MaxSize) return null;
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var b = new byte[s.Length];
            s.ReadExactly(b);
            return b;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string TextAfter(byte[] b, ReadOnlySpan<byte> mark)
    {
        var at = 0;
        while (b.AsSpan(at).IndexOf(mark) is var i and >= 0)
        {
            at += i + mark.Length;
            var end = at;
            while (end < b.Length && end - at < 32 && (char.IsAsciiLetterOrDigit((char)b[end]) || b[end] is (byte)'.' or (byte)'-')) end++;
            if (end > at && char.IsAsciiDigit((char)b[at])) return Encoding.ASCII.GetString(b, at, end - at);
        }
        return "";
    }
}
