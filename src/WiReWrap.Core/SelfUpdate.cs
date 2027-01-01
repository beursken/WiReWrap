using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>What this build of WiReWrap knows about itself.</summary>
/// <param name="Repository">"owner/name" on GitHub, or empty in a build that was not made there.</param>
/// <param name="Standalone">Whether it carries .NET with it.</param>
public sealed partial record AppBuild(string Repository, bool Standalone, string Version, string Exe)
{
    public bool IsBeta => Version.Contains('-');

    /// <summary>winget keeps the program in a folder of its own, and neither updates nor removes a file that was exchanged there.</summary>
    public bool IsFromWinget => Exe.Contains(@"\WinGet\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Only a published build is one file that can be exchanged, and only it knows where new ones appear.</summary>
    public bool CanUpdate => IsRepository().IsMatch(Repository) && !Path.GetFileName(Exe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase)
        && File.Exists(Exe) && !File.Exists(Path.ChangeExtension(Exe, ".dll"));

    public string AssetOf(string version) => $"WiReWrap-{version}-win-x64{(Standalone ? "-standalone" : "")}.zip";

    /// <summary>The form in which somebody can say how a game works. Nothing is sent before it is submitted there.</summary>
    public string FeedbackUrl(string game, string versions) =>
        $"https://github.com/{Repository}/issues/new?template=configuration.yml&title={Uri.EscapeDataString(game)}&game={Uri.EscapeDataString(game)}&versions={Uri.EscapeDataString(versions)}";

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9._-]+$")] private static partial Regex IsRepository();
}

/// <summary>
/// Exchanges the program file while it runs: Windows does not let a running program be overwritten, but it lets it be
/// renamed. The old file goes at the next start.
/// </summary>
public static class SelfUpdate
{
    private const string New = ".new", Old = ".old";

    public static void Replace(string exe, byte[] data)
    {
        if (!Installer.CanWrite(Path.GetDirectoryName(exe)!))
            throw new UserException(Texts.T("WiReWrap may not write into its own folder. Please download the new version from its page and replace the file yourself."));
        string fresh = exe + New, old = exe + Old;
        try
        {
            ComponentStore.Guard(Path.GetFileName(exe), () => Installer.WriteWhole(fresh, s => s.Write(data)));
            if (PeFile.Read(fresh).Bits != Bits.X64) throw new UserException(Texts.F("The package {0} lacks {1}.", "WiReWrap", "WiReWrap.exe"));
            File.Move(exe, old, true);
            try { File.Move(fresh, exe); }
            catch
            {
                File.Move(old, exe);
                throw;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new UserException(Texts.T("The program file could not be replaced. Is WiReWrap open a second time?"), e);
        }
        finally { Delete(fresh); }
    }

    /// <summary>Takes away what an update has left. The old program may still be about to end.</summary>
    public static async Task CleanUpAsync(string exe)
    {
        for (var tries = 0; tries < 20 && !Delete(exe + Old); tries++) await Task.Delay(500);
    }

    private static bool Delete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
