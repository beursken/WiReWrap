using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>Parts by Microsoft that older games ask for and that Windows no longer has by itself.</summary>
public enum OldPart { DirectX, Cpp2005, Cpp2008, Cpp2010, Cpp2012, Cpp2013, CppNow, DirectPlay }

/// <summary>
/// Tells which of them a game asks for and which are missing. They are fetched from Microsoft when the user wants them,
/// and Microsoft's own setup installs them.
/// </summary>
public static partial class OldParts
{
    private const int MaxFiles = 80;

    /// <summary>The folders of Windows to look in.</summary>
    internal sealed record Places(string System, string SideBySide)
    {
        public static Places Of(Bits bits) => new(VcRuntime.Folder(bits), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "WinSxS"));
    }

    public static string NameOf(OldPart part) => part switch
    {
        OldPart.DirectX => Texts.T("DirectX files of June 2010"),
        OldPart.DirectPlay => "DirectPlay",
        OldPart.CppNow => "Visual C++ 2015–2026",
        _ => "Visual C++ " + part.ToString()[3..],
    };

    /// <summary>Where Microsoft offers its setup. DirectPlay needs none: it is a part of Windows that is only turned off.</summary>
    internal static string? Url(OldPart part, Bits bits)
    {
        const string Files = "https://download.microsoft.com/download/";
        var x86 = bits == Bits.X86;
        return part switch
        {
            // (one setup for both kinds of programs; it fetches from Microsoft what is missing)
            OldPart.DirectX => Files + "1/7/1/1718CCC4-6315-4D8E-9543-8E28A4E18C4C/dxwebsetup.exe",
            OldPart.Cpp2005 => Files + "8/B/4/8B42259F-5D70-43F4-AC2E-4B208FD8D66A/vcredist_" + (x86 ? "x86.EXE" : "x64.EXE"),
            OldPart.Cpp2008 => Files + "5/D/8/5D8C65CB-C849-4025-8E95-C3966CAFD8AE/vcredist_" + (x86 ? "x86.exe" : "x64.exe"),
            OldPart.Cpp2010 => Files + "1/6/5/165255E7-1014-4D0A-B094-B6A430A6BFFC/vcredist_" + (x86 ? "x86.exe" : "x64.exe"),
            OldPart.Cpp2012 => Files + "1/6/B/16B06F60-3B20-4FF2-B699-5E9B7962F9AE/VSU_4/vcredist_" + (x86 ? "x86.exe" : "x64.exe"),
            OldPart.Cpp2013 => "https://aka.ms/highdpimfc2013" + (x86 ? "x86enu" : "x64enu"),
            OldPart.CppNow => VcRuntime.Url(bits),
            _ => null,
        };
    }

    // ---------------------------------------------------------------- what a game asks for

    /// <summary>The part a DLL belongs to, or null.</summary>
    internal static OldPart? PartOf(string dll) =>
        DirectXFile().IsMatch(dll) ? OldPart.DirectX
        : dll.Equals("dplayx.dll", StringComparison.OrdinalIgnoreCase) || dll.Equals("dpnet.dll", StringComparison.OrdinalIgnoreCase) ? OldPart.DirectPlay
        : CppFile().Match(dll) is { Success: true } m ? m.Groups[1].Value switch
        {
            "80" => OldPart.Cpp2005, "90" => OldPart.Cpp2008, "100" => OldPart.Cpp2010, "110" => OldPart.Cpp2012, "120" => OldPart.Cpp2013, "140" => OldPart.CppNow, _ => null,
        } : null;

    /// <summary>The parts that the program or a DLL beside it asks for and that are neither in Windows nor in the game's folder.</summary>
    public static IReadOnlyList<OldPart> Missing(string exe, Bits bits) => Missing(exe, bits, Places.Of(bits), LacksDirectPlay);

    internal static IReadOnlyList<OldPart> Missing(string exe, Bits bits, Places windows, Func<bool> isDirectPlayOff)
    {
        if (bits is not (Bits.X86 or Bits.X64)) return [];
        var dir = Path.GetDirectoryName(exe)!;
        List<string> beside;
        try { beside = [.. Directory.EnumerateFiles(dir, "*.dll").Take(MaxFiles)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        // (what the wrappers need, they say themselves; but one of the renderers for Unreal needs the old DirectX files)
        var asked = beside.Where(f => !GameAnalyzer.IsReplacement(f) || Path.GetFileName(f).Equals(UnrealEngine.Direct3D10, StringComparison.OrdinalIgnoreCase)).Prepend(exe)
            .Select(PeFile.Read).Where(p => p.Bits == bits).SelectMany(p => p.Imports).Distinct(StringComparer.OrdinalIgnoreCase);
        return [.. asked.Select(dll => (Dll: dll, Part: PartOf(dll))).Where(x => x.Part is { } part && !IsThere(x.Dll, part)).Select(x => x.Part!.Value).Distinct().Order()];

        bool IsThere(string dll, OldPart part) => File.Exists(Path.Combine(dir, dll)) || part switch
        {
            OldPart.DirectPlay => !isDirectPlayOff(),
            // (Windows keeps these two side by side, and a game may bring a folder of its own with them)
            OldPart.Cpp2005 or OldPart.Cpp2008 => Assembly(part, dll) is var name && (Directory.Exists(Path.Combine(dir, name)) || HasAssembly(windows, bits, name)),
            _ => File.Exists(Path.Combine(windows.System, dll)),
        };
    }

    private static string Assembly(OldPart part, string dll) =>
        $"Microsoft.VC{(part == OldPart.Cpp2005 ? "80" : "90")}.{dll[..3].ToLowerInvariant() switch { "mfc" => "MFC", "atl" => "ATL", "vco" => "OpenMP", _ => "CRT" }}";

    private static bool HasAssembly(Places windows, Bits bits, string name)
    {
        var start = $"{(bits == Bits.X86 ? "x86" : "amd64")}_{name}_";
        try { return Assemblies(windows.SideBySide).Any(a => a.StartsWith(start, StringComparison.OrdinalIgnoreCase)); }
        // (what cannot be told is not called missing)
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    private sealed record Seen(long At, IReadOnlyList<string> Names);
    private static Seen? _assemblies;

    /// <summary>Windows keeps tens of thousands of folders there, so it is gone through once for all questions.</summary>
    private static IReadOnlyList<string> Assemblies(string folder)
    {
        if (_assemblies is { } known && Environment.TickCount64 - known.At < 300_000 && IsWindows()) return known.Names;
        var names = Directory.EnumerateDirectories(folder, "*_microsoft.vc?0.*").Select(d => Path.GetFileName(d)).ToList();
        if (IsWindows()) _assemblies = new(Environment.TickCount64, names);
        return names;

        bool IsWindows() => folder.Equals(Places.Of(Bits.X86).SideBySide, StringComparison.OrdinalIgnoreCase);
    }

    // ---------------------------------------------------------------- what is in Windows

    /// <summary>Whether a part is there, for programs of this kind. Not for DirectPlay.</summary>
    public static bool IsInstalled(OldPart part, Bits bits) => IsInstalled(part, bits, Places.Of(bits));

    internal static bool IsInstalled(OldPart part, Bits bits, Places windows)
    {
        bool Has(string dll) => File.Exists(Path.Combine(windows.System, dll));
        return part switch
        {
            OldPart.Cpp2005 => HasAssembly(windows, bits, "Microsoft.VC80.CRT"),
            OldPart.Cpp2008 => HasAssembly(windows, bits, "Microsoft.VC90.CRT"),
            OldPart.Cpp2010 => Has("msvcr100.dll"), OldPart.Cpp2012 => Has("msvcr110.dll"), OldPart.Cpp2013 => Has("msvcr120.dll"),
            OldPart.CppNow => VcRuntime.IsComplete(windows.System),
            OldPart.DirectX => new[] { "d3dx9_24.dll", "d3dx9_43.dll", "D3DCompiler_43.dll", "XAudio2_7.dll", "xinput1_3.dll" }.All(Has),
            _ => throw new ArgumentOutOfRangeException(nameof(part)),
        };
    }

    private sealed record Answer(long At, bool IsOff);
    private static Answer? _directPlay;

    /// <summary>Windows takes a second to answer, so its answer holds for a while.</summary>
    private static bool LacksDirectPlay()
    {
        if (_directPlay is { } known && Environment.TickCount64 - known.At < 300_000) return known.IsOff;
        var isOff = IsDirectPlayOff() == true;
        _directPlay = new(Environment.TickCount64, isOff);
        return isOff;
    }

    /// <summary>Whether DirectPlay is turned off, or null where Windows does not say.</summary>
    public static bool? IsDirectPlayOff()
    {
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
            var found = locator.ConnectServer(".", @"root\cimv2").ExecQuery("SELECT InstallState FROM Win32_OptionalFeature WHERE Name = 'DirectPlay'");
            foreach (dynamic feature in found) return Convert.ToInt32(feature.InstallState) switch { 1 => false, 2 or 3 => true, _ => null };
            return null;
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            ErrorLog.Note(e, "Asking for DirectPlay");
            return null;
        }
    }

    // ---------------------------------------------------------------- installing

    /// <summary>Installs a part. Nothing is taken on trust: <see cref="Missing(string, Bits)"/> says afterwards whether it is there.</summary>
    /// <param name="setup">Microsoft's setup, or null for DirectPlay.</param>
    /// <returns>True if Windows has to be restarted.</returns>
    public static async Task<bool> InstallAsync(OldPart part, byte[]? setup)
    {
        (_directPlay, _assemblies) = (null, null);
        var code = setup is null ? await TurnOnDirectPlayAsync()
            : await VcRuntime.RunSetupAsync(NameOf(part), setup, part is OldPart.Cpp2012 or OldPart.Cpp2013 or OldPart.CppNow ? "/install /norestart" : "");
        return VcRuntime.Judge(code) ?? throw (code is 1602 or Elevation.Declined ? VcRuntime.Cancelled(NameOf(part)) : new UserException(Texts.F("Microsoft’s setup of {0} reports an error ({1}).", NameOf(part), code)));
    }

    /// <summary>The same as ticking it under "Turn Windows features on or off".</summary>
    private static async Task<int> TurnOnDirectPlayAsync()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "dism.exe"), "/Online /Enable-Feature /FeatureName:DirectPlay /All /NoRestart") { UseShellExecute = true, Verb = "runas" })!;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Elevation.Declined) { throw VcRuntime.Cancelled("DirectPlay", e); }
    }

    [GeneratedRegex(@"^(d3dx9_(2[4-9]|3\d|4[0-3])|d3dx1[01]_(3[3-9]|4[0-3])|d3dcompiler_(3[3-9]|4[0-3])|d3dcsx_4[23]|xinput1_[1-3]|x3daudio1_[0-7]|xapofx1_[1-5])\.dll$", RegexOptions.IgnoreCase)] private static partial Regex DirectXFile();
    [GeneratedRegex(@"^(?:msvcr|msvcp|mfc|atl|vcruntime|concrt|vcomp)(80|90|100|110|120|140)u?\.dll$", RegexOptions.IgnoreCase)] private static partial Regex CppFile();
}
