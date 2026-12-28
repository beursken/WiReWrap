using System.Text;

namespace WiReWrap.Core;

/// <summary>What went wrong in WiReWrap itself, for the report. It stays on this computer.</summary>
public static class ErrorLog
{
    private const int MaxSize = 200_000;
    private static readonly Lock Writing = new();

    public static string FileOf(AppPaths paths) => Path.Combine(paths.LogsDir, "WiReWrap.log");

    /// <param name="during">What was being done.</param>
    public static void Write(AppPaths paths, Exception e, string during)
    {
        // (trouble the program expects needs no trace of calls)
        var text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {during}\n{(e is UserException ? e.InnerException is { } inner ? $"{e.Message}\n{inner}" : e.Message : e)}\n\n";
        try
        {
            lock (Writing)
            {
                var file = FileOf(paths);
                Directory.CreateDirectory(paths.LogsDir);
                if (File.Exists(file) && new FileInfo(file).Length > MaxSize) Installer.WriteWhole(file, File.ReadAllText(file)[^(MaxSize / 4)..]);
                File.AppendAllText(file, text, Encoding.UTF8);
            }
        }
        // (the message itself is shown: that it cannot be noted down as well is no reason for a second one)
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
}
