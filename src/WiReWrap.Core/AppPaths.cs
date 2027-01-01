namespace WiReWrap.Core;

/// <summary>Every place outside a game's folder that the program reads or writes.</summary>
/// <param name="known">Where Windows' own folders are; without it they lie below the first folder, so that a test never reaches the user's.</param>
public sealed class AppPaths(string dataDir, string roamingDir, Func<Environment.SpecialFolder, string>? known = null)
{
    internal string Known(Environment.SpecialFolder folder) => known?.Invoke(folder) ?? Path.Combine(dataDir, "known", folder.ToString());

    public string DataDir => dataDir;
    public string RoamingDir => roamingDir;

    /// <summary>WIREWRAP_HOME puts everything into one folder (portable use, tests).</summary>
    public static AppPaths Default()
    {
        var home = Environment.GetEnvironmentVariable("WIREWRAP_HOME");
        if (!string.IsNullOrWhiteSpace(home))
        {
            home = Path.GetFullPath(home);
            return new AppPaths(Path.Combine(home, "data"), Path.Combine(home, "roaming"), Environment.GetFolderPath);
        }
        return new AppPaths(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WiReWrap"),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath);
    }

    public string ComponentsDir => Path.Combine(DataDir, "components");
    /// <summary>WPF's own libraries, for the build that carries .NET with it.</summary>
    public string NativeDir => Path.Combine(DataDir, "native");
    /// <summary>A fixed place for the DLLs the registry points at, which must not move with a new version.</summary>
    public string RegisteredDir => Path.Combine(DataDir, "registered");
    /// <summary>Speaker decoders for OpenAL Soft that were chosen from its package.</summary>
    public string DecodersDir => Path.Combine(DataDir, "decoders");
    /// <summary>Copies of saves, made before a game loses Games for Windows LIVE.</summary>
    public string SavesDir => Path.Combine(DataDir, "saves");
    /// <summary>What OpenAL Soft and reDM write.</summary>
    public string LogsDir => Path.Combine(DataDir, "logs");
    /// <summary>What reDM has written in the last game that used it.</summary>
    public string MusicLog => Path.Combine(LogsDir, "reDM.log");
    /// <summary>The game that a second start of the program wants the first one to start.</summary>
    public string PlayFile => Path.Combine(DataDir, "play.txt");
    public string StateFile => Path.Combine(DataDir, "settings.json");
    /// <summary>The same file reAL's own configurator uses for "every game".</summary>
    public string RealIni => Path.Combine(RoamingDir, "reAL", "reAL.ini");
    public string AlsoftIni => Path.Combine(RoamingDir, "alsoft.ini");
}
