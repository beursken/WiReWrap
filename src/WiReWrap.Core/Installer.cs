using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WiReWrap.Core;

/// <summary>A file to copy, with the hash it must have: checked again by the process that writes it.</summary>
public sealed record SourceFile(string Path, string Sha256)
{
    public static SourceFile Of(string path) => new(path, Installer.Hash(File.ReadAllBytes(path)));
}

/// <summary>How a game's folder should be. A null file means "not there".</summary>
public sealed record InstallRequest(string Exe, SourceFile? Dsound, SourceFile? Winmm, SourceFile? OpenAl)
{
    /// <summary>The wrappers' files; what is not here is taken out of the folder.</summary>
    public IReadOnlyList<WrapperFile> Wrappers { get; init; } = [];
    /// <summary>What of <see cref="Engines.Marks"/> the program file is to have; what is not here is undone.</summary>
    public Engines Marks { get; init; }
    /// <summary>What else these wrappers need, in folders of their own.</summary>
    public IReadOnlyList<TreeFile> Tree { get; init; } = [];
}

public sealed record InstallState(string? RealVersion, bool Winmm, string? OpenAlSoftVersion, string? ForeignDsound)
{
    /// <summary>The wrappers in the folder, with the version of each.</summary>
    public Engines Wrappers { get; init; }
    public string? DsoalVersion { get; init; }
    public string? DgVoodooVersion { get; init; }
    public string? DInputTo8Version { get; init; }
    public string? XidiVersion { get; init; }
    public string? DxWndVersion { get; init; }
    public string? DxWrapperVersion { get; init; }
    public string? DxvkVersion { get; init; }
    public string? SpecialKVersion { get; init; }
    public string? XLiveLessNessVersion { get; init; }
    public string? DDrawCompatVersion { get; init; }
    public string? Gd3d11Version { get; init; }
    public string? AltRendererVersion { get; init; }
    public string? UnrealVersion { get; init; }
    public string? D2dxVersion { get; init; }
    public string? D2glVersion { get; init; }
    /// <summary>Files under a wrapper's name that are not ours, separated by "|".</summary>
    public string ForeignWrappers { get; init; } = "";
    /// <summary>What WiReWrap has noted beside the game cannot be read, so nothing can be told from this state.</summary>
    public bool IsUnreadable { get; init; }
    /// <summary>Names under which a mod loader is there that lets a wrapper work behind it, separated by "|".</summary>
    public string Loaders { get; init; } = "";
    /// <summary>What WiReWrap has set up, but whose files are gone or replaced: by an update of the game, say, or a virus scanner.</summary>
    public Engines Lost { get; init; }
    /// <summary>The names of these files, separated by "|".</summary>
    public string LostFiles { get; init; } = "";
    /// <summary>Whether ReShade is there as one of the old graphics DLLs.</summary>
    public bool ReShade { get; init; }

    /// <summary>The version of a project in the folder, or null.</summary>
    public string? VersionOf(ComponentKind kind) => kind switch
    {
        ComponentKind.Real => RealVersion,
        ComponentKind.OpenAlSoft => OpenAlSoftVersion,
        ComponentKind.Dsoal => DsoalVersion,
        ComponentKind.DgVoodoo => DgVoodooVersion,
        ComponentKind.DInputTo8 => DInputTo8Version,
        ComponentKind.Xidi => XidiVersion,
        ComponentKind.DxWnd => DxWndVersion,
        ComponentKind.DxWrapper => DxWrapperVersion,
        ComponentKind.Dxvk => DxvkVersion,
        ComponentKind.SpecialK => SpecialKVersion,
        ComponentKind.XLiveLessNess => XLiveLessNessVersion,
        ComponentKind.DDrawCompat => DDrawCompatVersion,
        ComponentKind.Gd3d11 => Gd3d11Version,
        ComponentKind.AltRenderer => AltRendererVersion,
        ComponentKind.UnrealRenderers => UnrealVersion,
        ComponentKind.D2dx => D2dxVersion,
        ComponentKind.D2gl => D2glVersion,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public Engines Engines => Wrappers | (RealVersion is null ? 0 : Engines.Real) | (Winmm ? Engines.RealWinmm : 0) | (OpenAlSoftVersion is null ? 0 : Engines.OpenAlSoft) | (DsoalVersion is null ? 0 : Engines.Dsoal);
    /// <summary>How the user has set up the game, whatever has become of it since.</summary>
    public Engines Wanted => Engines | Lost;
}

/// <summary>
/// Puts the DLLs into a game's folder and takes them out again. A DLL the game had of its own is set aside and put
/// back. For dsound.dll and winmm.dll this follows reAL's configurator (same marks, same backup names), so both
/// programs can look after the same game. OpenAL Soft comes with some games, so its files are known by their hash in
/// WiReWrap.json beside the game, not by what they are. The wrappers' files are known in the same way.
/// </summary>
public static class Installer
{
    public const string ManifestName = "WiReWrap.json";
    /// <summary>Of a thousand missing files a few names will do.</summary>
    private const int MaxLost = 5;
    // (reAL's files are known by their marks; only that they were put here has to be noted)
    private const string RealNote = "reAL";
    private const string RealBackup = ".reAL-backup", AlBackup = ".WiReWrap-backup";
    /// <summary>What a settings file of the user's own is called while a wrapper uses a changed one.</summary>
    internal const string SettingsBackup = AlBackup;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    internal sealed record Entry(string Sha256, string Version)
    {
        public Engines Engine { get; init; } = Engines.OpenAlSoft;
        /// <summary>For a changed program file: what it was before.</summary>
        public string? Original { get; init; }
        public uint? Checksum { get; init; }
        /// <summary>For a <see cref="ComRedirect"/>: the date that the program was given, where <see cref="Original"/> is the one from before.</summary>
        public string? Dated { get; init; }
    }

    private sealed record Slot(string Path, string Backup, SourceFile? Source, Func<string, bool> IsOurs, WrapperFile? Wrapper = null)
    {
        public byte[]? Data { get; set; }
        /// <summary>WiReWrap has put a file here before. If there is another one now, that one is newer than the backup.</summary>
        public bool WasPut { get; set; }
        public string Name => System.IO.Path.GetFileName(Path);
        public bool IsAutorun { get; init; }
        /// <summary>Whether this is the place noted for its name. What is in Autorun is the same file.</summary>
        public bool IsNoted => Backup == AlBackup || !IsAutorun && !Name.Equals("winmm.dll", StringComparison.OrdinalIgnoreCase);
    }

    public static InstallState GetState(string exe)
    {
        var dir = Path.GetDirectoryName(exe)!;
        string ds = Path.Combine(dir, "dsound.dll"), mm = Path.Combine(dir, "winmm.dll");
        var real = FileMarks.RealVersion(ds) ?? FileMarks.RealVersion(Path.Combine(dir, ModLoader.HookedName(ds)));
        var winmm = FileMarks.RealVersion(mm);
        var loaders = ModLoader.Names.Where(n => HasLoader(Path.Combine(dir, n), n == "dsound.dll" ? RealBackup : AlBackup)).ToList();
        var read = ReadManifest(dir);
        var manifest = read ?? [];
        var ours = manifest.Where(e => IsHash(Path.Combine(dir, e.Key), e.Value.Sha256)).ToList();
        // (marks are those of this program file, not of another one in the folder)
        bool IsHere(KeyValuePair<string, Entry> e) => (e.Value.Engine & Engines.Marks) == 0 || e.Key.Equals(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase);
        var lost = manifest.Except(ours).Where(e => e.Key != RealNote && e.Value.Engine != Engines.None && IsHere(e)).Select(e => (Name: e.Key, e.Value.Engine)).ToList();
        if (manifest.TryGetValue(RealNote, out var note))
        {
            if (real is null) lost.Add(("dsound.dll", Engines.Real));
            if (note.Engine.HasFlag(Engines.RealWinmm) && winmm is null) lost.Add(("winmm.dll", Engines.RealWinmm));
        }
        var tree = FileTree.Lost(dir);
        // (a file that cannot be read just now is not gone)
        lost.RemoveAll(f => Path.Combine(dir, f.Name) is var path && File.Exists(path) && HashOf(path) is null);
        string? Version(Engines engine) => ours.Where(e => (e.Value.Engine & engine) != 0).Select(e => e.Value.Version).Order(VersionComparer.Instance).FirstOrDefault();
        return new InstallState(real, winmm is not null, Version(Engines.OpenAlSoft),
            ForeignDsound(dir, loaders.Contains("dsound.dll"), manifest))
        {
            IsUnreadable = read is null,
            Wrappers = ours.Where(IsHere).Aggregate(Engines.None, (all, e) => all | e.Value.Engine) & ~Engines.Sound,
            DsoalVersion = Version(Engines.Dsoal), DgVoodooVersion = Version(Engines.DgVoodoo), DInputTo8Version = Version(Engines.DInputTo8), XidiVersion = Version(Engines.Xidi), DxWndVersion = Version(Engines.DxWnd), DxWrapperVersion = Version(Engines.DxWrapper), DxvkVersion = Version(Engines.Dxvk), SpecialKVersion = Version(Engines.SpecialK), XLiveLessNessVersion = Version(Engines.XLiveLessNess), DDrawCompatVersion = Version(Engines.DDrawCompat),
            Gd3d11Version = Version(Engines.Gd3d11), AltRendererVersion = Version(Engines.AltRenderer), UnrealVersion = Version(UnrealEngine.OfReleases), D2dxVersion = Version(Engines.D2dx), D2glVersion = Version(Engines.D2gl),
            // (OpenGLDrv.dll is the game's own)
            ForeignWrappers = string.Join('|', Core.Wrappers.FileNames.Where(n => n != UnrealEngine.OpenGlDrv && File.Exists(Path.Combine(dir, n)) && !ours.Any(e => e.Key.Equals(n, StringComparison.OrdinalIgnoreCase))
                && !(n == "winmm.dll" && winmm is not null))),
            Loaders = string.Join('|', loaders),
            Lost = lost.Aggregate(tree.Engine, (all, f) => all | f.Engine),
            LostFiles = string.Join('|', lost.Select(f => f.Name).Concat(tree.Files.Take(MaxLost))),
            ReShade = new[] { "D3D8.dll", "D3D9.dll", "opengl32.dll" }.Select(n => Path.Combine(dir, n)).Any(f => File.Exists(f) && FileMarks.Describe(f).Contains("ReShade", StringComparison.OrdinalIgnoreCase)),
        };
    }

    /// <summary>Whether WiReWrap has put a file of this name into the folder.</summary>
    internal static bool IsNoted(string file) => ReadManifest(Path.GetDirectoryName(file)!)?.ContainsKey(Path.GetFileName(file)) == true;

    /// <summary>What a file in the folder of a game belongs to, if it was set up here.</summary>
    public static Engines EngineOf(string exe, string file)
    {
        var dir = Path.GetDirectoryName(exe)!;
        if (FileMarks.RealVersion(file) is not null) return Engines.Real;
        var noted = dir.Equals(Path.GetDirectoryName(file), StringComparison.OrdinalIgnoreCase) ? ReadManifest(dir)?.GetValueOrDefault(Path.GetFileName(file))?.Engine & ~Engines.Marks : null;
        return noted is { } engine and not Engines.None ? engine : FileTree.EngineOf(dir, file);
    }

    /// <summary>Whether the file is a dsound.dll from here: it may be noted under the name that it has behind a mod loader.</summary>
    private static bool IsNotedDsound(string file, Dictionary<string, Entry> noted) =>
        new[] { "dsound.dll", ModLoader.HookedName("dsound.dll") }.Any(n => noted.TryGetValue(n, out var e) && IsHash(file, e.Sha256));

    private static string? ForeignDsound(string dir, bool isLoader, Dictionary<string, Entry> noted)
    {
        var files = new List<string>();
        if (!isLoader) files.Add(Path.Combine(dir, "dsound.dll"));
        if (Gothic.Is(dir)) files.Add(Gothic.AutorunDsound(dir));
        return files.Find(f => File.Exists(f) && FileMarks.RealVersion(f) is null && !IsNotedDsound(f, noted)) is { } foreign ? FileMarks.Describe(foreign) : null;
    }

    /// <summary>Whether the DLL of the game under this name, in its place or set aside, is a mod loader.</summary>
    private static bool HasLoader(string path, string backup) => ModLoader.Is(path) || ModLoader.Is(path + backup);

    /// <summary>Brings the folder of the game to the wanted state. If that fails, it is as it was before.</summary>
    public static void Apply(InstallRequest request) => Rollback.Guard(Touched(request), [], () => ApplySteps(request), DatedOnly(request));

    /// <summary>The program, where the work changes no more of it than its date.</summary>
    internal static string? DatedOnly(InstallRequest request) => request.Marks == 0
        && (ReadManifest(Path.GetDirectoryName(Path.GetFullPath(request.Exe))!)?.GetValueOrDefault(Path.GetFileName(request.Exe))?.Engine & Engines.Marks) is null or 0 ? request.Exe : null;

    /// <summary>All files that <see cref="ApplySteps"/> may change, make or take away.</summary>
    internal static IEnumerable<string> Touched(InstallRequest request)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(request.Exe))!;
        var names = Core.Wrappers.FileNames.Concat(["dsound.dll", "winmm.dll", "OpenAL32.dll", "DefOpenAL32.dll"]).ToList();
        names.AddRange(names.Where(ModLoader.CanCarry).Select(ModLoader.HookedName).ToList());
        var files = names.Select(n => Path.Combine(dir, n)).Append(Gothic.AutorunDsound(dir)).SelectMany(f => new[] { f, f + RealBackup, f + AlBackup })
            .Concat(new[] { ManifestName, "Xidi.ini", Gothic.PreLoad, Gothic.SystemPack }.Select(n => Path.Combine(dir, n)))
            .Concat((ReadManifest(dir)?.Keys ?? Enumerable.Empty<string>()).Where(ComRedirect.IsName).Select(n => Path.Combine(dir, n))).Append(ComRedirect.FileOf(Path.GetFullPath(request.Exe)));
        // (the program itself: marks change it, and a ComRedirect its date)
        return files.Append(request.Exe).Concat(FileTree.Touched(dir, request.Tree));
    }

    /// <summary>The same without the way back, for a caller who has one of its own.</summary>
    internal static void ApplySteps(InstallRequest request)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(request.Exe))!;
        if (!Directory.Exists(dir)) throw new UserException(Texts.F("The folder {0} does not exist.", dir));
        if (request.Winmm is not null && request.Dsound is null) throw new UserException(Texts.T("winmm.dll needs reAL’s dsound.dll."));
        // (a program file that is locked would pass for one of an unknown architecture; to take things out it is not needed)
        if (request.Dsound is not null || request.OpenAl is not null || request.Wrappers.Count > 0 || request.Marks != 0)
            using (new FileStream(request.Exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { }
        var bits = PeFile.Read(request.Exe).Bits;
        if (request.Dsound is not null && bits != Bits.X86)
            throw new UserException(Texts.F("{0} is not a 32-bit program. It would no longer start with the DLLs of reAL.", Path.GetFileName(request.Exe)));

        // (taken for empty, the files named in it would count as the game's own and stay for good)
        var manifest = ReadManifest(dir) ?? throw new UserException(Texts.F("{0} in the folder of the game cannot be read. Without it, WiReWrap cannot tell its own files from those of the game, so nothing was changed.", ManifestName));
        var noted = new Dictionary<string, Entry>(manifest, manifest.Comparer);
        bool OursByHash(string p) => noted.TryGetValue(Path.GetFileName(p), out var e) && IsHash(p, e.Sha256);
        bool OursByMark(string p) => FileMarks.RealVersion(p) is not null;
        bool IsDsound(string p) => OursByMark(p) || IsNotedDsound(p, noted);
        var slots = new List<Slot>();
        // (behind a mod loader where there is one; the place that is not used is cleared)
        void Add(string name, string backup, SourceFile? source, Func<string, bool> isOurs, WrapperFile? wrapper = null, bool mayFollow = true)
        {
            var path = Path.Combine(dir, name);
            var follow = mayFollow && source is not null && ModLoader.CanCarry(name) && HasLoader(path, backup);
            slots.Add(new Slot(path, backup, follow ? null : source, isOurs, wrapper));
            if (ModLoader.CanCarry(name)) slots.Add(new Slot(Path.Combine(dir, ModLoader.HookedName(name)), backup, follow ? source : null, isOurs, wrapper));
        }
        var dsoal = request.Wrappers.FirstOrDefault(w => w.Name.Equals("dsound.dll", StringComparison.OrdinalIgnoreCase));
        if (dsoal is not null && request.Dsound is not null) throw new UserException(Texts.T("reAL and DSOAL cannot both be the dsound.dll of the game."));
        var dsound = request.Dsound ?? dsoal?.Source;
        // (reAL's winmm.dll looks for reAL under its own name)
        Add("dsound.dll", RealBackup, dsound, IsDsound, dsoal, mayFollow: request.Winmm is null);
        slots.Add(new Slot(Path.Combine(dir, "winmm.dll"), RealBackup, request.Winmm, OursByMark));
        // (beside the game as well: that is where its settings and the version are looked up)
        var hasUnion = Gothic.HasUnion(dir);
        if (Gothic.Is(dir)) slots.Add(new Slot(Gothic.AutorunDsound(dir), RealBackup, hasUnion ? dsound : null, IsDsound, dsoal) { IsAutorun = true });
        slots.Add(new Slot(Path.Combine(dir, "OpenAL32.dll"), AlBackup, request.OpenAl, OursByHash));
        // Unreal Engine 2 games carry their own OpenAL under this name and prefer it
        var def = Path.Combine(dir, "DefOpenAL32.dll");
        if (File.Exists(def) || File.Exists(def + AlBackup) || manifest.ContainsKey("DefOpenAL32.dll")) slots.Add(new Slot(def, AlBackup, request.OpenAl, OursByHash));

        if (request.Wrappers.Any(w => w != dsoal && !Core.Wrappers.FileNames.Contains(w.Name, StringComparer.OrdinalIgnoreCase))) throw new UserException(Texts.T("Unexpected file."));
        if (request.Winmm is not null && request.Wrappers.Any(w => w.Name.Equals("winmm.dll", StringComparison.OrdinalIgnoreCase)))
            throw new UserException(Texts.T("reAL and Xidi cannot both be the winmm.dll of the game."));
        foreach (var name in Core.Wrappers.FileNames)
        {
            var w = request.Wrappers.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            Add(name, AlBackup, w?.Source, OursByHash, w, mayFollow: w is not null && Core.Wrappers.MayFollow(w.Engine));
        }

        var realBefore = manifest.TryGetValue(RealNote, out var note) ? note.Engine : Engines.None;
        foreach (var s in slots)
            s.WasPut = (manifest.ContainsKey(s.Name) || s.IsAutorun && manifest.ContainsKey(ModLoader.HookedName(s.Name))) && (s.IsNoted || s.IsAutorun) || s.Backup == RealBackup && realBefore.HasFlag(s.Name.Equals("winmm.dll", StringComparison.OrdinalIgnoreCase) ? Engines.RealWinmm : Engines.Real);

        // everything is looked at before anything is touched
        foreach (var s in slots.Where(s => s.Source is not null))
        {
            s.Data = File.ReadAllBytes(s.Source!.Path);
            if (Hash(s.Data) != s.Source.Sha256) throw new UserException(Texts.F("{0} was changed and is not installed.", s.Source.Path));
            if (PeFile.Read(s.Source.Path).Bits is var b && b != bits)
                throw new UserException(Texts.F("{0} does not fit the architecture of the game.", s.Name));
            if (!s.WasPut && File.Exists(s.Path) && !s.IsOurs(s.Path) && File.Exists(s.Path + s.Backup) && !SameFile(s.Path, s.Path + s.Backup))
                throw new UserException(Texts.F("{0} and {1} both belong to the game. Please remove one of them; WiReWrap does not choose here.", s.Name, s.Name + s.Backup));
        }

        if (request.Marks != 0 && bits != Bits.X86) throw new UserException(Texts.F("{0} is not a 32-bit program and cannot be marked.", Path.GetFileName(request.Exe)));
        var isLocked = new FileInfo(request.Exe) is { Exists: true, IsReadOnly: true };
        // (a running game keeps its program file from being changed)
        if (request.Marks != (manifest.TryGetValue(Path.GetFileName(request.Exe), out var m) ? m.Engine & Engines.Marks : 0))
        {
            Unlock(request.Exe);
            using (new FileStream(request.Exe, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }
        }

        // (a folder made here goes again once it is empty)
        var autorun = Path.Combine(dir, Gothic.Autorun);
        if (hasUnion && dsound is not null && !Directory.Exists(autorun))
        {
            manifest[Gothic.Autorun] = new Entry("", "") { Engine = Engines.None };
            WriteManifest(dir, manifest);
            Directory.CreateDirectory(autorun);
        }

        // (before the DLL that needs them; what is left of others goes after it)
        FileTree.Put(dir, request.Tree);

        // (what goes is taken out first: reAL's winmm.dll may make room for Xidi's, or the other way round)
        // (and Autorun while the note on dsound.dll is there: before it is taken back, after it is made)
        foreach (var s in slots.OrderBy(s => s.Data is not null).ThenBy(s => s.IsAutorun == (s.Data is not null)))
        {
            if (s.Data is null) Remove(s);
            else Put(s);
            // (written after each file: cut short, what is there is still known)
            if (s.IsNoted)
            {
                if (s.Data is not null && (s.Backup == AlBackup || s.Wrapper is not null)) manifest[s.Name] = new Entry(s.Source!.Sha256, s.Wrapper?.Version ?? FileMarks.OpenAlSoftVersion(s.Path) ?? "?") { Engine = s.Wrapper?.Engine ?? Engines.OpenAlSoft };
                else if (!manifest.Remove(s.Name)) continue;
                WriteManifest(dir, manifest);
            }
        }
        if (request.Dsound is null) manifest.Remove(RealNote);
        else manifest[RealNote] = new Entry("", "") { Engine = Engines.Real | (request.Winmm is null ? 0 : Engines.RealWinmm) };
        WriteManifest(dir, manifest);
        FileTree.Clear(dir, request.Tree);
        LetXidiLoadMods(dir, slots);
        if (dsound is null && manifest.Remove(Gothic.Autorun))
        {
            if (Directory.Exists(autorun) && !Directory.EnumerateFileSystemEntries(autorun).Any()) Directory.Delete(autorun);
            WriteManifest(dir, manifest);
        }
        LeadComHere(request.Exe, dsound is not null && IsDsound(Path.Combine(dir, "dsound.dll")), manifest);
        if (Gothic.Is(dir)) Gothic.LetSystemPackLoad(dir, dsound is not null && !hasUnion, manifest, () => WriteManifest(dir, manifest));
        Mark(request, dir, manifest);
        if (isLocked) File.SetAttributes(request.Exe, File.GetAttributes(request.Exe) | FileAttributes.ReadOnly);
    }

    /// <summary>
    /// Xidi can load another DLL in place of Windows' own. Where it has taken the place of a mod's DLL, that is the one
    /// set aside; a value of the user's own stays.
    /// </summary>
    private static void LetXidiLoadMods(string dir, List<Slot> slots)
    {
        var path = Path.Combine(dir, "Xidi.ini");
        var ini = IniFile.Load(path, true, IniFile.Ansi);
        var changed = false;
        foreach (var name in new[] { "dinput.dll", "dinput8.dll" })
        {
            var (aside, now) = (name + AlBackup, ini.Get("Import", name));
            var isWanted = slots.Any(s => s.Data is not null && s.Wrapper?.Engine == Engines.Xidi && s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                && FileMarks.ReadAll(Path.Combine(dir, aside)) is { } mod && mod.AsSpan().IndexOf("Xidi"u8) < 0 && mod.AsSpan().IndexOf("X\0i\0d\0i\0"u8) < 0;
            if (isWanted ? now is not null : now != aside) continue;
            ini.Set("Import", name, isWanted ? aside : null);
            changed = true;
        }
        if (!changed) return;
        if (File.Exists(path)) Unlock(path);
        var data = ini.ToBytes();
        if (IniFile.Ansi.GetString(data).Trim() is "" or "[Import]") Patience.Delete(path);
        else Patience.Try(() => File.WriteAllBytes(path, data));
    }

    /// <summary>
    /// Lets a game that asks Windows for DirectSound over COM find the dsound.dll beside it. The files for this go again
    /// with that DLL.
    /// </summary>
    private static void LeadComHere(string exe, bool isWanted, Dictionary<string, Entry> manifest)
    {
        exe = Path.GetFullPath(exe);
        var dir = Path.GetDirectoryName(exe)!;
        if (!isWanted)
        {
            foreach (var (name, entry) in manifest.Where(e => ComRedirect.IsName(e.Key)).ToList())
            {
                var path = Path.Combine(dir, name);
                if (IsHash(path, entry.Sha256))
                {
                    Unlock(path);
                    Patience.Delete(path);
                    var program = path[..^ComRedirect.Extension.Length];
                    // (an update of the game has brought a date of its own)
                    if (long.TryParse(entry.Original, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) && ticks > FirstDate && ticks <= DateTime.MaxValue.Ticks && (entry.Dated is null || entry.Dated == DateOf(program))) SetDate(program, new DateTime(ticks, DateTimeKind.Utc));
                }
                manifest.Remove(name);
                WriteManifest(dir, manifest);
            }
            return;
        }
        var file = ComRedirect.FileOf(exe);
        // (one that belongs to the game stays)
        if (File.Exists(file) || !ComRedirect.Helps(exe)) return;
        var data = Encoding.UTF8.GetBytes(ComRedirect.Text);
        var ours = Path.GetFileName(file);
        var now = DateOf(exe);
        // (somebody has deleted the file only: the date is still the one from here)
        var original = manifest.TryGetValue(ours, out var old) && old.Dated == now ? old.Original : now;
        manifest[ours] = new Entry(Hash(data), "") { Engine = Engines.None, Original = original };
        WriteManifest(dir, manifest);
        Patience.Try(() => File.WriteAllBytes(file, data));
        // (Windows remembers that there was no such file until the program has another date)
        SetDate(exe, DateTime.UtcNow);
        manifest[ours] = manifest[ours] with { Dated = DateOf(exe) };
        WriteManifest(dir, manifest);
    }

    /// <summary>The first date that Windows knows for files.</summary>
    private static readonly long FirstDate = new DateTime(1601, 1, 1).Ticks;

    private static string? DateOf(string file) => File.Exists(file) ? File.GetLastWriteTimeUtc(file).Ticks.ToString(CultureInfo.InvariantCulture) : null;

    private static void SetDate(string file, DateTime date)
    {
        if (!File.Exists(file)) return;
        var attributes = File.GetAttributes(file);
        Unlock(file);
        Patience.Try(() => File.SetLastWriteTimeUtc(file, date));
        if (attributes.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(file, attributes);
    }

    /// <summary>Marks the program file as wanted, or brings it back to what it was.</summary>
    private static void Mark(InstallRequest request, string dir, Dictionary<string, Entry> manifest)
    {
        var name = Path.GetFileName(request.Exe);
        var known = manifest.TryGetValue(name, out var entry) && (entry.Engine & Engines.Marks) != 0;
        if (!known && request.Marks == 0) return;
        var file = File.ReadAllBytes(request.Exe);
        var (before, now) = (file.ToArray(), Hash(file));
        // (else an update has replaced the program file: there is nothing left to undo)
        if (known && now == entry!.Sha256)
        {
            if (request.Marks == entry.Engine) return;
            // (version 1.0.0 also noted marks that the program had of its own)
            var isBack = false;
            foreach (var ours in new[] { entry.Engine, Engines.LargeAddress, Engines.OneCore }.TakeWhile(_ => !isBack))
            {
                before.CopyTo(file, 0);
                ProgramMarks.Set(file, ours, false, entry.Checksum);
                isBack = Hash(file) == entry.Original;
            }
            if (!isBack) throw new UserException(Texts.F("{0} cannot be brought back to its original state.", name));
        }
        var original = Hash(file);
        var marks = request.Marks & ~ProgramMarks.Of(file);
        Entry? marked = null;
        if (marks != 0)
        {
            if (ProgramMarks.Set(file, marks, true) is not { } checksum) throw new UserException(Texts.F("{0} is not a 32-bit program and cannot be marked.", name));
            marked = new Entry(Hash(file), "") { Engine = marks, Original = original, Checksum = checksum };
        }
        // (noted first when a mark is added: cut short in between, the note names a file that is not there, and nothing is lost)
        if (marked is not null && !known)
        {
            manifest[name] = marked;
            WriteManifest(dir, manifest);
        }
        if (Hash(file) != now)
        {
            var date = File.GetLastWriteTimeUtc(request.Exe);
            Overwrite(request.Exe, before, file);
            SetDate(request.Exe, date);
        }
        if (marked is null) manifest.Remove(name);
        else manifest[name] = marked;
        WriteManifest(dir, manifest);
    }

    /// <summary>Writes only the few bytes that differ, in place: the file keeps its rights, and there is no moment in which half of it is missing.</summary>
    internal static void Overwrite(string path, byte[] before, byte[] after)
    {
        var from = before.AsSpan().CommonPrefixLength(after);
        var to = after.Length;
        while (to > from && before[to - 1] == after[to - 1]) to--;
        Unlock(path);
        Patience.Try(() =>
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);
            s.Position = from;
            s.Write(after, from, to - from);
        });
    }

    private static void Put(Slot s)
    {
        var backup = s.Path + s.Backup;
        var temp = s.Path + ".WiReWrap-new";
        var setAside = false;
        string? older = null;
        try
        {
            File.WriteAllBytes(temp, s.Data!);
            CheckReadable(s.Path);
            if (File.Exists(s.Path) && !s.IsOurs(s.Path))
            {
                older = KeepOlder(s);
                setAside = !File.Exists(backup);
                if (setAside) Patience.Move(s.Path, backup);
            }
            // (what is set aside keeps its marks)
            if (File.Exists(s.Path)) Unlock(s.Path);
            Patience.Move(temp, s.Path, true);
        }
        catch
        {
            Patience.Delete(temp);
            if (setAside && !File.Exists(s.Path)) Patience.Move(backup, s.Path);
            if (older is not null && !File.Exists(backup)) Patience.Move(older, backup);
            throw;
        }
    }

    /// <summary>A file that somebody else holds could not be told from one of the game's own.</summary>
    private static void CheckReadable(string path)
    {
        if (File.Exists(path)) Patience.Try(() => { using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { } });
    }

    /// <summary>
    /// An update of the game has put its DLL in the place of ours: that is now the one of the game, and the backup is from
    /// before. It is kept under a further name, because the new one may as well be from a mod.
    /// </summary>
    private static string? KeepOlder(Slot s)
    {
        var backup = s.Path + s.Backup;
        if (!s.WasPut || !File.Exists(backup) || SameFile(s.Path, backup)) return null;
        var older = FreeName(backup);
        Patience.Move(backup, older);
        return older;
    }

    /// <summary>Under which name a backup is kept when its own is needed for a newer one.</summary>
    internal static string FreeName(string backup)
    {
        var n = 1;
        while (File.Exists($"{backup}-{n}")) n++;
        return $"{backup}-{n}";
    }

    private static void Remove(Slot s)
    {
        var backup = s.Path + s.Backup;
        CheckReadable(s.Path);
        if (File.Exists(s.Path) && s.IsOurs(s.Path))
        {
            Unlock(s.Path);
            Patience.Delete(s.Path);
        }
        else if (File.Exists(s.Path) && s.WasPut)
        {
            // (a repair of the game has brought back the very same file)
            if (SameFile(s.Path, backup))
            {
                Unlock(backup);
                Patience.Delete(backup);
            }
            else KeepOlder(s);
        }
        if (File.Exists(backup) && !File.Exists(s.Path)) Patience.Move(backup, s.Path);
    }

    /// <summary>What WiReWrap has put into the folder; empty where there is no such file, null where it cannot be read.</summary>
    private static Dictionary<string, Entry>? ReadManifest(string dir)
    {
        try
        {
            var file = Path.Combine(dir, ManifestName);
            if (!File.Exists(file)) return new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            if (new FileInfo(file).Length > 1 << 20) return null;
            // (the file may have come with the game: it names files of this folder and no others)
            return JsonSerializer.Deserialize<Dictionary<string, Entry?>>(File.ReadAllText(file)) is { } m && m.All(e => e is { Key.Length: > 0, Value: { Sha256: not null, Version: not null } } && e.Key.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && e.Key.Trim('.', ' ').Length > 0)
                ? new Dictionary<string, Entry>(m!, StringComparer.OrdinalIgnoreCase) : null;
        }
        // (ArgumentException: a name that is there twice)
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private static void WriteManifest(string dir, Dictionary<string, Entry> m)
    {
        var file = Path.Combine(dir, ManifestName);
        if (File.Exists(file)) Unlock(file);
        if (m.Count == 0) Patience.Delete(file);
        else WriteWhole(file, JsonSerializer.Serialize(m, Json));
    }

    /// <summary>Writes a file so that it is never there by half, even if the computer goes off meanwhile.</summary>
    internal static void WriteWhole(string file, string text) => WriteWhole(file, s => s.Write(Encoding.UTF8.GetBytes(text)));

    internal static void WriteWhole(string file, Action<Stream> write)
    {
        var temp = file + ".new";
        try
        {
            using (var s = new FileStream(temp, FileMode.Create, FileAccess.Write))
            {
                write(s);
                // (else the new name may reach the disk before what is in the file)
                s.Flush(true);
            }
            Patience.Move(temp, file, true);
        }
        catch
        {
            ErrorLog.TryDelete(temp);
            throw;
        }
    }

    // (games copied off a CD are often read-only)
    internal static void Unlock(string path)
    {
        var a = File.GetAttributes(path);
        if (a.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
    }

    internal static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data));
    internal static string Hash(Stream data) => Convert.ToHexString(SHA256.HashData(data));

    /// <summary>The checksum of a file of any size, or null where it is not there or cannot be read.</summary>
    internal static string? HashOf(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return Hash(s);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsHash(string path, string hash) => HashOf(path) == hash;
    private static bool SameFile(string a, string b) => FileMarks.ReadAll(a) is { } x && FileMarks.ReadAll(b) is { } y && x.AsSpan().SequenceEqual(y);

    public static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, $".wirewrap-{Guid.NewGuid():N}");
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
