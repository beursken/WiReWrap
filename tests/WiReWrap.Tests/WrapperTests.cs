using WiReWrap.Core;
using Xunit;
using System.IO.Compression;
using System.Security.Cryptography;

namespace WiReWrap.Tests;

public class WrapperTests
{
    private static SourceFile Src(string path) => SourceFile.Of(path);
    private static WrapperFile File_(TempDir t, string name, Engines e, bool x64 = false, string text = "ours") => new(name, Src(t.Pe(Path.Combine("src", e.ToString(), name), x64, text)), e, "1.2");
    private static InstallRequest Request(string exe, params WrapperFile[] files) => new(exe, null, null, null) { Wrappers = files };
    private static GameAnalysis Game(Bits bits, Engines graphics = 0, InputApis input = 0) => new(bits, true, false, false, Engines.Real, "") { Graphics = graphics, Input = input };

    [Fact]
    public void PutsWrappersInAndTheModsFileBack()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        var mod = t.Pe(@"game\dinput8.dll", text: "a mod");
        var before = File.ReadAllBytes(mod);
        Assert.Equal("dinput8.dll", Installer.GetState(exe).ForeignWrappers);

        Installer.Apply(Request(exe, File_(t, "dinput8.dll", Engines.Xidi), File_(t, "Xidi.32.dll", Engines.Xidi), File_(t, "D3D9.dll", Engines.DgDirect3D9)));
        var s = Installer.GetState(exe);
        Assert.Equal(Engines.Xidi | Engines.DgDirect3D9, s.Engines);
        Assert.Equal(("1.2", "1.2", null, ""), (s.XidiVersion, s.DgVoodooVersion, s.DInputTo8Version, s.ForeignWrappers));

        Installer.Apply(Request(exe));
        Assert.Equal(Engines.None, Installer.GetState(exe).Engines);
        Assert.Equal(before, File.ReadAllBytes(mod));
        Assert.Equal(["dinput8.dll", "game.exe"], Directory.GetFiles(t["game"]).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void SoundAndWrappersLiveSideBySide()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        var al = Src(t.Pe(@"src\soft_oal.dll", text: "OpenAL Soft"));
        Installer.Apply(new InstallRequest(exe, null, null, al) { Wrappers = [File_(t, "DDraw.dll", Engines.DgDirectDraw)] });
        Assert.Equal(Engines.OpenAlSoft | Engines.DgDirectDraw, Installer.GetState(exe).Engines);
        Installer.Apply(Request(exe, File_(t, "DDraw.dll", Engines.DgDirectDraw)));
        Assert.Equal(Engines.DgDirectDraw, Installer.GetState(exe).Engines);
    }

    [Fact]
    public void WritesNoOtherNamesAndNoWrongArchitecture()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        Assert.Throws<UserException>(() => Installer.Apply(Request(exe, File_(t, "evil.dll", Engines.Xidi))));
        Assert.Throws<UserException>(() => Installer.Apply(Request(exe, File_(t, @"..\DDraw.dll", Engines.DgDirectDraw))));
        Assert.Throws<UserException>(() => Installer.Apply(Request(exe, File_(t, "D3D9.dll", Engines.DgDirect3D9, x64: true))));
        Assert.Throws<UserException>(() => Installer.Apply(Request(t.Pe(@"g64\game.exe", x64: true)) with { Marks = Engines.LargeAddress }));
        Assert.Equal(["game.exe"], Directory.GetFiles(t["game"]).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MarksFor4GbAndUndoesItToTheByte(bool checksum)
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe", text: "odd length!");
        if (checksum)
        {
            var b = File.ReadAllBytes(exe);
            BitConverter.TryWriteBytes(b.AsSpan(0x80 + 24 + 64), 0x12345u);     // (a wrong one, as many old games have)
            File.WriteAllBytes(exe, b);
        }
        var before = File.ReadAllBytes(exe);
        File.SetAttributes(exe, FileAttributes.ReadOnly);

        Installer.Apply(Request(exe) with { Marks = Engines.LargeAddress });
        Assert.True(PeFile.Read(exe).LargeAddress);
        Assert.Equal(Engines.LargeAddress, Installer.GetState(exe).Engines);
        Assert.Equal(checksum ? ProgramMarks.Checksum(File.ReadAllBytes(exe), 0x80 + 88) : 0, BitConverter.ToUInt32(File.ReadAllBytes(exe), 0x80 + 88));
        Installer.Apply(Request(exe) with { Marks = Engines.LargeAddress });

        Installer.Apply(Request(exe));
        Assert.Equal(before, File.ReadAllBytes(exe));
        Assert.Equal(["game.exe"], Directory.GetFiles(t["game"]).Select(Path.GetFileName));
    }

    [Fact]
    public void MarksForOneCoreAndChangesMarksInAnyOrder()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe", text: "x");
        var before = File.ReadAllBytes(exe);
        foreach (var marks in new[] { Engines.OneCore, Engines.Marks, Engines.LargeAddress, Engines.OneCore, Engines.None, Engines.Marks, Engines.None })
        {
            Installer.Apply(Request(exe) with { Marks = marks });
            var pe = PeFile.Read(exe);
            Assert.Equal((marks.HasFlag(Engines.LargeAddress), marks.HasFlag(Engines.OneCore)), (pe.LargeAddress, pe.OneCore));
            Assert.Equal(marks, Installer.GetState(exe).Engines);
        }
        Assert.Equal(before, File.ReadAllBytes(exe));

        // a game that came with one of the marks keeps it
        ProgramMarks.Set(before, Engines.LargeAddress, true);
        File.WriteAllBytes(exe, before);
        Installer.Apply(Request(exe) with { Marks = Engines.Marks });
        Assert.Equal(Engines.OneCore, Installer.GetState(exe).Engines);
        Installer.Apply(Request(exe));
        Assert.Equal(before, File.ReadAllBytes(exe));
    }

    [Fact]
    public void LeavesAnUpdatedProgramAlone()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        Installer.Apply(Request(exe) with { Marks = Engines.LargeAddress });
        t.Pe(@"game\game.exe", text: "patch 1.1");
        var updated = File.ReadAllBytes(exe);
        Assert.Equal(Engines.None, Installer.GetState(exe).Engines);
        Installer.Apply(Request(exe));
        Assert.Equal(updated, File.ReadAllBytes(exe));
        Assert.False(File.Exists(t[@"game\WiReWrap.json"]));
    }

    [Fact]
    public void ARunningGameIsNotHalfChanged()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        using (new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<IOException>(() => Installer.Apply(Request(exe, File_(t, "DDraw.dll", Engines.DgDirectDraw)) with { Marks = Engines.LargeAddress }));
        Assert.False(File.Exists(t[@"game\DDraw.dll"]));
    }

    [Theory]
    [InlineData(InputApis.DirectInput, Engines.None, "Xidi.32.dll dinput.dll")]
    [InlineData(InputApis.DirectInput8 | InputApis.WinMm, Engines.None, "Xidi.32.dll dinput8.dll")]
    [InlineData(InputApis.WinMm, Engines.None, "Xidi.32.dll winmm.dll")]
    [InlineData(InputApis.WinMm, Engines.RealWinmm, "Xidi.32.dll dinput.dll dinput8.dll")]
    [InlineData(InputApis.None, Engines.None, "Xidi.32.dll dinput.dll dinput8.dll")]
    public void XidiTakesWhatTheGameAsksFor(InputApis input, Engines more, string expected) =>
        Assert.Equal(expected, string.Join(' ', Wrappers.Names(Engines.Xidi | more, Game(Bits.X86, input: input))));

    [Fact]
    public void ChoicesFitTheGameAndEachOther()
    {
        Assert.Equal(Engines.DgDirect3D8, Wrappers.DgVoodooFor(Game(Bits.X86, Engines.DgDirect3D8 | Engines.D3drm)));
        Assert.Equal(Engines.DgDirect3D9, Wrappers.DgVoodooFor(Game(Bits.X64, Engines.DgDirect3D8)));
        Assert.Equal(Engines.Xidi, Wrappers.Adjust(Engines.Xidi | Engines.DInputTo8, Engines.Xidi));
        Assert.Equal(Engines.DInputTo8, Wrappers.Adjust(Engines.Xidi | Engines.DInputTo8, Engines.DInputTo8));
        Assert.Equal(Engines.DgDirect3D8, Wrappers.Adjust(Engines.DgDirect3D8 | Engines.GlideSplash, Engines.DgGlide));
        Assert.Equal(["D3D9.dll"], Wrappers.Names(Engines.DgVoodoo | Engines.DInputTo8 | Engines.D3drm, Game(Bits.X64)));
        Assert.All(Wrappers.Names((Engines)~0 & ~Engines.RealWinmm, Game(Bits.X86, input: InputApis.WinMm)), n => Assert.Contains(n, Wrappers.FileNames));
    }

    [Fact]
    public void SeesGraphicsAndInputButNotThroughMiddlewareOrWrappers()
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe", text: "DDRAW.dll glide2x.dll D3DRM.DLL joyGetPosEx DirectSoundCreate");
        t.Pe("engine.dll", text: "dinput.dll");
        t.Pe("binkw32.dll", text: "d3d9.dll");
        t.Pe("D3D8.dll", text: "d3d8.dll");
        var a = GameAnalyzer.Analyze(exe, null);
        Assert.Equal(Engines.DgDirectDraw | Engines.DgGlide | Engines.D3drm, a.Graphics);
        Assert.Equal(InputApis.DirectInput | InputApis.WinMm, a.Input);
        Assert.Equal(Engines.Real, a.Recommended);
    }

    [Fact]
    public void DgVoodoosFileKeepsItsKeysAndExplanations()
    {
        using var t = new TempDir();
        var template = t["dgVoodoo.conf"];
        File.WriteAllText(template, "Version = 0x287\r\n\r\n[Glide]\r\n; help\r\n3DfxSplashScreen = false\r\n[DirectX]\r\nVideoCard   = internal3D\r\nVRAM = 256\r\n");
        var exe = t.Pe(@"game\game.exe");
        var f = OptionFile.ForGame(ComponentKind.DgVoodoo, exe, template);
        var card = DgVoodooOptions.All.First(o => o.Key == "VideoCard" && o.Section == "DirectX");
        Assert.Null(f.Get(card));
        f.Set(card, "geforce_9800_gt");
        f.Save();
        f = OptionFile.ForGame(ComponentKind.DgVoodoo, exe, template);
        Assert.Equal("geforce_9800_gt", f.Get(card));
        f.Set(card, null);
        f.Save();
        var text = File.ReadAllText(f.Path);
        Assert.Contains("VideoCard=internal3D", text);
        Assert.StartsWith("Version = 0x287", text);
        Assert.Contains("; help", text);
    }

    [Fact]
    public void ADamagedNoteStopsTheRemovalInsteadOfLeavingFilesBehind()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        File.WriteAllText(t[@"g\dinput.dll"], "own");
        var file = new WrapperFile("dinput.dll", SourceFile.Of(t.Pe("dinput.dll")), Engines.DInputTo8, "1");
        Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = [file] });
        var note = File.ReadAllText(t[@"g\WiReWrap.json"]);
        File.WriteAllText(t[@"g\WiReWrap.json"], note[..20]);
        Assert.Throws<UserException>(() => Installer.Apply(new InstallRequest(exe, null, null, null)));
        File.WriteAllText(t[@"g\WiReWrap.json"], note);
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal("own", File.ReadAllText(t[@"g\dinput.dll"]));
        Assert.Equal(2, Directory.GetFiles(t["g"]).Length);
    }

    [Fact]
    public void ALockedProgramFileIsReportedAsInUse()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var request = new InstallRequest(exe, null, null, null) { Wrappers = [new WrapperFile("dinput.dll", SourceFile.Of(t.Pe("dinput.dll")), Engines.DInputTo8, "1")] };
        using (new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.IsType<IOException>(Assert.Throws<UserException>(() => Elevation.Install(request)).InnerException);
        Elevation.Install(request);
        // what was set up can be taken out even if the program is gone
        File.Delete(exe);
        Elevation.Install(new InstallRequest(exe, null, null, null));
        Assert.Empty(Directory.GetFiles(t["g"]));
    }

    [Fact]
    public void WrapperOptionsAreConsistent() => Assert.All(DgVoodooOptions.All.Concat(XidiOptions.All).Concat(DxWndOptions.All).Concat(DxWrapperOptions.All), o =>
    {
        Assert.Null(o.Validate(o.Default));
        if (o.Type == OptionType.Choice) Assert.Contains(o.Default, o.Choices.Select(c => c.Value));
    });

    private static byte[] Zip(params string[] names)
    {
        var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
            foreach (var n in names) using (var s = z.CreateEntry(n).Open()) s.Write("x"u8);
        return m.ToArray();
    }

    private static Release Rel(string repo, string asset, byte[] data) =>
        new("1.0", asset, $"https://github.com/{repo}/releases/download/v1/{asset}", Convert.ToHexString(SHA256.HashData(data)), default, "", "");

    [Fact]
    public async Task UnpacksEachProjectAndLeavesOutWhatIsNotNeeded()
    {
        using var t = new TempDir();
        byte[] dg = Zip("MS/x86/DDraw.dll", "MS/x86/D3D9.dll", "MS/x64/D3D9.dll", "3Dfx/x86/Glide2x.dll", "3Dfx/x86/Napalm/Glide3x.dll", "dgVoodoo.conf", "dgVoodooCpl.exe"),
            xidi = Zip("Xidi-v1/Win32/Xidi.32.dll", "Xidi-v1/Win32/Xidi.HookModule.32.dll", "Xidi-v1/x64/Xidi.64.dll", "Xidi-v1/LICENSE"), di = [1, 2, 3];
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(u => u.Contains("dgVoodoo") ? dg : u.Contains("Xidi") ? xidi : di));
        await store.DownloadAsync(ComponentKind.DgVoodoo, Rel("dege-diosg/dgVoodoo2", "dgVoodoo1_0.zip", dg));
        await store.DownloadAsync(ComponentKind.Xidi, Rel("samuelgr/Xidi", "Xidi-v1.zip", xidi));
        await store.DownloadAsync(ComponentKind.DInputTo8, Rel("elishacloud/dinputto8", "dinput.dll", di));
        string[] Files(ComponentKind k) => [.. Directory.GetFiles(store.Folder(k)!, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(store.Folder(k)!, f)).Where(f => f.EndsWith(".dll") || f.EndsWith(".exe") || f.EndsWith(".conf")).Order(StringComparer.Ordinal)];
        Assert.Equal([@"3Dfx\x86\Glide2x.dll", @"MS\x64\D3D9.dll", @"MS\x86\D3D9.dll", @"MS\x86\DDraw.dll", "dgVoodoo.conf"], Files(ComponentKind.DgVoodoo));
        Assert.Equal([@"Win32\Xidi.32.dll", @"x64\Xidi.64.dll"], Files(ComponentKind.Xidi));
        Assert.Equal(["dinput.dll"], Files(ComponentKind.DInputTo8));
    }

    [Fact]
    public async Task TwoProgramsMayFetchTheSame()
    {
        using var t = new TempDir();
        var zip = Zip("Xidi-v1/Win32/Xidi.32.dll", "Xidi-v1/x64/Xidi.64.dll");
        var stores = Enumerable.Range(0, 8).Select(_ => new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(_ => zip))).ToList();
        await Task.WhenAll(stores.Select(s => Task.Run(() => s.DownloadAsync(ComponentKind.Xidi, Rel("samuelgr/Xidi", "Xidi-v1.zip", zip)))));
        Assert.Equal("1.0", stores[0].InstalledVersion(ComponentKind.Xidi));
        Assert.Single(Directory.GetFiles(t.Path, "Xidi.32.dll", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task RefusesAnAdditionWithAnotherChecksum()
    {
        using var t = new TempDir();
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(_ => Zip("d3drm.dll")));
        await Assert.ThrowsAsync<UserException>(() => store.EnsureExtraAsync(ExtraKind.D3drm));
        Assert.DoesNotContain(store.ExtraFiles(ExtraKind.D3drm), File.Exists);
    }

    // ---------------------------------------------------------------- DxWnd

    [Theory]
    [InlineData(Engines.DgDirectDraw, false, "DDraw.dll dxwnd.dll")]
    [InlineData(Engines.DgDirect3D8 | Engines.DgDirect3D9, true, "D3D8.dll D3D9.dll dxwnd.dll")]
    [InlineData(Engines.DgGlide, true, "opengl32.dll dxwnd.dll")]
    [InlineData(Engines.None, false, "DDraw.dll dxwnd.dll")]
    public void DxWndGetsALoaderForWhatTheGameKnows(Engines graphics, bool openGl, string expected) =>
        Assert.Equal(expected, string.Join(' ', Wrappers.Names(Engines.DxWnd, Game(Bits.X86, graphics) with { OpenGl = openGl })));

    [Fact]
    public void DxWndAndDgVoodooExcludeEachOther()
    {
        Assert.Equal(Engines.DxWnd, Wrappers.Adjust(Engines.DxWnd | Engines.DgVoodoo | Engines.GlideSplash, Engines.DxWnd));
        Assert.Equal(Engines.DgDirectDraw, Wrappers.Adjust(Engines.DxWnd | Engines.DgDirectDraw, Engines.DgDirectDraw));
        Assert.Equal(Engines.DxWnd, Wrappers.Adjust(Engines.DxWnd, Engines.DgDirectDraw));
        Assert.Empty(Wrappers.Names(Engines.DxWnd, Game(Bits.X64)));
    }

    [Fact]
    public void DxWndsBitsAreSetAndLeaveTheOthersAlone()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        Option O(string key, uint bit = 0) => DxWndOptions.All.Single(o => o.Key == key && o.Bit == bit);
        Option window = O("flagg0", 0x08000000), ratio = O("flagg0", 0x10), fps = O("maxfps0"), version = O("winver0");
        var f = OptionFile.ForGame(ComponentKind.DxWnd, exe);
        Assert.All(DxWndOptions.All, o => Assert.Null(f.Get(o)));
        f.Set(window, "false");
        f.Set(ratio, "true");
        f.Set(fps, "60");
        f.Set(version, "0");
        f.Save();
        f = OptionFile.ForGame(ComponentKind.DxWnd, exe);
        Assert.Equal(("false", "true", "60", "0"), (f.Get(window), f.Get(ratio), f.Get(fps), f.Get(version)));
        var ini = IniFile.Load(f.Path, true, IniFile.Ansi);
        Assert.Equal(0x40000000 | 0x10 | 0x1000 | 0x00400000, int.Parse(ini.Get("target", "flagg0")!));
        Assert.Equal("8", ini.Get("target", "flags0"));
        Assert.Equal("-2147483648", ini.Get("target", "flagv0"));
        foreach (var o in DxWndOptions.All) f.Set(o, null);
        Assert.All(DxWndOptions.All, o => Assert.Null(f.Get(o)));
        f.Save();
        ini = IniFile.Load(f.Path, true, IniFile.Ansi);
        Assert.Equal(("1207959552", "0", "0", "0"), (ini.Get("target", "flagg0"), ini.Get("target", "flags0"), ini.Get("target", "maxfps0"), ini.Get("target", "winver0")));
    }

    [Fact]
    public void DxWndsFileNamesTheProgramAndKeepsWhatIsThere()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        var store = new ComponentStore(new AppPaths(t.Path, t.Path));
        File.WriteAllText(t[@"game\dxwnd.dxw"], "[target]\r\npath0=C:\\old.exe\r\nsizx0=1024\r\n");
        var f = Wrappers.Settings(exe, Engines.None, Engines.DxWnd, store)!;
        f.Save();
        Assert.Equal("[target]\r\npath0=*\\game.exe\r\nsizx0=1024\r\n", File.ReadAllText(f.Path));
        Assert.Null(Wrappers.Settings(exe, Engines.DxWnd, Engines.DxWnd, store));
    }

    private const string Sha = "bad187d929b5ea17d2461bac8579246a28410d2e712ad1c32676b99155ea3da7";

    [Fact]
    public void ReadsWhatSourceForgeOffers()
    {
        static ComponentStore.SfAnswer Of(string file, string url, string? sha = Sha) => new(new(file, url, sha, "2026-10-16 21:26:29"));
        const string Url = "https://sourceforge.net/projects/dxwnd/files/Latest%20build/v2_06_16_build.rar/download";
        var r = ComponentStore.PickDxWnd(Of("/Latest build/v2_06_16_build.rar", Url));
        Assert.Equal(("2.06.16", "v2_06_16_build.rar", Sha, 2026), (r.Version, r.AssetName, r.Sha256, r.Published.Year));
        Assert.Equal("2.06.16.1", ComponentStore.PickDxWnd(Of("/a/v2_06_16_fx1_build.rar", Url)).Version);
        Assert.Throws<UserException>(() => ComponentStore.PickDxWnd(null));
        Assert.Throws<UserException>(() => ComponentStore.PickDxWnd(Of("/a/setup.exe", Url)));
        Assert.Throws<UserException>(() => ComponentStore.PickDxWnd(Of("/a/v2_06_16_build.rar", "https://example.com/x.rar")));
        Assert.Throws<UserException>(() => ComponentStore.PickDxWnd(Of("/a/v2_06_16_build.rar", Url, null)));
    }

    [Fact]
    public async Task TakesOnlyTheNeededFilesOutOfDxWndsPackage()
    {
        using var t = new TempDir();
        // (Windows' tar tells the format by the content, so a ZIP will do here)
        string[] needed = ["dxwnd.dll", "proxy/ddraw.dll", "proxy/d3d8.dll", "proxy/d3d9.dll", "proxy/opengl32.dll", "gpl-3.0.txt"];
        byte[] good = Zip([.. needed, "dxwnd.exe", "codecs/ir50_32.dll", "proxy/dinput.dll"]), bad = Zip("dxwnd.dll", "dxwnd.exe");
        Release R(byte[] d) => new("2.06.16", "v2_06_16_build.rar", "https://sourceforge.net/projects/dxwnd/files/x/download", Convert.ToHexString(SHA256.HashData(d)), default, "", "");
        await Assert.ThrowsAsync<UserException>(() => new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(_ => bad)).DownloadAsync(ComponentKind.DxWnd, R(bad)));
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(_ => good));
        Assert.Null(store.InstalledVersion(ComponentKind.DxWnd));
        await store.DownloadAsync(ComponentKind.DxWnd, R(good));
        var dir = store.Folder(ComponentKind.DxWnd)!;
        Assert.Equal(needed.Append("release.json").Order(StringComparer.Ordinal),
            Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/')).Order(StringComparer.Ordinal));
    }

    // ---------------------------------------------------------------- Microsoft's runtime

    [Fact]
    public void KnowsAnIncompleteRuntime()
    {
        using var t = new TempDir();
        Assert.False(VcRuntime.IsComplete(t.Path));
        foreach (var f in new[] { "vcruntime140.dll", "msvcp140.dll", "msvcp140_atomic_wait.dll", "concrt140.dll" }) File.WriteAllText(t[f], "");
        Assert.True(VcRuntime.IsComplete(t.Path));
        File.Delete(t["concrt140.dll"]);
        Assert.False(VcRuntime.IsComplete(t.Path));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1638, false)]
    [InlineData(3010, true)]
    [InlineData(1602, null)]
    [InlineData(1603, null)]
    public void ReadsTheSetupsExitCode(int code, bool? restart) => Assert.Equal(restart, VcRuntime.Judge(code));

    [Fact]
    public async Task RunsNothingWithoutMicrosoftsSignature()
    {
        using var t = new TempDir();
        var unsigned = t.Pe("setup.exe");
        Assert.False(VcRuntime.IsFromMicrosoft(unsigned));
        await Assert.ThrowsAsync<UserException>(() => VcRuntime.InstallAsync(Bits.X86, File.ReadAllBytes(unsigned)));
        // (a file of the .NET runtime carries the signature in itself)
        var signed = Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "coreclr.dll");
        Assert.True(VcRuntime.IsFromMicrosoft(signed));
        var changed = File.ReadAllBytes(signed);
        changed[changed.Length / 2] ^= 1;
        File.WriteAllBytes(t["changed.dll"], changed);
        Assert.False(VcRuntime.IsFromMicrosoft(t["changed.dll"]));
    }
}
