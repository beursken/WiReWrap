using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace WiReWrap.Core;

/// <summary>
/// Microsoft's Visual C++ runtime, which Xidi and the renderers for Gothic need. It is fetched from Microsoft when the user wants it, and its own
/// setup installs it: that shows Microsoft's terms and asks for administrator's rights. As the file behind the address
/// changes with every version, it is known by Microsoft's signature and not by a checksum.
/// </summary>
public static class VcRuntime
{
    private static readonly string[] Files = ["vcruntime140.dll", "msvcp140.dll", "msvcp140_atomic_wait.dll", "concrt140.dll"];

    public static string Folder(Bits bits) => Environment.GetFolderPath(bits == Bits.X86 ? Environment.SpecialFolder.SystemX86 : Environment.SpecialFolder.System);
    public static string Url(Bits bits) => $"https://aka.ms/vc14/vc_redist.{NameOf(bits)}.exe";
    private static string NameOf(Bits bits) => bits == Bits.X86 ? "x86" : "x64";

    public static bool IsInstalled(Bits bits) => IsComplete(Folder(bits));
    internal static bool IsComplete(string dir) => Files.All(f => File.Exists(Path.Combine(dir, f)));

    /// <summary>The version in Windows' folder, or null where something is missing.</summary>
    public static string? Version(Bits bits)
    {
        if (!IsInstalled(bits)) return null;
        var v = FileVersionInfo.GetVersionInfo(Path.Combine(Folder(bits), Files[0]));
        return $"{v.FileMajorPart}.{v.FileMinorPart}.{v.FileBuildPart}";
    }

    /// <summary>The renderers for Gothic are built with this version, and end at once with older ones.</summary>
    private static readonly Version ForGothic = new(14, 44);

    /// <summary>The name of a chosen wrapper for which the runtime is missing or too old, or null.</summary>
    public static string? LackedBy(Engines engines, Bits bits) => LackedBy(engines, Version(bits));

    internal static string? LackedBy(Engines engines, string? version) =>
        engines.HasFlag(Engines.Xidi) && version is null ? "Xidi"
        : (engines & Engines.ForGothic) != 0 && (version is null || System.Version.Parse(version) < ForGothic) ? ComponentStore.NameOf(engines.HasFlag(Engines.Gd3d11) ? ComponentKind.Gd3d11 : ComponentKind.AltRenderer)
        : (engines & (Engines.UnrealDirect3D10 | Engines.ForDiablo)) != 0 && version is null ? ComponentStore.NameOf(engines.HasFlag(Engines.D2dx) ? ComponentKind.D2dx : engines.HasFlag(Engines.D2gl) ? ComponentKind.D2gl : ComponentKind.UnrealRenderers)
        : null;

    /// <summary>Without the runtime a game with these would not start at all.</summary>
    public static void Check(Engines engines, Bits bits)
    {
        if (LackedBy(engines, bits) is { } name) throw new UserException(Texts.F("{0} needs the current Visual C++ runtime by Microsoft ({1}). It can be installed under “Updates”.", name, NameOf(bits)));
    }

    internal static UserException Cancelled(string name, Exception? e = null) => new(Texts.F("{0}: The installation was cancelled.", name), e);

    /// <summary>Runs a setup by Microsoft, if it is one, and waits for it.</summary>
    /// <returns>Its exit code.</returns>
    internal static async Task<int> RunSetupAsync(string name, byte[] setup, string arguments)
    {
        var dir = Directory.CreateTempSubdirectory("WiReWrap-").FullName;
        var file = Path.Combine(dir, "setup.exe");
        try
        {
            await File.WriteAllBytesAsync(file, setup);
            // (kept open until the end, so that nobody can put another file there after it was checked)
            using var hold = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!IsFromMicrosoft(file)) throw new UserException(Texts.F("The downloaded setup of {0} does not carry a valid signature by Microsoft. It was thrown away.", name));
            using var p = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true })!;
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Elevation.Declined)
        {
            throw Cancelled(name, e);
        }
        finally { ErrorLog.TryDelete(dir); }
    }

    /// <summary>Whether Windows has to be restarted after this exit code, or null if it did not go well.</summary>
    internal static bool? Judge(int exitCode) => exitCode switch
    {
        0 or 1638 => false,         // (1638: a newer version is there already)
        3010 or 1641 => true,
        _ => null,
    };

    // ---------------------------------------------------------------- the signature

    internal static bool IsFromMicrosoft(string file)
    {
        if (!IsTrusted(file)) return false;
        try
        {
#pragma warning disable SYSLIB0057 // there is no other way to the certificate of a signed program
            using var c = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
#pragma warning restore SYSLIB0057
            return c.SubjectName.EnumerateRelativeDistinguishedNames()
                .Any(n => !n.HasMultipleElements && n.GetSingleElementType().Value == "2.5.4.10" && n.GetSingleElementValue() == "Microsoft Corporation");
        }
        catch (System.Security.Cryptography.CryptographicException) { return false; }
    }

    /// <summary>Whether Windows takes the signature for valid and the file for unchanged.</summary>
    private static bool IsTrusted(string file)
    {
        var info = new FileInfoData { Size = (uint)Marshal.SizeOf<FileInfoData>(), Path = file };
        var pinned = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfoData>());
        try
        {
            Marshal.StructureToPtr(info, pinned, false);
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            // no window, no question about revocation over the net, choice "file"
            var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), UiChoice = 2, UnionChoice = 1, File = pinned, StateAction = 1 };
            var result = WinVerifyTrust(-1, ref action, ref data);
            data.StateAction = 2;
            _ = WinVerifyTrust(-1, ref action, ref data);
            return result == 0;
        }
        finally
        {
            Marshal.DestroyStructure<FileInfoData>(pinned);
            Marshal.FreeHGlobal(pinned);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfoData
    {
        public uint Size;
        [MarshalAs(UnmanagedType.LPWStr)] public string Path;
        public nint Handle, KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint PolicyData, SipData;
        public uint UiChoice, RevocationChecks, UnionChoice;
        public nint File;
        public uint StateAction;
        public nint State, UrlReference;
        public uint ProviderFlags, UiContext;
        public nint SignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(nint window, ref Guid action, ref TrustData data);
}
