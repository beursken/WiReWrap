using System.Text;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

public enum SoundState { NoSound, DeviceFailed, Plain, A3d, Eax }

/// <summary>What a game's last run looked like in the log of reAL or OpenAL Soft, the one inside DSOAL included.</summary>
/// <param name="Eax">The highest EAX version used; 0 where the log does not say (OpenAL Soft).</param>
public sealed record SoundCheck(ComponentKind Kind, SoundState State, int Eax, DateTime When)
{
    public bool IsGood => State is SoundState.Eax or SoundState.A3d;
}

public static partial class SoundLog
{
    /// <summary>reAL's log beside the game, or where Windows redirects an old program that may not write there.</summary>
    public static string? RealFile(string exe) => RealFiles(exe).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

    internal static IEnumerable<string> RealFiles(string exe)
    {
        var file = Path.Combine(Path.GetDirectoryName(exe)!, "reAL.log");
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var redirected = Path.Combine(local, "VirtualStore", file[Path.GetPathRoot(file)!.Length..]);
        return new[] { file, redirected }.Where(File.Exists);
    }

    public static string AlsoftFile(AppPaths paths, string exe) =>
        Path.Combine(paths.LogsDir, $"{Path.GetFileNameWithoutExtension(exe)}-{Installer.Hash(Encoding.UTF8.GetBytes(exe.ToUpperInvariant()))[..8]}.log");

    /// <summary>
    /// What makes them write a log for one start, without a change to the game's files. The variables are for the
    /// game's process only.
    /// </summary>
    public static Dictionary<string, string> Variables(AppPaths paths, string exe, Engines engines)
    {
        var v = new Dictionary<string, string>();
        if (engines.HasFlag(Engines.Real))
        {
            // (a more detailed log that the user has asked for stays)
            if (!HasRealLog(paths, exe)) v["REAL_LOG"] = "1";
        }
        if ((engines & (Engines.OpenAlSoft | Engines.Dsoal)) != 0)
        {
            Directory.CreateDirectory(paths.LogsDir);
            var conf = Path.Combine(paths.LogsDir, "check.ini");
            File.WriteAllText(conf, "[eax]\r\ntrace-commits=true\r\n");
            v["ALSOFT_CONF"] = conf;
            v["ALSOFT_LOGLEVEL"] = "3";
            v["ALSOFT_LOGFILE"] = AlsoftFile(paths, exe);
        }
        return v;
    }

    private static readonly Option RealLog = RealOptions.All.First(o => o.Key == "log");

    public static bool HasRealLog(AppPaths paths, string exe) => RealOptions.ValueFor(RealLog, paths, exe) is not (null or "" or "0");

    /// <summary>For a game that gets no variables: reAL is told in its settings file beside the game.</summary>
    public static void TurnRealLogOn(string exe)
    {
        var file = OptionFile.ForGame(ComponentKind.Real, exe);
        file.Set(RealLog, "1");
        file.Save();
    }

    public static SoundCheck? Read(ComponentKind kind, string? file)
    {
        if (file is null) return null;
        try
        {
            var text = Encoding.Latin1.GetString(Beginning(file));
            var when = File.GetLastWriteTime(file);
            return kind == ComponentKind.Real ? ParseReal(text, when) : ParseAlsoft(text, when);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // (what matters stands near the beginning; detailed logs grow large)
    private static byte[] Beginning(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var b = new byte[Math.Min(s.Length, 8 << 20)];
        return b[..s.ReadAtLeast(b, b.Length, false)];
    }

    /// <summary>What reDM has written in the last run, if that was this game: there is one log for all of them.</summary>
    public static string? MusicOf(AppPaths paths, string exe)
    {
        try
        {
            if (!File.Exists(paths.MusicLog)) return null;
            var run = LastRun(IniFile.Ansi.GetString(Beginning(paths.MusicLog)));
            return Runs().Match(run) is { Success: true } m && m.Groups[1].Value.Equals(exe, StringComparison.OrdinalIgnoreCase) ? run : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Whether reDM had to leave out sounds of instruments in the last run of this game.</summary>
    public static bool LacksInstruments(AppPaths paths, string exe) => MusicOf(paths, exe)?.Contains("synth refused a wave download") == true;

    /// <summary>
    /// Takes the last logs of reAL away before a start; reAL alone begins its log anew each time. With reDM in the game it does not: the second copy in
    /// a process always adds to the file.
    /// </summary>
    public static void StartAfresh(AppPaths paths, string exe)
    {
        foreach (var file in RealFiles(exe).Append(paths.MusicLog).Where(File.Exists))
            try { File.Delete(file); }
            // (the game may be running already, or reAL may not write there either)
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The part of reAL's log that the last process has written, with one copy of reAL in it or with two.</summary>
    internal static string LastRun(string text)
    {
        var runs = Runs().Matches(text);
        if (runs.Count < 2) return text;
        var i = runs.Count - 1;
        for (var last = Process(i); last is not null && i > 0 && Process(i - 1) == last;) i--;
        return text[runs[i].Index..];

        string? Process(int run) => ProcessId().Match(text[runs[run].Index..(run + 1 < runs.Count ? runs[run + 1].Index : text.Length)]) is { Success: true } m ? m.Groups[1].Value : null;
    }

    internal static SoundCheck? ParseReal(string text, DateTime when)
    {
        if (!text.Contains(" loaded into ")) return null;
        text = LastRun(text);
        var eax = EaxInUse().Matches(text).Select(m => int.Parse(m.Groups[1].Value)).DefaultIfEmpty().Max();
        var state = eax > 0 ? SoundState.Eax
            : A3dMade().IsMatch(text) ? SoundState.A3d
            : DeviceOpen().IsMatch(text) ? SoundState.Plain
            : text.Contains("device init failed") ? SoundState.DeviceFailed : SoundState.NoSound;
        return new SoundCheck(ComponentKind.Real, state, eax, when);
    }

    internal static SoundCheck? ParseAlsoft(string text, DateTime when)
    {
        if (!text.Contains("Initializing library v")) return null;
        var state = text.Contains("Reverb commit:") ? SoundState.Eax : text.Contains("Post-start:") ? SoundState.Plain : SoundState.NoSound;
        return new SoundCheck(ComponentKind.OpenAlSoft, state, 0, when);
    }

    [GeneratedRegex(@"^\[ *\d+ \w+\] reAL .* loaded into ([^\r\n]+)", RegexOptions.Multiline)] private static partial Regex Runs();
    [GeneratedRegex(@"\]   module: .* \(pid (\d+)\)")] private static partial Regex ProcessId();
    [GeneratedRegex(@"\] EAX (\d)\.0 in use")] private static partial Regex EaxInUse();
    [GeneratedRegex(@"\] A3D: made for .*: A3D")] private static partial Regex A3dMade();
    [GeneratedRegex(@"\] WASAPI: \d+ Hz.* ch, ")] private static partial Regex DeviceOpen();
}
