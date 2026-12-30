using System.Text;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

namespace WiReWrap.Core;

/// <summary>A log that belongs to a game.</summary>
/// <param name="Source">Who writes it; null for the game itself.</param>
/// <param name="IsMusic">Whether it is the one of reDM, the part of reAL that plays the music.</param>
public sealed record GameLog(ComponentKind? Source, string File, long Size, DateTime When, bool IsMusic = false);

/// <summary>The logs of a game: those of what is set up for it, and its own beside the program.</summary>
public static partial class GameLogs
{
    private const int MaxOwn = 20;

    public static IReadOnlyList<GameLog> Find(AppPaths paths, string exe, string? desktop = null)
    {
        var dir = Path.GetDirectoryName(exe)!;
        desktop ??= Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var logs = new List<(ComponentKind? Source, string File)>();
        logs.AddRange(SoundLog.RealFiles(exe).Select(f => ((ComponentKind?)ComponentKind.Real, f)));
        if (OwnRealLog(exe) is { } own) logs.Add((ComponentKind.Real, own));
        if (SoundLog.IsMusicOf(paths, exe)) logs.Add((ComponentKind.Real, paths.MusicLog));
        logs.Add((ComponentKind.OpenAlSoft, SoundLog.AlsoftFile(paths, exe)));
        // Xidi names its log after the program and the number of the process: Xidi.dinput8_game_1234.log
        var xidi = new Regex($@"^Xidi(\.\w+)?_{Regex.Escape(Path.GetFileNameWithoutExtension(exe))}(\.exe)?_\d+\.log$", RegexOptions.IgnoreCase);
        logs.AddRange(Files(desktop, "Xidi*.log").Where(f => xidi.IsMatch(Path.GetFileName(f))).Select(f => ((ComponentKind?)ComponentKind.Xidi, f)));
        logs.AddRange(Files(dir, "dxwnd*.log").Where(f => DxWndLog().IsMatch(Path.GetFileName(f))).Select(f => ((ComponentKind?)ComponentKind.DxWnd, f)));
        logs.Add((ComponentKind.DxWrapper, Path.Combine(dir, $"dxwrapper-{Path.GetFileNameWithoutExtension(exe)}.log")));
        // (dinputto8 writes under its own DLL's name)
        logs.Add((ComponentKind.DInputTo8, Path.Combine(dir, "dinput.log")));
        // (some uninstallers read what the setup has written down)
        logs.AddRange(Files(dir, "*.log").Where(f => !SetupLog().IsMatch(Path.GetFileName(f))).Take(MaxOwn).Select(f => ((ComponentKind?)null, f)));
        return [.. logs.DistinctBy(l => l.File.ToUpperInvariant()).Select(l => (l.Source, Info: new FileInfo(l.File))).Where(l => l.Info.Exists)
            .Select(l => new GameLog(l.Source, l.Info.FullName, l.Info.Length, l.Info.LastWriteTime, l.Info.FullName == paths.MusicLog))];
    }

    /// <summary>The place the user has chosen for this game's log of reAL.</summary>
    private static string? OwnRealLog(string exe) =>
        OptionFile.ForGame(ComponentKind.Real, exe).Get(RealOptions.All.First(o => o.Key == "logfile")) is { Length: > 0 } f && Path.GetExtension(f).ToLowerInvariant() is ".log" or ".txt"
            ? Path.GetFullPath(f, Path.GetDirectoryName(exe)!) : null;

    private static IEnumerable<string> Files(string dir, string pattern)
    {
        try { return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The lines of a log, or null where it cannot be read or is huge.</summary>
    public static string[]? Lines(string file)
    {
        if (FileMarks.ReadAll(file) is not { } b) return null;
        string text;
        if (b is [0xFF, 0xFE, ..]) text = Encoding.Unicode.GetString(b, 2, b.Length - 2);
        // (names with umlauts are only found again if they are read correctly)
        else
            try { text = new UTF8Encoding(false, true).GetString(b).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { text = Encoding.Latin1.GetString(b); }
        return [.. text.Split('\n').Select(l => l.TrimEnd('\r'))];
    }

    /// <summary>Puts a log into the recycle bin.</summary>
    public static void Delete(string file)
    {
        if (!File.Exists(file)) return;
        try
        {
            // (asked first: the shell would open a window of its own if the file is in use)
            using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Delete)) { }
            FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new UserException(Texts.F("{0} could not be deleted. Is the game still running?", Path.GetFileName(file)), e);
        }
    }

    [GeneratedRegex(@"^dxwnd(\.0|\(\d+\))?\.log$", RegexOptions.IgnoreCase)] private static partial Regex DxWndLog();
    [GeneratedRegex(@"inst|setup", RegexOptions.IgnoreCase)] private static partial Regex SetupLog();
}
