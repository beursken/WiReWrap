using System.Text;

namespace WiReWrap.Core;

/// <summary>What went wrong in WiReWrap itself, for the report. It stays on this computer.</summary>
public static class ErrorLog
{
    private const int MaxSize = 200_000;
    private static readonly Lock Writing = new();
    private static (string Text, DateTime At) _last;

    /// <summary>Where <see cref="Note"/> writes. Nowhere in tests, and not with administrator's rights: the folder is the user's.</summary>
    public static AppPaths? Place { get; set; }

    public static string FileOf(AppPaths paths) => Path.Combine(paths.LogsDir, "WiReWrap.log");

    /// <param name="during">What was being done.</param>
    public static void Write(AppPaths paths, Exception e, string during)
    {
        // (trouble the program expects needs no trace of calls)
        var text = $"{during}\n{(e is UserException ? e.InnerException is { } inner ? $"{e.Message}\n{inner}" : e.Message : e)}\n\n";
        try
        {
            lock (Writing)
            {
                // (what happens again every other second stands here once a minute)
                var file = FileOf(paths);
                if (_last.Text == file + text && DateTime.Now - _last.At < TimeSpan.FromMinutes(1)) return;
                _last = (file + text, DateTime.Now);
                Directory.CreateDirectory(paths.LogsDir);
                if (File.Exists(file) && new FileInfo(file).Length > MaxSize) Installer.WriteWhole(file, File.ReadAllText(file)[^(MaxSize / 4)..]);
                File.AppendAllText(file, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}", Encoding.UTF8);
            }
        }
        // (the message itself is shown: that it cannot be noted down as well is no reason for a second one)
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Notes down trouble that the program gets over by itself, so that nobody is told.</summary>
    public static void Note(Exception e, string during)
    {
        if (Place is { } paths) Write(paths, e, during);
    }

    /// <summary>Clears something away. If that fails, it stays for the next time.</summary>
    internal static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, true);
            else File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Note(e, "Deleting " + path); }
    }
}
