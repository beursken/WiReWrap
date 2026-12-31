using Microsoft.Win32;

namespace WiReWrap.Core;

/// <summary>
/// reAL's two registrations that hold for more than one game: DirectSound made through COM, and reDM as DirectMusic's
/// server. Both are for this Windows user only and point at copies in a folder of their own. regsvr32 would register
/// reDM for the whole machine, but Windows lets not even administrators change its DirectMusic keys; and programs with
/// administrator's rights would load a file from there that every program of the user can replace. This way they pass it over.
/// </summary>
/// <param name="classesRoot">Where the classes of 32-bit programs are, below the key of the user.</param>
public sealed class SystemIntegration(AppPaths paths, string classesRoot = @"Software\Classes\Wow6432Node\CLSID")
{
    private const string Server = "InprocServer32";

    private sealed record Classes(string File, IReadOnlyList<(string Clsid, string Name)> All);

    // (in a folder of its own, since reDM's settings are for every reAL beside them)
    private readonly Classes _sound = new(Path.Combine(paths.RegisteredDir, "com", "dsound.dll"),
    [
        ("{3901CC3F-84B5-4FA4-BA35-AA8172B8A09B}", "DirectSound 8 (redirected to reAL)"),
        ("{47D4D946-62E8-11CF-93BC-444553540000}", "DirectSound (redirected to reAL)"),
    ]);

    // (those that reAL's DllRegisterServer names)
    private readonly Classes _music = new(Path.Combine(paths.RegisteredDir, "reDM.dll"),
    [
        ("{636B9F10-0C7D-11D1-95B2-0020AFDC7421}", "DirectMusic (reDM)"),
        ("{D2AC2892-B39B-11D1-8704-00600893B1BD}", "DirectMusicLoader (reDM)"),
        ("{D2AC2881-B39B-11D1-8704-00600893B1BD}", "DirectMusicPerformance (reDM)"),
        ("{D2AC2882-B39B-11D1-8704-00600893B1BD}", "DirectMusicSegment (reDM)"),
        ("{D2AC2884-B39B-11D1-8704-00600893B1BD}", "DirectMusicGraph (reDM)"),
        ("{D2AC288A-B39B-11D1-8704-00600893B1BD}", "DirectMusicStyle (reDM)"),
        ("{D2AC288F-B39B-11D1-8704-00600893B1BD}", "DirectMusicChordMap (reDM)"),
        ("{D2AC2890-B39B-11D1-8704-00600893B1BD}", "DirectMusicComposer (reDM)"),
        ("{79BA9E00-B6EE-11D1-86BE-00C04FBF8FEF}", "DirectMusicBand (reDM)"),
        ("{810B5013-E88D-11D2-8BC1-00600893B1B6}", "DirectMusicScript (reDM)"),
        ("{8A667154-F9CB-11D2-AD8A-0060B0575ABC}", "DirectSoundWave (reDM)"),
    ]);

    public bool ComRedirected => IsOn(_sound);
    public bool ReDmRegistered => IsOn(_music);

    /// <summary>Whether something leads to the copy made here, whether that is still there or not.</summary>
    public bool IsRedirectedHere => LeadsHere(_sound);
    public bool IsReDmHere => LeadsHere(_music);

    public void SetComRedirect(bool on, string realDsound)
    {
        if (Foreign(_sound) is { } theirs) throw new UserException(Texts.F("DirectSound over COM is already redirected to {0}. That redirection does not come from reAL and stays as it is.", theirs));
        Set(_sound, on, realDsound);
    }

    public void SetReDm(bool on, string realDsound)
    {
        if (Foreign(_music) is { } theirs) throw new UserException(Texts.F("DirectMusic is already redirected to {0}. That redirection does not come from reAL and stays as it is.", theirs));
        Set(_music, on, realDsound);
    }

    private void Set(Classes c, bool on, string realDsound)
    {
        if (!on)
        {
            Remove(c, c.All);
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(c.File)!);
        try { File.Copy(realDsound, c.File, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new UserException(Texts.F("{0} is in use. Please quit running games.", Path.GetFileName(c.File)), e); }
        if (c == _music) SeparateLog();
        foreach (var (clsid, name) in c.All)
        {
            using var k = Registry.CurrentUser.CreateSubKey($@"{classesRoot}\{clsid}");
            k.SetValue(null, name);
            using var s = k.CreateSubKey(Server);
            s.SetValue(null, c.File);
            s.SetValue("ThreadingModel", "Both");
            // (reDM hands every game that has it turned off on to this one, or to the one in Windows' folder)
            if (c == _music && OfTheMachine(clsid) is { } before && File.Exists(before) && !IsReal(before)) s.SetValue("reAL.previous", before);
        }
    }

    /// <summary>
    /// Brings the copies up to the reAL that is kept here; the registrations stay as they are. A copy that a running game
    /// uses stays for now: this is done again at the next start.
    /// </summary>
    public void Refresh(string realDsound)
    {
        foreach (var c in new[] { _sound, _music }.Where(c => File.Exists(c.File)))
            try
            {
                if (c == _music) SeparateLog();
                if (!File.ReadAllBytes(realDsound).AsSpan().SequenceEqual(FileMarks.ReadAll(c.File))) File.Copy(realDsound, c.File, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Updating " + c.File); }
    }

    private string MusicIni => Path.Combine(Path.GetDirectoryName(_music.File)!, "dsound.ini");

    /// <summary>
    /// Gives reDM a log of its own. A game that has reAL as its dsound.dll too runs two copies of it, and the one that
    /// was there first writes over the lines of the other if both use reAL.log. reAL reads a dsound.ini beside itself.
    /// </summary>
    private void SeparateLog()
    {
        // (reAL opens it by its name in the code page of Windows: where that lacks a letter, there is one log as before)
        if (IniFile.Ansi.GetString(IniFile.Ansi.GetBytes(paths.MusicLog)) != paths.MusicLog) return;
        Directory.CreateDirectory(paths.LogsDir);
        var ini = IniFile.Ansi.GetBytes($"[default]\r\nlogfile={paths.MusicLog}\r\n");
        if (!File.Exists(MusicIni) || !ini.AsSpan().SequenceEqual(FileMarks.ReadAll(MusicIni))) File.WriteAllBytes(MusicIni, ini);
    }

    /// <summary>
    /// Takes back what leads to a file that is gone: programs that ask for DirectSound or DirectMusic this way would find
    /// none at all. Says which of the two there was to take back.
    /// </summary>
    public (bool Sound, bool Music) RemoveDead()
    {
        return (IsDead(_sound), IsDead(_music));

        bool IsDead(Classes c)
        {
            if (!LeadsHere(c) || File.Exists(c.File)) return false;
            RemoveOurs(c);
            return true;
        }
    }

    /// <summary>Takes back both registrations. Only what leads here: somebody else's stays.</summary>
    public void RemoveAll()
    {
        RemoveOurs(_sound);
        RemoveOurs(_music);
    }

    private void RemoveOurs(Classes c) => Remove(c, c.All.Where(x => IsOurs(c, x.Clsid)));

    private void Remove(Classes c, IEnumerable<(string Clsid, string Name)> which)
    {
        foreach (var (clsid, _) in which.ToList()) Registry.CurrentUser.DeleteSubKeyTree($@"{classesRoot}\{clsid}", false);
        foreach (var f in new[] { c.File, c == _music ? MusicIni : null }.OfType<string>().Where(File.Exists)) ErrorLog.TryDelete(f);
    }

    // (all of them lead to one file as a rule: that is read once)
    private List<string?> Targets(Classes c) => [.. c.All.Select(x => Target(x.Clsid)).Distinct(StringComparer.OrdinalIgnoreCase)];
    private bool IsOn(Classes c) => Targets(c).All(IsReal);
    private bool LeadsHere(Classes c) => c.All.Any(x => IsOurs(c, x.Clsid));
    private bool IsOurs(Classes c, string clsid) => c.File.Equals(Target(clsid), StringComparison.OrdinalIgnoreCase);
    private string? Foreign(Classes c) => Targets(c).Find(f => f is { Length: > 0 } && (Path.IsPathFullyQualified(f) ? File.Exists(f) && !IsReal(f) : !IsReal(f)));

    private string? Target(string clsid)
    {
        using var k = Registry.CurrentUser.OpenSubKey($@"{classesRoot}\{clsid}\{Server}");
        return k?.GetValue(null) as string;
    }

    private static string? OfTheMachine(string clsid)
    {
        using var k = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\Classes\Wow6432Node\CLSID\{clsid}\{Server}");
        return k?.GetValue(null) as string;
    }

    private static bool IsReal(string? file) => file is not null && FileMarks.RealVersion(file) is not null;
}
