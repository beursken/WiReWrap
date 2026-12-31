using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace WiReWrap.Core;

/// <param name="Vulkan64">The version its driver brings for 64-bit programs, or null where there is none.</param>
/// <param name="Memory">In bytes, 0 where it does not say.</param>
public sealed record GraphicsCard(string Name, string Driver, long Memory, Version? Vulkan64, Version? Vulkan32);

public sealed record Screen(string Name, int Width, int Height, double Hertz, bool CanHdr, bool HdrOn);

/// <summary>What Windows plays sound through at the moment, as it is set up there.</summary>
/// <param name="Channels">What programs can play, which may be more than the line itself has: DTS and Dolby Digital send 5.1 as if it were stereo.</param>
public sealed record SoundOutput(string Name, int Channels, int Rate, bool IsHeadphones)
{
    /// <summary>How the sound is packed on its way to the receiver, or null.</summary>
    public string? Encoding { get; init; }
}

/// <summary>An older part by Microsoft, and for which kinds of programs it is installed.</summary>
public sealed record InstalledPart(OldPart Part, bool X86, bool X64);

/// <summary>What this computer has, as far as it decides what the wrappers can do. It is only read, never changed.</summary>
public sealed record Computer
{
    public string Windows { get; init; } = "";
    public string Processor { get; init; } = "";
    public int Threads { get; init; }
    public long Memory { get; init; }
    public IReadOnlyList<GraphicsCard> Cards { get; init; } = [];
    /// <summary>The highest feature level of Direct3D 11 and 12, or null where it cannot be told.</summary>
    public Version? Direct3D { get; init; }
    public IReadOnlyList<Screen> Screens { get; init; } = [];
    /// <summary>Null where nothing can play sound.</summary>
    public SoundOutput? Sound { get; init; }
    /// <summary>Whether the sound could be asked for at all.</summary>
    public bool KnowsSound { get; init; }
    public IReadOnlyList<InstalledPart> Parts { get; init; } = [];
    /// <summary>Controllers that answer as Xbox controllers.</summary>
    public int Controllers { get; init; }

    public bool CanHdr => Screens.Any(s => s.CanHdr);
    public bool HdrOn => Screens.Any(s => s.HdrOn);
    public Version? Vulkan(Bits bits) => Cards.Select(c => bits == Bits.X86 ? c.Vulkan32 : c.Vulkan64).Max();

    /// <param name="before">What was read earlier: the parts that do not change while Windows runs are taken from it.</param>
    public static Computer Read(Computer? before = null)
    {
        var pc = before ?? new Computer
        {
            Windows = Try(ReadWindows, ""), Processor = Try(ReadProcessor, ""), Threads = Environment.ProcessorCount, Memory = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes,
            Cards = Try(ReadCards, []), Direct3D = Try(ReadDirect3D, null),
        };
        var (knows, sound) = Try(() => (true, ReadSound()), (false, null));
        return pc with { Screens = Try(ReadScreens, []), KnowsSound = knows, Sound = sound, Controllers = Try(ReadControllers, 0), Parts = Try(ReadParts, []) };
    }

    private static IReadOnlyList<InstalledPart> ReadParts() =>
        [.. Enum.GetValues<OldPart>().Where(p => p != OldPart.DirectPlay).Select(p => new InstalledPart(p, OldParts.IsInstalled(p, Bits.X86), OldParts.IsInstalled(p, Bits.X64)))];

    /// <summary>What cannot be told is left open: it must not stop anything.</summary>
    private static T Try<T>(Func<T> read, T otherwise)
    {
        try { return read(); }
        catch (Exception e) when (e is COMException or Win32Exception or DllNotFoundException or EntryPointNotFoundException or IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidCastException)
        {
            ErrorLog.Note(e, "Reading what this computer has");
            return otherwise;
        }
    }

    // ---------------------------------------------------------------- Windows and the processor

    private static string ReadWindows()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        var build = Environment.OSVersion.Version.Build;
        // (Windows 11 still calls itself 10 there)
        var name = k?.GetValue("ProductName") as string ?? "Windows";
        if (build >= 22000) name = name.Replace("Windows 10", "Windows 11");
        return $"{name} {k?.GetValue("DisplayVersion")} ({build}.{k?.GetValue("UBR")})";
    }

    private static string ReadProcessor()
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (k?.GetValue("ProcessorNameString") as string ?? "").Trim();
    }

    // ---------------------------------------------------------------- the graphics card

    private static IReadOnlyList<GraphicsCard> ReadCards()
    {
        // (the registry also keeps cards that were taken out)
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var d = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        for (var i = 0; EnumDisplayDevices(null, i, ref d, 0); i++) present.Add(d.Text);

        var all = new List<GraphicsCard>();
        using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
        foreach (var n in k?.GetSubKeyNames().Where(n => n.All(char.IsAsciiDigit)) ?? [])
        {
            using var card = k!.OpenSubKey(n);
            // (a program can bring a screen that does not exist: it is no card)
            if (card?.GetValue("DriverDesc") is not string name || card.GetValue("MatchingDeviceId") is string id && id.StartsWith("root", StringComparison.OrdinalIgnoreCase)) continue;
            all.Add(new(name, card.GetValue("DriverVersion") as string ?? "", card.GetValue("HardwareInformation.qwMemorySize") is long m ? m : 0,
                VulkanOf(card.GetValue("VulkanDriverName"), Bits.X64), VulkanOf(card.GetValue("VulkanDriverNameWoW"), Bits.X86)));
        }
        return [.. (all.Any(c => present.Contains(c.Name)) ? all.Where(c => present.Contains(c.Name)) : all).Distinct()];
    }

    // (without the library that hands the calls on, a driver alone is of no use)
    private static Version? VulkanOf(object? names, Bits bits) => !File.Exists(Path.Combine(VcRuntime.Folder(bits), "vulkan-1.dll")) ? null
        : (names switch { string s => [s], string[] all => all, _ => [] }).Select(VulkanIn).Max();

    /// <summary>The version in the description that comes with a Vulkan driver. The driver itself is not loaded for that.</summary>
    internal static Version? VulkanIn(string file)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            return Version.TryParse(doc.RootElement.GetProperty("ICD").GetProperty("api_version").GetString(), out var v) ? v : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    private static Version? ReadDirect3D()
    {
        int[] levels = [0xc100, 0xc000, 0xb100, 0xb000, 0xa100, 0xa000, 0x9300, 0x9200, 0x9100];
        const int hardware = 1, sdk = 7;
        return D3D11CreateDevice(0, hardware, 0, 0, levels, levels.Length, sdk, 0, out var level, 0) >= 0 ? new Version(level >> 12, level >> 8 & 15) : null;
    }

    // ---------------------------------------------------------------- the screens

    private static List<Screen> ReadScreens()
    {
        const int onlyActive = 2, pathSize = 72, modeSize = 64;
        byte[] paths, modes;
        int pathCount, modeCount, error;
        do
        {
            Check(GetDisplayConfigBufferSizes(onlyActive, out pathCount, out modeCount));
            (paths, modes) = (new byte[pathCount * pathSize], new byte[modeCount * modeSize]);
            error = QueryDisplayConfig(onlyActive, ref pathCount, paths, ref modeCount, modes, 0);
        }
        // (a screen has come in between: ERROR_INSUFFICIENT_BUFFER)
        while (error == 122);
        Check(error);

        var screens = new List<Screen>();
        for (var i = 0; i < pathCount; i++)
        {
            var path = paths.AsSpan(i * pathSize, pathSize);
            int At(int offset) => BitConverter.ToInt32(paths, i * pathSize + offset);
            var mode = At(12) * modeSize;
            var (width, height) = mode >= 0 && mode + modeSize <= modes.Length ? (BitConverter.ToInt32(modes, mode + 16), BitConverter.ToInt32(modes, mode + 20)) : (0, 0);
            var hertz = At(52) > 0 ? (double)(uint)At(48) / At(52) : 0;

            byte[]? Ask(int type, int size)
            {
                var b = new byte[size];
                BitConverter.TryWriteBytes(b, type);
                BitConverter.TryWriteBytes(b.AsSpan(4), size);
                paths.AsSpan(i * pathSize + 20, 12).CopyTo(b.AsSpan(8));
                return DisplayConfigGetDeviceInfo(b) == 0 ? b : null;
            }
            var name = Ask(2, 420) is { } n ? Encoding.Unicode.GetString(n, 36, 128).Split('\0')[0] : "";
            // (since Windows 11 24H2 HDR is told apart from mere colour management)
            var (can, on) = Ask(15, 36) is { } two ? ((two[20] & 16) != 0, BitConverter.ToInt32(two, 32) == 2) : Ask(9, 32) is { } one ? ((one[20] & 1) != 0 && (one[20] & 4) == 0, (one[20] & 2) != 0 && (one[20] & 4) == 0) : (false, false);
            screens.Add(new(name, width, height, hertz, can, on));
        }
        return screens;
    }

    private static void Check(int error)
    {
        if (error != 0) throw new Win32Exception(error);
    }

    // ---------------------------------------------------------------- the sound

    private static SoundOutput? ReadSound()
    {
        var all = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        // (E_NOTFOUND: there is none)
        var error = all.GetDefaultAudioEndpoint(0, 0, out var device);
        if (error == unchecked((int)0x80070490)) return null;
        Marshal.ThrowExceptionForHR(error);
        Marshal.ThrowExceptionForHR(device.OpenPropertyStore(0, out var store));
        var name = Read(store, new("a45c254e-df1c-4efd-8020-67d146a850e0"), 14, v => v.Type == 31 ? Marshal.PtrToStringUni(v.Value) : null);
        var form = Read(store, new("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0, v => v.Type == 19 ? (int)v.Value : 0);
        var line = Read(store, new("f19f064d-082c-4e27-bc73-6882a1bb8e4c"), 0, v => v.Type == 65 ? Copy(v.Data, (int)v.Value) : []);
        // (3: headphones, 5: headset)
        return Describe(name ?? "", form is 3 or 5, line, Try(() => ReadMix(device), []));
    }

    /// <param name="line">The format that goes to the device.</param>
    /// <param name="mix">The format in which Windows takes the sound of the programs; empty where it cannot be asked for.</param>
    internal static SoundOutput Describe(string name, bool isHeadphones, byte[] line, byte[] mix)
    {
        var format = mix.Length >= 16 ? mix : line;
        var (channels, rate) = format.Length >= 16 ? (BitConverter.ToInt16(format, 2), BitConverter.ToInt32(format, 4)) : ((short)0, 0);
        // (the kind stands at the start of the GUID of an extended format)
        var kind = line.Length >= 40 && BitConverter.ToUInt16(line) == 0xfffe ? BitConverter.ToInt32(line, 24) : 0;
        return new(name, channels, rate, isHeadphones) { Encoding = kind switch { 8 => "DTS", 0x92 => "Dolby Digital", _ => null } };
    }

    private static byte[] ReadMix(IMMDevice device)
    {
        var id = typeof(IAudioClient).GUID;
        const int inProcess = 1;
        Marshal.ThrowExceptionForHR(device.Activate(ref id, inProcess, 0, out var client));
        Marshal.ThrowExceptionForHR(((IAudioClient)client).GetMixFormat(out var format));
        // (its last field says how much follows)
        try { return Copy(format, 18 + Marshal.ReadInt16(format, 16)); }
        finally { Marshal.FreeCoTaskMem(format); }
    }

    internal static byte[] Copy(nint from, int size)
    {
        // (a driver may leave the format out)
        if (from == 0 || size <= 0) return [];
        var b = new byte[size];
        Marshal.Copy(from, b, 0, size);
        return b;
    }

    private static T Read<T>(IPropertyStore store, Guid group, int id, Func<PropVariant, T> take)
    {
        var key = new PropertyKey { Group = group, Id = id };
        Marshal.ThrowExceptionForHR(store.GetValue(ref key, out var v));
        try { return take(v); }
        finally { _ = PropVariantClear(ref v); }
    }

    private static int ReadControllers() => Enumerable.Range(0, 4).Count(i => XInputGetState(i, new byte[16]) == 0);

    // ---------------------------------------------------------------- Windows' side

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public int State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Group; public int Id; }

    // (a blob has its length first and then, after a gap in 64-bit programs, its address)
    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant { public short Type; public short A, B, C; public nint Value; public nint Data; }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid id, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioClient
    {
        void Initialize();
        void GetBufferSize();
        void GetStreamLatency();
        void GetCurrentPadding();
        void IsFormatSupported();
        [PreserveSig] int GetMixFormat(out nint format);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool EnumDisplayDevices(string? device, int index, ref DisplayDevice found, int flags);
    [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int GetDisplayConfigBufferSizes(int flags, out int paths, out int modes);
    [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int QueryDisplayConfig(int flags, ref int pathCount, byte[] paths, ref int modeCount, byte[] modes, nint topology);
    [DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] packet);
    [DllImport("d3d11.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int D3D11CreateDevice(nint adapter, int driver, nint software, int flags, int[] levels, int levelCount, int sdk, nint device, out int level, nint context);
    [DllImport("ole32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int PropVariantClear(ref PropVariant value);
    [DllImport("xinput1_4.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int XInputGetState(int index, [Out] byte[] state);
}
