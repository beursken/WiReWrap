using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace WiReWrap.Core;

/// <summary>Values to change in a game's own settings file, see <see cref="EaxSwitch"/>.</summary>
public sealed record ConfigEdit(string File, Dictionary<string, string> Values);

/// <summary>What the program does with administrator's rights, and nothing else.</summary>
public sealed record ElevatedJob(InstallRequest? Install, string? IniPath, byte[]? IniData)
{
    public ConfigEdit? Config { get; init; }
    /// <summary>Names of settings files to delete beside the game of <see cref="Install"/>.</summary>
    public IReadOnlyList<string> Delete { get; init; } = [];
    public string Language { get; init; } = Texts.Current.Code;
}

/// <summary>
/// Writes into a game's folder; where that needs an administrator (Program Files), this program starts itself again
/// for that one job. The job file lies in the user's temp folder, so its hash goes on the command line and the
/// elevated process takes the file only as it was when the user agreed.
/// </summary>
public static class Elevation
{
    public const string Switch = "--job";

    /// <summary>ERROR_CANCELLED: the user has said no to administrator's rights.</summary>
    public const int Declined = 1223;

    /// <param name="settings">A settings file to write along with it, so that Windows asks only once.</param>
    /// <param name="delete">Names of settings files beside the game that go with it.</param>
    public static void Install(InstallRequest request, OptionFile? settings = null, IReadOnlyList<string>? delete = null) =>
        Run(new ElevatedJob(request, settings?.Path, settings?.ToBytes()) { Delete = delete ?? [] }, Path.GetDirectoryName(request.Exe)!);

    public static void SaveIni(string path, IniFile ini) => Run(new ElevatedJob(null, path, ini.ToBytes()), Path.GetDirectoryName(path)!);

    public static void EditConfig(ConfigEdit edit) => Run(new ElevatedJob(null, null, null) { Config = edit }, Path.GetDirectoryName(edit.File)!);

    private static void Run(ElevatedJob job, string dir)
    {
        if (job.IniPath is not null) Directory.CreateDirectory(dir);
        if (Installer.CanWrite(dir))
        {
            Execute(job);
            return;
        }
        var file = Path.Combine(Path.GetTempPath(), $"WiReWrap-{Guid.NewGuid():N}.json");
        var data = JsonSerializer.SerializeToUtf8Bytes(job);
        File.WriteAllBytes(file, data);
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true, Verb = "runas", Arguments = $"{Switch} \"{file}\" {Installer.Hash(data)}",
            })!;
            p.WaitForExit();
            // (the elevated one has told the user why; this is for the log)
            if (p.ExitCode != 0) throw new UserException(Texts.T("The change was not carried out completely."), Trouble.FromExitCode(p.ExitCode));
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Declined)
        {
            throw new UserException(Texts.T("This folder needs administrator rights. Nothing was changed."), e);
        }
        finally { ErrorLog.TryDelete(file); }
    }

    /// <summary>The elevated side.</summary>
    public static void RunJobFile(string file, string hash)
    {
        var data = File.ReadAllBytes(file);
        if (Installer.Hash(data) != hash) throw new UserException(Texts.T("The job was tampered with and is not carried out."));
        var job = JsonSerializer.Deserialize<ElevatedJob>(data)!;
        Texts.Current.Use(job.Language);
        CheckPlaces(job);
        Execute(job);
    }

    /// <summary>Administrator's rights are for the folders of games: not for Windows' own, and settings only beside a program.</summary>
    internal static void CheckPlaces(ElevatedJob job)
    {
        static string FolderOf(string file) => Path.GetDirectoryName(Path.GetFullPath(file)) ?? "";
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
        var game = job.Install is { } i ? FolderOf(i.Exe) : null;
        var settings = job.IniPath is { } ini ? FolderOf(ini) : null;
        var folders = new[] { game, settings, job.Config is { } c ? FolderOf(c.File) : null }.OfType<string>();
        if (folders.Any(f => (f + "\\").StartsWith(windows, StringComparison.OrdinalIgnoreCase))
            || settings is not null && !(game is not null ? settings.Equals(game, StringComparison.OrdinalIgnoreCase) : Directory.EnumerateFiles(settings, "*.exe").Any()))
            throw new UserException(Texts.T("Administrator rights are used only in the folder of a game. Nothing was changed."));
    }

    private static void Execute(ElevatedJob job)
    {
        try
        {
            if (job.Delete.Any(n => !OptionFile.IsName(n)) || job.Delete.Count > 0 && job.Install is null) throw new UserException(Texts.T("Unexpected file."));
            if (job.Install is { } i) Installer.Apply(i);
            foreach (var n in job.Delete)
            {
                var f = new FileInfo(Path.Combine(Path.GetDirectoryName(job.Install!.Exe)!, n));
                if (!f.Exists) continue;
                f.IsReadOnly = false;
                f.Delete();
            }
            if (job.Config is { } edit) EaxSwitch.Write(edit);
            if (job.IniPath is { } path && job.IniData is { } ini)
            {
                if (!OptionFile.IsName(Path.GetFileName(path))) throw new UserException(Texts.T("Unexpected file."));
                if (ini.Length == 0) File.Delete(path);
                else File.WriteAllBytes(path, ini);
            }
        }
        // ERROR_SHARING_VIOLATION, ERROR_USER_MAPPED_FILE
        catch (IOException e) when ((e.HResult & 0xFFFF) is 32 or 1224)
        {
            throw new UserException(Texts.T("A file is in use. Please quit the game and try again."), e);
        }
        catch (UnauthorizedAccessException e)
        {
            throw new UserException(Texts.T("Access was denied. Is the game still running, or does antivirus software block the file?"), e);
        }
    }
}
