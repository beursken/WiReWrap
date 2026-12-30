using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace WiReWrap.Core;

/// <summary>What the program does with administrator's rights, and nothing else.</summary>
public sealed record ElevatedJob(InstallRequest? Install)
{
    /// <summary>Settings files of the wrappers, as they are to be.</summary>
    public IReadOnlyList<SettingsData> Settings { get; init; } = [];
    /// <summary>Values to change in what the game of <see cref="Exe"/> itself keeps.</summary>
    public IReadOnlyList<FixEdit> Edits { get; init; } = [];
    public string? Exe { get; init; }
    /// <summary>Names of settings files to delete beside the game of <see cref="Install"/>.</summary>
    public IReadOnlyList<string> Delete { get; init; } = [];
    public string Language { get; init; } = Texts.Current.Code;
}

/// <summary>A settings file and what is to stand in it. Without content the file goes.</summary>
public sealed record SettingsData(string Path, byte[] Data);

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

    /// <param name="settings">Settings files to write along with it, so that Windows asks only once.</param>
    /// <param name="delete">Names of settings files beside the game that go with it.</param>
    /// <param name="edits">Values to change in what the game itself keeps.</param>
    public static void Install(InstallRequest request, IReadOnlyList<OptionFile>? settings = null, IReadOnlyList<string>? delete = null, IReadOnlyList<FixEdit>? edits = null)
    {
        var (admin, own) = Split(edits ?? []);
        Explain(() => Rollback.Guard([], own, () =>
        {
            Execute(new ElevatedJob(null) { Edits = own });
            Run(new ElevatedJob(request) { Settings = [.. (settings ?? []).Select(s => new SettingsData(s.Path, s.ToBytes()))], Delete = delete ?? [], Edits = admin, Exe = request.Exe }, Path.GetDirectoryName(request.Exe)!);
        }));
    }

    /// <summary>Changes values in what a game itself keeps.</summary>
    public static void Edit(string gameFolder, IReadOnlyList<FixEdit> edits)
    {
        var (admin, own) = Split(edits);
        Explain(() => Rollback.Guard([], own, () =>
        {
            Execute(new ElevatedJob(null) { Edits = own });
            if (admin.Count > 0) Run(new ElevatedJob(null) { Edits = admin, Exe = Path.Combine(gameFolder, "game.exe") }, gameFolder);
        }));
    }

    /// <summary>What belongs to the user is written by this process: the administrator may be somebody else, with a registry and folders of their own.</summary>
    private static (IReadOnlyList<FixEdit> Admin, IReadOnlyList<FixEdit> Own) Split(IReadOnlyList<FixEdit> edits)
    {
        var admin = edits.Where(e => e.NeedsAdministrator).ToList();
        return (admin, [.. edits.Except(admin)]);
    }

    public static void SaveIni(string path, IniFile ini) => Run(new ElevatedJob(null) { Settings = [new(path, ini.ToBytes())] }, Path.GetDirectoryName(path)!);

    private static void Run(ElevatedJob job, string dir)
    {
        if (job.Settings.Count > 0) Directory.CreateDirectory(dir);
        if (job.Edits.Count == 0 && Installer.CanWrite(dir))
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
            throw new UserException(Texts.T("This needs administrator rights. Nothing was changed."), e);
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
        var settings = job.Settings.Select(s => FolderOf(s.Path)).ToList();
        var folders = new[] { game, job.Exe is { } exe ? FolderOf(exe) : null }.OfType<string>().Concat(settings);
        if (folders.Any(f => (f + "\\").StartsWith(windows, StringComparison.OrdinalIgnoreCase))
            || job.Edits.Any(e => job.Exe is null || !e.IsAllowedFor(job.Exe))
            || settings.Any(s => !(game is not null ? s.Equals(game, StringComparison.OrdinalIgnoreCase) : Directory.EnumerateFiles(s, "*.exe").Any())))
            throw new UserException(Texts.T("Administrator rights are used only in the folder of a game. Nothing was changed."));
    }

    private static void Execute(ElevatedJob job) => Explain(() =>
    {
        if (job.Delete.Any(n => !OptionFile.IsName(n)) || job.Delete.Count > 0 && job.Install is null) throw new UserException(Texts.T("Unexpected file."));
        if (job.Settings.Any(s => !OptionFile.IsName(Path.GetFileName(s.Path)))) throw new UserException(Texts.T("Unexpected file."));
        var delete = job.Delete.Select(n => Path.Combine(Path.GetDirectoryName(job.Install!.Exe)!, n)).ToList();
        IEnumerable<string> touched = [.. job.Install is { } r ? Installer.Touched(r) : [], .. delete, .. job.Settings.Select(s => s.Path)];
        Rollback.Guard(touched, job.Edits, () =>
        {
            if (job.Install is { } i) Installer.ApplySteps(i);
            foreach (var f in delete.Where(File.Exists))
            {
                Installer.Unlock(f);
                Patience.Delete(f);
            }
            foreach (var e in job.Edits) e.Write();
            foreach (var (path, content) in job.Settings)
            {
                var isLocked = new FileInfo(path) is { Exists: true, IsReadOnly: true };
                if (isLocked) Installer.Unlock(path);
                if (content.Length == 0) Patience.Delete(path);
                else
                {
                    Patience.Try(() => File.WriteAllBytes(path, content));
                    if (isLocked) File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
                }
            }
        });
    });

    /// <summary>Says what the user can do about a file that cannot be written.</summary>
    private static void Explain(Action work)
    {
        try { work(); }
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
