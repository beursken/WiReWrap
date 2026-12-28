using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace WiReWrap.Core;

/// <summary>
/// Microsoft's Visual C++ runtime, which Xidi needs. It is fetched from Microsoft when the user wants it, and its own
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

    /// <summary>Without the runtime a game with Xidi would not start at all.</summary>
    public static void Check(Bits bits)
    {
        if (!IsInstalled(bits)) throw new UserException(Texts.F("Xidi needs the Visual C++ runtime by Microsoft ({0}). It can be installed under “Updates”.", NameOf(bits)));
    }

    /// <summary>Runs Microsoft's setup and waits for it.</summary>
    /// <returns>True if Windows has to be restarted.</returns>
    public static async Task<bool> InstallAsync(Bits bits, byte[] setup, CancellationToken stop = default)
    {
        var dir = Directory.CreateTempSubdirectory("WiReWrap-").FullName;
        var file = Path.Combine(dir, $"vc_redist.{NameOf(bits)}.exe");
        try
        {
            await File.WriteAllBytesAsync(file, setup, stop);
            // (kept open until the end, so that nobody can put another file there after it was checked)
            using var hold = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!IsFromMicrosoft(file)) throw new UserException(Texts.T("The downloaded runtime does not carry a valid signature by Microsoft. It was thrown away."));
            using var p = Process.Start(new ProcessStartInfo(file, "/install /norestart") { UseShellExecute = true })!;
            await p.WaitForExitAsync(stop);
            return Judge(p.ExitCode) ?? throw new UserException(p.ExitCode is 1602 or Elevation.Declined
                ? Texts.T("The installation of the Visual C++ runtime was cancelled.")
                : Texts.F("Microsoft’s setup reports an error ({0}). The Visual C++ runtime was not installed.", p.ExitCode));
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Elevation.Declined)
        {
            throw new UserException(Texts.T("The installation of the Visual C++ runtime was cancelled."), e);
        }
        finally
        {
            try { Directory.Delete(dir, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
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
