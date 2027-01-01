using System.Buffers;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>What goes into a game's folder.</summary>
[Flags]
public enum Engines
{
    None = 0,
    /// <summary>reAL's dsound.dll, for DirectSound3D and EAX 1 to 4 (32-bit games).</summary>
    Real = 1,
    /// <summary>reAL's winmm.dll beside it, for waveOut and A3D.</summary>
    RealWinmm = 2,
    /// <summary>OpenAL Soft as the game's OpenAL32.dll, for OpenAL games and EAX up to 5 (32 and 64-bit).</summary>
    OpenAlSoft = 4,
    /// <summary>dgVoodoo 2 in place of DirectDraw and Direct3D 1 to 7.</summary>
    DgDirectDraw = 8,
    DgDirect3D8 = 16,
    DgDirect3D9 = 32,
    DgGlide = 64,
    /// <summary>dinputto8: DirectInput 1 to 7 on DirectInput 8.</summary>
    DInputTo8 = 128,
    /// <summary>Xidi, for XInput controllers in DirectInput and WinMM games.</summary>
    Xidi = 256,
    /// <summary>Microsoft's Direct3D Retained Mode, which Windows no longer has.</summary>
    D3drm = 512,
    /// <summary>The 3dfx start screen and watermark for dgVoodoo's Glide.</summary>
    GlideSplash = 1024,
    /// <summary>The program file is marked so that Windows gives the 32-bit game 4 GB instead of 2.</summary>
    LargeAddress = 2048,
    /// <summary>DxWnd: a loader in place of the game's graphics interface, and dxwnd.dll, which it loads.</summary>
    DxWnd = 4096,
    /// <summary>dxwrapper, which the game loads as one of its graphics DLLs: DirectDraw and Direct3D 1 to 7 on Direct3D 9.</summary>
    DxDirectDraw = 8192,
    /// <summary>The same place, but DirectDraw stays and is corrected by DDrawCompat, which is built into dxwrapper.</summary>
    DxDDrawCompat = 16384,
    DxDirect3D8 = 32768,
    DxDirect3D9 = 65536,
    /// <summary>The program file is marked so that Windows runs the game on one processor core only.</summary>
    OneCore = 131072,
    /// <summary>DSOAL's dsound.dll in reAL's place, with the OpenAL Soft that comes with it (32 and 64-bit).</summary>
    Dsoal = 262144,
    /// <summary>DXVK in place of Direct3D 8 and 9: they are drawn with Vulkan.</summary>
    Dxvk = 524288,
    /// <summary>Special K as the game's dxgi.dll, for what is drawn with Direct3D 10 to 12, by the game itself or by dgVoodoo.</summary>
    SpecialK = 1048576,
    /// <summary>XLiveLessNess in place of Games for Windows LIVE (32-bit games).</summary>
    XLiveLessNess = 2097152,
    /// <summary>DDrawCompat on its own: DirectDraw and Direct3D 1 to 7 stay, and it corrects them.</summary>
    DDrawCompat = 4194304,
    /// <summary>GD3D11: Gothic 1 and 2 drawn with Direct3D 11, with many effects of its own.</summary>
    Gd3d11 = 8388608,
    /// <summary>LegacyAltRenderer: Gothic 1 and 2 drawn as before, but through Direct3D 9, 12, Vulkan or OpenGL.</summary>
    AltRenderer = 16777216,
    /// <summary>The renderers for Unreal Engine 1, of which the game uses one.</summary>
    UnrealDirect3D9 = 33554432,
    UnrealDirect3D10 = 67108864,
    UnrealOpenGl = 134217728,
    /// <summary>D2DX: Diablo II on Direct3D 11, in place of Glide.</summary>
    D2dx = 268435456,
    /// <summary>D2GL: the same on OpenGL.</summary>
    D2gl = 536870912,
    /// <summary>OpenGLDrv, another renderer for Unreal Engine 1. It replaces the game's window and the preparation of the picture as well.</summary>
    UnrealOpenGlDrv = 1073741824,

    /// <summary>What is changed in the program file itself.</summary>
    Marks = LargeAddress | OneCore,
    Sound = Real | RealWinmm | OpenAlSoft | Dsoal,
    DgVoodoo = DgDirectDraw | DgDirect3D8 | DgDirect3D9 | DgGlide,
    DxWrapper = DxDirectDraw | DxDDrawCompat | DxDirect3D8 | DxDirect3D9,
    /// <summary>What was made for Gothic 1 and 2 only.</summary>
    ForGothic = Gd3d11 | AltRenderer,
    ForUnreal = UnrealDirect3D9 | UnrealDirect3D10 | UnrealOpenGl | UnrealOpenGlDrv,
    ForDiablo = D2dx | D2gl,
    /// <summary>What was made for certain games only, and draws them in place of everything else here.</summary>
    ForOneGame = ForGothic | ForUnreal | ForDiablo,
}

/// <summary>How a game asks for controllers.</summary>
[Flags]
public enum InputApis { None = 0, DirectInput = 1, DirectInput8 = 2, WinMm = 4 }

/// <summary>The interfaces after Direct3D 9. Of the wrappers here only Special K reaches them.</summary>
[Flags]
public enum NewDirect3D { None = 0, Direct3D10 = 1, Direct3D11 = 2, Direct3D12 = 4 }

public sealed record GameAnalysis(Bits Bits, bool DirectSound, bool OpenAl, Engines Recommended, string Reason)
{
    /// <summary>The parts of dgVoodoo for what the game knows, and Direct3D Retained Mode; only told, never set up unasked.</summary>
    public Engines Graphics { get; init; }
    public InputApis Input { get; init; }
    public bool OpenGl { get; init; }
    public NewDirect3D Newer { get; init; }
    /// <summary>The game asks for Games for Windows LIVE.</summary>
    public bool Live { get; init; }
    /// <summary>It asks for it, and neither Windows nor its folder has it. XLiveLessNess there does not count.</summary>
    public bool LacksLive { get; init; }
    /// <summary>The game is Gothic 1 or 2.</summary>
    public bool IsGothic { get; init; }
    /// <summary>The program in its folder that the renderers for Gothic know, by its name, or null.</summary>
    public string? GothicProgram { get; init; }
    /// <summary>Which Gothic in which version, as far as the program tells.</summary>
    public string? GothicVersion { get; init; }
    /// <summary>Whether GothicProgram is the program looked at.</summary>
    public bool IsKnownGothic { get; init; }
    /// <summary>One of the games with Unreal Engine 1 that there are renderers for, in whatever version.</summary>
    public bool IsUnreal { get; init; }
    /// <summary>The renderers' package for this version of it, or null.</summary>
    public string? UnrealPackage { get; init; }
    public bool IsDiabloII { get; init; }
    /// <summary>The highest version of EAX whose marks are in the game's files, or 0.</summary>
    public int Eax { get; init; }
    /// <summary>The game is known for EAX, but this version of it cannot use it.</summary>
    public bool IsWithoutEax { get; init; }
    /// <summary>DirectDraw is the only old interface named, but the program is too late for it: it most likely asks it about the graphics card alone.</summary>
    public bool DrawsOtherwise => Year >= 2004 && (Graphics & Engines.DgVoodoo) == Engines.DgDirectDraw;
    /// <summary>When the program was built, as far as it says.</summary>
    public int Year { get; init; }
    /// <summary>The program file has the mark for 4 GB.</summary>
    public bool LargeAddress { get; init; }
    /// <summary>The same for the mark for one core.</summary>
    public bool OneCore { get; init; }
    /// <summary>The copy protection around the program, or null.</summary>
    public string? Protection { get; init; }
    /// <summary>What the program is if it is not the game itself but plays it, or null.</summary>
    public string? Emulator { get; init; }

    public bool Supported => Recommended != Engines.None;
}

public static partial class GameAnalyzer
{
    private const int MaxDepth = 4, MaxDirs = 600, MaxDlls = 80;

    // replacements themselves name each other: they say nothing about the game
    internal static readonly HashSet<string> Replacements = new(
        ["dsound.dll", "winmm.dll", "openal32.dll", "defopenal32.dll", "soft_oal.dll", "wrap_oal.dll", "ct_oal.dll", .. Wrappers.FileNames.Except(UnrealEngine.AllNames)],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a DLL replaces one of Windows, or came with one that does: with the renderers for Gothic many do.</summary>
    internal static bool IsReplacement(string file) => Path.GetFileName(file) is var name && (Replacements.Contains(name) || OfRenderer().IsMatch(name)
        // (a game may have one of its own under these names)
        || UnrealEngine.AllNames.Contains(name, StringComparer.OrdinalIgnoreCase) && Installer.IsNoted(file));

    /// <summary>The programs in a game's folder that could be the game, the likeliest first.</summary>
    public static IReadOnlyList<string> FindExecutables(string dir, string title, string? hint = null)
    {
        var wanted = GameDatabase.Key(title);
        var found = new List<(string Path, double Score)>();
        foreach (var (file, depth) in Executables(dir))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var key = GameDatabase.Key(name);
            // (a word that belongs to the title says nothing about the program: Test Drive)
            var rest = wanted.Length > 2 && wanted.StartsWith(key, StringComparison.Ordinal) ? "" : wanted.Length > 2 && key.Contains(wanted) ? key.Replace(wanted, "") : name;
            if (Never().IsMatch(rest)) continue;
            var pe = PeFile.Read(file);
            if (pe.Bits is not (Bits.X86 or Bits.X64)) continue;
            double score = Math.Log2(Math.Max(1, new FileInfo(file).Length / 65536.0)) - depth * 0.7;
            if (Seldom().IsMatch(rest) || IsSpare(file, pe)) score -= 20;
            if (pe.Imports.Contains("dsound.dll") || pe.Imports.Contains("openal32.dll")) score += 6;
            if (pe.Imports.Any(i => GraphicsDll().IsMatch(i))) score += 4;
            if (key.Length > 2 && (wanted.Contains(key) || key.Contains(wanted))) score += key == wanted ? 7 : 4;
            if (hint is not null && file.Equals(hint, StringComparison.OrdinalIgnoreCase)) score += 6;
            found.Add((file, score));
        }
        return [.. found.OrderByDescending(f => f.Score).Select(f => f.Path)];
    }

    /// <summary>A copy kept below the game's folder, to be put there when needed: it asks for DLLs that lie above it, where Windows does not look. One that Windows has itself, such as a wrapper's dsound.dll above, says nothing.</summary>
    private static bool IsSpare(string file, PeFile pe) => Path.GetDirectoryName(file) is { } dir && Path.GetDirectoryName(dir) is { } above
        && pe.Imports.Any(i => !File.Exists(Path.Combine(dir, i)) && File.Exists(Path.Combine(above, i)) && !File.Exists(Path.Combine(Environment.SystemDirectory, i)));

    public static GameAnalysis Analyze(string exe, GameInfo? info)
    {
        var pe = PeFile.Read(exe);
        var seen = Look(exe, pe);
        bool ds = seen.Contains(Ds), al = seen.Contains(Al), wave = seen.Contains(Wave), fmod = seen.Contains(Fmod);
        var dir = Path.GetDirectoryName(exe)!;
        try
        {
            al |= File.Exists(Path.Combine(dir, "OpenAL32.dll")) || File.Exists(Path.Combine(dir, "DefOpenAL32.dll"));
            foreach (var dll in Directory.EnumerateFiles(dir, "*.dll").Where(f => !IsReplacement(f)).Take(MaxDlls))
            {
                var more = Look(dll, PeFile.Read(dll));
                ds |= more.Contains(Ds);
                al |= more.Contains(Al);
                // (a library that knows waveOut proves nothing, and one for films or sound knows every interface)
                if (!Middleware().IsMatch(Path.GetFileName(dll))) seen.UnionWith(more);
            }
            // (some engines keep the part that draws one folder further down)
            if (!seen.Overlaps(Drawing))
                foreach (var dll in Directory.EnumerateDirectories(dir).Where(d => !SkipDir().IsMatch(Path.GetFileName(d))).SelectMany(d => Directory.EnumerateFiles(d, "*.dll", new EnumerationOptions()))
                    .Where(f => !IsReplacement(f) && !Middleware().IsMatch(Path.GetFileName(f))).Take(MaxDlls))
                    if (PeFile.Read(dll) is var part && part.Bits == pe.Bits) seen.UnionWith(Look(dll, part).Intersect(Drawing));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Examining " + exe); }
        var isWithoutEax = info is { GogWithoutEax: true } && GameScanner.IsFromGog(exe);
        var emulator = EmulatorOf(Path.GetFileNameWithoutExtension(exe));
        var isGothic = Gothic.Is(dir);
        var known = isGothic ? Gothic.KnownProgram(exe) : null;
        var unreal = UnrealEngine.Look(exe);
        // (why, the note on the game says)
        return (emulator is null ? Decide(pe.Bits, ds, al, wave, info, fmod) is var found && isWithoutEax ? found with { Recommended = Engines.None, Reason = "" } : found : new(pe.Bits, false, false, Engines.None, Texts.Mark("This program plays the game for an old system and does its sound itself: reAL has no effect there."))) with
        {
            Graphics = (seen.Contains("ddraw.dll") ? Engines.DgDirectDraw : 0) | (seen.Contains("d3d8.dll") ? Engines.DgDirect3D8 : 0) | (seen.Contains("d3d9.dll") ? Engines.DgDirect3D9 : 0)
                | (seen.Overlaps(["glide.dll", "glide2x.dll", "glide3x.dll"]) ? Engines.DgGlide : 0) | (seen.Contains("d3drm.dll") ? Engines.D3drm : 0),
            Input = (seen.Contains("dinput.dll") ? InputApis.DirectInput : 0) | (seen.Contains("dinput8.dll") ? InputApis.DirectInput8 : 0) | (seen.Contains(Joy) ? InputApis.WinMm : 0),
            OpenGl = seen.Contains("opengl32.dll"),
            Live = seen.Contains("xlive.dll"),
            LacksLive = pe.Bits == Bits.X86 && seen.Contains("xlive.dll") && !LiveGames.HasService(dir),
            Newer = (seen.Overlaps(["d3d10.dll", "d3d10_1.dll"]) ? NewDirect3D.Direct3D10 : 0) | (seen.Contains("d3d11.dll") ? NewDirect3D.Direct3D11 : 0) | (seen.Contains("d3d12.dll") ? NewDirect3D.Direct3D12 : 0),
            // (FMOD brings the marks of every version with it)
            Eax = fmod ? 0 : EaxMarks.Where(m => seen.Contains(m.Mark)).Select(m => m.Version).DefaultIfEmpty().Max(),
            IsGothic = isGothic, GothicVersion = isGothic ? Gothic.VersionOf(exe) : null, GothicProgram = known, IsKnownGothic = known is not null && known.Equals(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase),
            IsUnreal = unreal.IsGame, UnrealPackage = unreal.Package, IsDiabloII = DiabloII.Is(exe),
            IsWithoutEax = isWithoutEax, LargeAddress = pe.LargeAddress, OneCore = pe.OneCore, Year = pe.Year, Protection = pe.Protection, Emulator = emulator,
        };
    }

    /// <param name="fmod">
    /// FMOD is built into the program, in a version that knows WASAPI: it takes that on every Windows since Vista, unless
    /// the game asks for DirectSound. One that is known to have EAX does.
    /// </param>
    internal static GameAnalysis Decide(Bits bits, bool ds, bool al, bool wave, GameInfo? info, bool fmod = false)
    {
        var (engines, reason) = bits switch
        {
            Bits.X86 or Bits.X64 when fmod && !al && info is null or { Api: null, Eax.Length: 0 } => (Engines.None, Texts.Mark("The game plays its sound with FMOD, which goes past DirectSound on today’s Windows: reAL and DSOAL most likely have no effect")),
            Bits.X64 when al || info?.Api == "openal" => (Engines.OpenAlSoft, Texts.Mark("64-bit game with OpenAL")),
            Bits.X64 when ds => (Engines.None, Texts.Mark("64-bit game with DirectSound: reAL is only for 32-bit games, but you can try DSOAL")),
            Bits.X64 => (Engines.None, Texts.Mark("64-bit game without OpenAL: like ALchemy, reAL is only for 32-bit games")),
            not Bits.X86 => (Engines.None, Texts.Mark("No readable program file")),
            _ when info?.Api == "openal" => (Engines.OpenAlSoft, Texts.Mark("EAX runs through OpenAL in this game")),
            _ when info?.Api == "dsound" => (Engines.Real, Texts.Mark("EAX runs through DirectSound in this game")),
            _ when ds && al => (Engines.Real | Engines.OpenAlSoft, ""),
            _ when al => (Engines.OpenAlSoft, ""),
            _ when ds => (Engines.Real, ""),
            _ when wave => (Engines.Real | Engines.RealWinmm, Texts.Mark("The game uses waveOut only")),
            _ => (Engines.Real, Texts.Mark("Interface not recognisable, DirectSound is most likely")),
        };
        return new GameAnalysis(bits, ds, al, engines, reason);
    }

    internal static bool IsEmulator(string exe) => EmulatorOf(Path.GetFileNameWithoutExtension(exe)) is not null;
    private static string? EmulatorOf(string name) =>
        name.StartsWith("dosbox", StringComparison.OrdinalIgnoreCase) ? "DOSBox" : name.StartsWith("scummvm", StringComparison.OrdinalIgnoreCase) ? "ScummVM" : null;

    /// <summary>What says how the game draws.</summary>
    private static readonly string[] Drawing = ["ddraw.dll", "d3d8.dll", "d3d9.dll", "glide.dll", "glide2x.dll", "glide3x.dll", "opengl32.dll", "d3d10.dll", "d3d10_1.dll", "d3d11.dll", "d3d12.dll"];

    private const string Ds = "dsound.dll", Al = "openal32", Wave = "waveoutopen", Joy = "joygetpos", Fmod = "fmod wasapi output";
    private static readonly string[] Marks =
        [Ds, "directsoundcreate", Al, Wave, Joy, Fmod, "ddraw.dll", "d3d8.dll", "d3d9.dll", "glide.dll", "glide2x.dll", "glide3x.dll", "d3drm.dll", "opengl32.dll", "dinput.dll", "dinput8.dll",
         "d3d10.dll", "d3d10_1.dll", "d3d11.dll", "d3d12.dll", "xlive.dll"];
    private static readonly (string Mark, byte[] Ansi, byte[] Wide)[] MarkBytes = [.. Marks.Where(m => !m.EndsWith(".dll")).Select(m => (m, Encoding.ASCII.GetBytes(m), Encoding.Unicode.GetBytes(m)))];

    /// <summary>Most marks are names of DLLs: one search for their common end replaces one for each.</summary>
    private static readonly (byte[] End, (string Mark, byte[] Bytes)[] Names)[] DllBytes = [.. new[] { Encoding.ASCII, Encoding.Unicode }.Select(e =>
        (e.GetBytes(".dll"), Marks.Where(m => m.EndsWith(".dll")).Select(m => (m, e.GetBytes(m))).ToArray()))];

    /// <summary>What a game names to ask for EAX: the identifiers of its property sets, and for OpenAL the names of the extensions.</summary>
    private static readonly (int Version, string Mark, byte[] Bytes)[] EaxMarks =
    [
        .. new[]
        {
            (1, "4a4e6fc1-c341-11d1-b73a-444553540000"), (2, "0306a6a8-b224-11d2-99e5-0000e8d8c722"), (3, "a8fa6882-b476-11d3-bdb9-00c0f02ddf87"),
            (4, "1d4870ad-0def-43c0-a40c-523632296342"), (5, "57e13437-b932-4ab2-b8bd-5266c1a887ee"),
        }.Select(m => (m.Item1, m.Item2, Lower(new Guid(m.Item2).ToByteArray()))),
        .. Enumerable.Range(2, 4).Select(n => (n, $"eax{n}.0", Encoding.ASCII.GetBytes($"eax{n}.0"))),
    ];

    private static byte[] Lower(byte[] b)
    {
        for (var i = 0; i < b.Length; i++)
            if (b[i] - (uint)'A' <= 'Z' - 'A') b[i] |= 0x20;
        return b;
    }

    /// <summary>The same, many at once: hundreds of megabytes go through here.</summary>
    private static void Lower(Span<byte> b)
    {
        Vector<byte> first = new((byte)'A'), letters = new('Z' - 'A'), bit = new(0x20);
        var i = 0;
        for (; i <= b.Length - Vector<byte>.Count; i += Vector<byte>.Count)
        {
            var v = new Vector<byte>(b[i..]);
            (v | Vector.LessThanOrEqual(v - first, letters) & bit).CopyTo(b[i..]);
        }
        for (; i < b.Length; i++)
            if (b[i] - (uint)'A' <= 'Z' - 'A') b[i] |= 0x20;
    }

    /// <summary>What is read at a time, and what of it is looked at again with the next part: no mark is as long.</summary>
    private const int Part = 1 << 20, Overlap = 256;

    /// <summary>The interfaces a file asks for, or names because it loads them while running or is packed.</summary>
    private static HashSet<string> Look(string file, PeFile pe)
    {
        var seen = new HashSet<string>(Marks.Where(pe.Imports.Contains));
        if (pe.Imports.Contains("openal32.dll")) seen.Add(Al);
        var buffer = ArrayPool<byte>.Shared.Rent(Part + Overlap);
        try
        {
            using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            if (s.Length <= FileMarks.MaxSize)
                for (int kept = 0, n; (n = s.ReadAtLeast(buffer.AsSpan(kept, Part), Part, false)) > 0;)
                {
                    var b = buffer.AsSpan(0, kept + n);
                    Lower(b[kept..]);
                    foreach (var (_, mark, bytes) in EaxMarks)
                        if (!seen.Contains(mark) && b.IndexOf(bytes) >= 0) seen.Add(mark);
                    foreach (var (mark, ansi, wide) in MarkBytes)
                        if (!seen.Contains(mark) && (b.IndexOf(ansi) >= 0 || b.IndexOf(wide) >= 0)) seen.Add(mark);
                    foreach (var (end, names) in DllBytes)
                        for (int at = 0, next; (next = b[at..].IndexOf(end)) >= 0;)
                        {
                            at += next + end.Length;
                            foreach (var (mark, bytes) in names)
                                if (b[..at].EndsWith(bytes)) seen.Add(mark);
                        }
                    kept = Math.Min(Overlap, b.Length);
                    b[^kept..].CopyTo(buffer);
                }
        }
        // (what has been read until then counts: the analysis is a guess in any case)
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
        if (seen.Contains("directsoundcreate")) seen.Add(Ds);
        return seen;
    }

    private static IEnumerable<(string File, int Depth)> Executables(string root)
    {
        var queue = new Queue<(string, int)>([(root, 0)]);
        for (var dirs = 0; queue.Count > 0 && dirs < MaxDirs; dirs++)
        {
            var (dir, depth) = queue.Dequeue();
            string[] files, subs;
            try
            {
                files = Directory.GetFiles(dir, "*.exe");
                subs = depth < MaxDepth ? Directory.GetDirectories(dir) : [];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var f in files) yield return (f, depth);
            foreach (var s in subs)
                if (!SkipDir().IsMatch(Path.GetFileName(s))) queue.Enqueue((s, depth + 1));
        }
    }

    [GeneratedRegex(@"unins|uninst|^setup|^install|vc_?redist|dxsetup|dxwebsetup|directx|dotnet|crash|touchup|cleanup|^eareg|^ereg|physx|oalinst|punkbuster|pbsvc|gamespy|7z|register|^lotricon$|dosbox|gogdosconfig|gamelaunchhelper|eosbootstrapper|binkplay", RegexOptions.IgnoreCase)]
    private static partial Regex Never();
    [GeneratedRegex(@"launch|config|setup|settings|editor|server|ded$|worldbuilder|builder|patch|updat|bench|tool|viewer|report|test|sdk|help|radeon|autorun|unrealed|syscheck|cdkey|multiplayer|^mp$|(?-i:MP)$", RegexOptions.IgnoreCase)]
    private static partial Regex Seldom();
    [GeneratedRegex(@"^(d3d\d+|ddraw|opengl32|dxgi|binkw32|dinput8?|mss32|fmodex|fmod)\.dll$", RegexOptions.IgnoreCase)]
    private static partial Regex GraphicsDll();
    [GeneratedRegex(@"^(bink|smack|mss|fmod|steam|gameoverlay|galaxy|eos|nv|physx|d3dx|d3dcompiler|xinput|msvc|mfc|sdl|qt|dbghelp)", RegexOptions.IgnoreCase)]
    private static partial Regex Middleware();
    [GeneratedRegex(@"^(anttweakbar|assimp|gfsdk_|gdx_|ffx_|dxil|dxcompiler|d3d9ongl|dxvk2?|wined3d)", RegexOptions.IgnoreCase)]
    private static partial Regex OfRenderer();
    [GeneratedRegex(@"redist|directx|^support$|^docs?$|^manual|^\.|installer|^__", RegexOptions.IgnoreCase)]
    private static partial Regex SkipDir();
}
