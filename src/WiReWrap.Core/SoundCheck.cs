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
    /// <summary>The log that reAL has written last for this game.</summary>
    public static string? RealFile(AppPaths paths, string exe) =>
        RealFiles(exe).Append(ChosenFile(paths, exe)).OfType<string>().Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();

    private static readonly Option LogFile = RealOptions.All.First(o => o.Key == "logfile");

    /// <summary>The place the user has chosen for the log, for this game or for all. The one for all is this game's only while its run is the last in it.</summary>
    internal static string? ChosenFile(AppPaths paths, string exe)
    {
        var own = RealOptions.OwnValue(LogFile, exe);
        if ((own ?? RealOptions.ValueFor(LogFile, paths, exe)) is not { Length: > 0 } f || Path.GetExtension(f).ToLowerInvariant() is not (".log" or ".txt")) return null;
        // (a file on another computer would send the name of the user there, and what is no log of reAL is not shown as one)
        if (f.Contains('\0') || Path.GetFullPath(f, Path.GetDirectoryName(exe)!) is var file && file.StartsWith(@"\\", StringComparison.Ordinal)) return null;
        return own is not null ? IsRealLog(file) ? file : null : RunOf(file, exe) is not null ? file : null;
    }

    /// <summary>reAL's log beside the game, and where Windows redirects an old program that may not write there.</summary>
    internal static IEnumerable<string> RealFiles(string exe)
    {
        var file = Path.Combine(Path.GetDirectoryName(exe)!, "reAL.log");
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new[] { file, GuardedFolder.Stand(file, local) }.OfType<string>().Where(File.Exists);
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
        // (a more detailed log that the user has asked for stays)
        if (engines.HasFlag(Engines.Real) && !HasRealLog(paths, exe)) v["REAL_LOG"] = "1";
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
            var text = Encoding.Latin1.GetString(MainPart(file));
            var when = File.GetLastWriteTime(file);
            return kind == ComponentKind.Real ? ParseReal(text, when) : ParseAlsoft(text, when);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The log or, of a large one, its end if the last run begins there, or else its beginning: what matters stands near the beginning of a run.</summary>
    private static byte[] MainPart(string file)
    {
        const int Most = 8 << 20;
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (s.Length > Most)
        {
            s.Position = s.Length - Most;
            var end = Part();
            if (Runs().IsMatch(Encoding.Latin1.GetString(end))) return end;
            s.Position = 0;
        }
        return Part();

        byte[] Part()
        {
            var b = new byte[Math.Min(s.Length - s.Position, Most)];
            return b[..s.ReadAtLeast(b, b.Length, false)];
        }
    }

    private static bool IsRealLog(string file)
    {
        try { return File.Exists(file) && Runs().IsMatch(Encoding.Latin1.GetString(MainPart(file))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>What reDM has written in the last run, if that was this game: there is one log for all of them.</summary>
    public static string? MusicOf(AppPaths paths, string exe) => RunOf(paths.MusicLog, exe);

    /// <summary>The last run in a log that several games write, if it was this one's.</summary>
    private static string? RunOf(string file, string exe)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var run = LastRun(IniFile.Ansi.GetString(MainPart(file)));
            return Runs().Match(run) is { Success: true } m && m.Groups[1].Value.Equals(exe, StringComparison.OrdinalIgnoreCase) ? run : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Whether reDM had to leave out sounds of instruments in the last run of this game.</summary>
    public static bool LacksInstruments(AppPaths paths, string exe) => MusicOf(paths, exe)?.Contains("synth refused a wave download") == true;

    /// <summary>
    /// Whether a log shows that reAL is loaded as the game is set up now, without reDM. A run with it says nothing about
    /// that, and nor does one before the last start.
    /// </summary>
    public static bool ShowsRealAlone(string? file, DateTime? started)
    {
        if (file is null) return false;
        try { return !(File.GetLastWriteTime(file) < started) && !WithReDm().IsMatch(LastRun(Encoding.Latin1.GetString(MainPart(file)))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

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
    [GeneratedRegex(@"\]   redm=1 ")] private static partial Regex WithReDm();
    [GeneratedRegex(@"\] EAX (\d)\.0 in use")] private static partial Regex EaxInUse();
    [GeneratedRegex(@"\] A3D: made for .*: A3D")] private static partial Regex A3dMade();
    [GeneratedRegex(@"\] WASAPI: \d+ Hz.* ch, ")] private static partial Regex DeviceOpen();
}
