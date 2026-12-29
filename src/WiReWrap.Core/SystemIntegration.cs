using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;

namespace WiReWrap.Core;

/// <summary>
/// reAL's two registrations that hold for more than one game: DirectSound made through COM (this Windows user), and
/// reDM as DirectMusic's server (the machine, through regsvr32). Both point at copies in a folder of their own.
/// </summary>
public sealed class SystemIntegration(AppPaths paths, string classesRoot = @"Software\Classes\Wow6432Node\CLSID")
{
    private static readonly (string Clsid, string Name)[] Classes =
    [
        ("{3901CC3F-84B5-4FA4-BA35-AA8172B8A09B}", "DirectSound 8 (redirected to reAL)"),
        ("{47D4D946-62E8-11CF-93BC-444553540000}", "DirectSound (redirected to reAL)"),
    ];

    private string Dsound => Path.Combine(paths.RegisteredDir, "dsound.dll");
    private string ReDm => Path.Combine(paths.RegisteredDir, "reDM.dll");

    public bool ComRedirected => Classes.All(c => IsReal(Target(c.Clsid)));
    public bool ReDmRegistered => File.Exists(ReDm);

    public void SetComRedirect(bool on, string realDsound)
    {
        foreach (var (clsid, _) in Classes)
        {
            // somebody else's redirect is theirs
            if (Target(clsid) is { } now && File.Exists(now) && !IsReal(now))
                throw new UserException(Texts.F("DirectSound over COM is already redirected to {0}. That redirection does not come from reAL and stays as it is.", now));
        }
        if (on) CopyTo(realDsound, Dsound);
        foreach (var (clsid, name) in Classes)
        {
            var key = $@"{classesRoot}\{clsid}";
            if (!on)
            {
                Registry.CurrentUser.DeleteSubKeyTree(key, false);
                continue;
            }
            using var k = Registry.CurrentUser.CreateSubKey(key);
            k.SetValue(null, name);
            using var s = k.CreateSubKey("InprocServer32");
            s.SetValue(null, Dsound);
            s.SetValue("ThreadingModel", "Both");
        }
        if (!on) ErrorLog.TryDelete(Dsound);
    }

    public void SetReDm(bool on, string realDsound)
    {
        if (on) CopyTo(realDsound, ReDm);
        else if (!File.Exists(ReDm)) return;
        try
        {
            var regsvr = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "regsvr32.exe");
            using var p = Process.Start(new ProcessStartInfo(regsvr)
            {
                UseShellExecute = true, Verb = "runas", Arguments = $"/s {(on ? "" : "/u ")}\"{ReDm}\"",
            })!;
            p.WaitForExit();
            if (p.ExitCode != 0)
            {
                if (on) ErrorLog.TryDelete(ReDm);
                throw new UserException(Texts.F("regsvr32 reports error {0}.", p.ExitCode));
            }
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Elevation.Declined)
        {
            if (on) ErrorLog.TryDelete(ReDm);
            throw new UserException(Texts.T("This is not possible without administrator rights. Nothing was changed."), e);
        }
        if (!on) ErrorLog.TryDelete(ReDm);
    }

    /// <summary>Brings the registered copies up to a new version; the registrations themselves stay as they are.</summary>
    public void Refresh(string realDsound)
    {
        foreach (var file in new[] { Dsound, ReDm })
            if (File.Exists(file)) CopyTo(realDsound, file);
    }

    /// <summary>Whether DirectSound over COM leads to the copy made here, whether that is still there or not.</summary>
    public bool IsRedirectedHere => Classes.Any(c => LeadsHere(c.Clsid));

    private bool LeadsHere(string clsid) => Dsound.Equals(Target(clsid), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Takes the redirection back if its file is gone: programs that open DirectSound this way would find none at all.
    /// True if there was something to take back.
    /// </summary>
    public bool RemoveDeadRedirect()
    {
        if (!IsRedirectedHere || File.Exists(Dsound)) return false;
        RemoveRedirect();
        return true;
    }

    /// <summary>Takes back only what leads here; somebody else's redirection stays.</summary>
    private void RemoveRedirect()
    {
        foreach (var (clsid, _) in Classes.Where(c => LeadsHere(c.Clsid))) Registry.CurrentUser.DeleteSubKeyTree($@"{classesRoot}\{clsid}", false);
        ErrorLog.TryDelete(Dsound);
    }

    /// <summary>Takes back both registrations.</summary>
    public void RemoveAll()
    {
        if (IsRedirectedHere) RemoveRedirect();
        SetReDm(false, "");
    }

    private string? Target(string clsid)
    {
        using var k = Registry.CurrentUser.OpenSubKey($@"{classesRoot}\{clsid}\InprocServer32");
        return k?.GetValue(null) as string;
    }

    private static bool IsReal(string? file) => file is not null && FileMarks.RealVersion(file) is not null;

    private static void CopyTo(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        try { File.Copy(from, to, true); }
        catch (IOException e) { throw new UserException(Texts.F("{0} is in use. Please quit running games.", Path.GetFileName(to)), e); }
    }
}
