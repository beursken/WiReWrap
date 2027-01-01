using System.Security.Cryptography;
using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

/// <summary>The renderers for Unreal Engine 1, and D2DX and D2GL for Diablo II.</summary>
public class OneGameRendererTests
{
    private const string Gold = "?ConditionalDestroy@UObject@@QAEHXZ\0?AddRef@UObject@@UAGKXZ\0", Exec = "?Exec@URenderDevice@@UAEHPBGAAVFOutputDevice@@@Z\0";
    private static readonly string[] Packages = ["Unreal_226_Gold", "Unreal_224", "UnrealTournament", "DeusEx", "Nerf", "Klingon", "XComEnforcer", "HarryPotter"];
    private const string Ini = "[URL]\r\nPort=7777\r\n\r\n[Engine.Engine]\r\nGameRenderDevice=GlideDrv.GlideRenderDevice\r\nWindowedRenderDevice=SoftDrv.SoftwareRenderDevice\r\nRenderDevice=GlideDrv.GlideRenderDevice\r\n";

    internal static string Game(TempDir t, string name = "DeusEx.exe", string core = Gold + "?GUglyHackFlags@@3KA\0", string engine = Exec)
    {
        t.Pe(@"g\System\Core.dll", text: core);
        t.Pe(@"g\System\Engine.dll", text: engine);
        return t.Pe(@"g\System\" + name, text: "dsound.dll");
    }

    internal static void Keep(TempDir t, string components)
    {
        foreach (var p in Packages)
            foreach (var n in new[] { "D3D9Drv", "D3D10Drv", "OpenGL1xDrv" })
            {
                t.Pe($@"{components}\UnrealEngine1Renderers\30.1.1\{p}\{n}.dll", text: p + n);
                File.WriteAllText(t[$@"{components}\UnrealEngine1Renderers\30.1.1\{p}\{n}.int"], n);
                Directory.CreateDirectory(t[$@"{components}\UnrealEngine1Renderers\30.1.1\{p}\d3d10drv"]);
                File.WriteAllText(t[$@"{components}\UnrealEngine1Renderers\30.1.1\{p}\d3d10drv\hdr.fx"], "fx");
            }
        foreach (var f in new[] { @"d2dx\0.103.4\glide3x.dll", @"d2dx\0.103.4\d2fps.dll", @"d2gl\1.3.3\glide3x.dll" }) t.Pe($@"{components}\{f}", text: f);
        foreach (var f in new[] { @"d2dx\0.103.4\d2fps.ini", @"d2dx\0.103.4\licenses\LICENSE.txt", @"d2gl\1.3.3\d2gl.mpq", @"d2gl\1.3.3\LICENSE.md" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(t[$@"{components}\{f}"])!);
            File.WriteAllText(t[$@"{components}\{f}"], f);
        }
        foreach (var f in new[] { @"UnrealEngine1Renderers\30.1.1", @"d2dx\0.103.4", @"d2gl\1.3.3" })
            File.WriteAllText(t[$@"{components}\{f}\release.json"], """{"Version":"1","AssetName":"a.zip","Url":"","Notes":"","Page":""}""");
    }

    private static ComponentStore Store(TempDir t)
    {
        Keep(t, @"home\data\components");
        return new ComponentStore(new AppPaths(t[@"home\data"], t["home"]));
    }

    private static InstallRequest Request(string exe, ComponentStore store, Engines engine)
    {
        var a = GameAnalyzer.Analyze(exe, null);
        return new(exe, null, null, null) { Wrappers = Wrappers.Files(engine, a, store), Tree = Wrappers.Tree(engine, a, store) };
    }

    private static string[] All(TempDir t) => [.. Directory.GetFiles(t["g"], "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(t["g"], f)).Order(StringComparer.OrdinalIgnoreCase)];

    [Theory]
    [InlineData("Unreal.exe", Gold, "", true, "Unreal_226_Gold")]
    [InlineData("Unreal.exe", "?ConditionalDestroy@UObject@@QAEXXZ\0", "?Precache@URenderDevice@@UAEXPAVULevel@@@Z\0", true, "Unreal_224")]
    // (OldUnreal's 227 has other functions altogether)
    [InlineData("Unreal.exe", "?ConditionalDestroy@UObject@@UAEHXZ\0", "", true, null)]
    [InlineData("UnrealTournament.exe", Gold + "?GSecondsPerCycle@@3MA\0", "?Placeholder@URenderDevice@@UAEXXZ\0", true, "UnrealTournament")]
    [InlineData("DeusEx.exe", Gold + "?GUglyHackFlags@@3KA\0", Exec, true, "DeusEx")]
    [InlineData("DeusEx.exe", Gold, "", true, null)]
    [InlineData("UnrealEd.exe", Gold, "", false, null)]
    [InlineData("Rune.exe", Gold, "", false, null)]
    public void TheGameTellsItsVersionByItsFunctions(string exe, string core, string engine, bool isGame, string? package)
    {
        using var t = new TempDir();
        var a = GameAnalyzer.Analyze(Game(t, exe, core, engine), null);
        Assert.Equal((isGame, package), (a.IsUnreal, a.UnrealPackage));
        var o = Suitability.Of(Engines.ForUnreal, a, null, []);
        Assert.Equal((package is null, !isGame || package is null, isGame && package is null), (o is not null, o?.IsCertain ?? false, o?.CanChange ?? false));
    }

    [Fact]
    public void ThePatchOfOldUnrealIsLeftAlone()
    {
        using var t = new TempDir();
        var exe = Game(t, "UnrealTournament.exe", Gold + "?GSecondsPerCycle@@3MA\0", "?Placeholder@URenderDevice@@UAEXXZ\0");
        t.Pe(@"g\System\XOpenGLDrv.dll");
        Assert.Equal((true, null), UnrealEngine.Look(exe));
    }

    [Fact]
    public void OneRendererIsPutThereAndGoesWithoutATrace()
    {
        using var t = new TempDir();
        var (exe, store) = (Game(t), Store(t));
        t.Pe(@"g\System\D3D9Drv.dll", text: "d3d9.dll of the game's own");
        var (before, own) = (All(t), File.ReadAllBytes(t[@"g\System\D3D9Drv.dll"]));
        Assert.True(GameAnalyzer.Analyze(exe, null).Graphics.HasFlag(Engines.DgDirect3D9));
        foreach (var (engine, files) in new[]
        {
            (Engines.UnrealDirect3D10, new[] { "D3D10Drv.dll", "D3D10Drv.int", @"d3d10drv\hdr.fx" }),
            (Engines.UnrealDirect3D9, ["D3D9Drv.dll", "D3D9Drv.int"]),
            (Engines.UnrealOpenGl, ["OpenGL1xDrv.dll", "OpenGL1xDrv.int"]),
        })
        {
            Installer.Apply(Request(exe, store, engine));
            var s = Installer.GetState(exe);
            Assert.Equal((engine, engine, "30.1.1"), (s.Engines, s.Wanted, s.UnrealVersion));
            Assert.All(files, f => Assert.True(File.Exists(t[@"g\System\" + f]), f));
            Assert.Equal(engine == Engines.UnrealDirect3D10, Directory.Exists(t[@"g\System\d3d10drv"]));
            Assert.Equal(engine != Engines.UnrealDirect3D9, File.ReadAllBytes(t[@"g\System\D3D9Drv.dll"]).SequenceEqual(own));
            // (what was put there says nothing about the game)
            Assert.Equal(engine != Engines.UnrealDirect3D9, GameAnalyzer.Analyze(exe, null).Graphics.HasFlag(Engines.DgDirect3D9));
        }
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(before, All(t));
        Assert.Equal(own, File.ReadAllBytes(t[@"g\System\D3D9Drv.dll"]));
    }

    [Fact]
    public void OpenGlDrvTakesThePlaceOfTheOneThatTheGameBrings()
    {
        using var t = new TempDir();
        var (exe, store) = (Game(t), Store(t));
        t.Pe(@"g\System\OpenGLDrv.dll", text: "opengl32.dll of the game");
        File.WriteAllText(t[@"g\System\OpenGLDrv.int"], "game");
        var (dll, text) = (store.ExtraFiles(ExtraKind.OpenGlDrvDeusEx).First(), store.ExtraFiles(ExtraKind.OpenGlDrvDeusEx).Last());
        Directory.CreateDirectory(Path.GetDirectoryName(dll)!);
        File.Copy(t.Pe("new.dll", text: "opengl32.dll, newer"), dll);
        File.WriteAllText(text, "newer");
        var (before, own) = (All(t), File.ReadAllBytes(t[@"g\System\OpenGLDrv.dll"]));
        Assert.Equal("", Installer.GetState(exe).ForeignWrappers);
        Assert.Equal([ExtraKind.OpenGlDrvDeusEx], Wrappers.NeededExtras(Engines.UnrealOpenGlDrv, GameAnalyzer.Analyze(exe, null)));
        Assert.Empty(Wrappers.Needed(Engines.UnrealOpenGlDrv, GameAnalyzer.Analyze(exe, null)));
        Installer.Apply(Request(exe, store, Engines.UnrealOpenGlDrv));
        Assert.Equal((Engines.UnrealOpenGlDrv, null), (Installer.GetState(exe).Engines, Installer.GetState(exe).UnrealVersion));
        Assert.Equal((File.ReadAllText(text), true), (File.ReadAllText(t[@"g\System\OpenGLDrv.int"]), File.ReadAllBytes(dll).SequenceEqual(File.ReadAllBytes(t[@"g\System\OpenGLDrv.dll"]))));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(before, All(t));
        Assert.Equal(own, File.ReadAllBytes(t[@"g\System\OpenGLDrv.dll"]));
        Assert.Equal("game", File.ReadAllText(t[@"g\System\OpenGLDrv.int"]));
        // the user had put the same one there before
        File.Copy(dll, t[@"g\System\OpenGLDrv.dll"], true);
        File.Copy(text, t[@"g\System\OpenGLDrv.int"], true);
        Installer.Apply(Request(exe, store, Engines.UnrealOpenGlDrv));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(before, All(t));
        Assert.Equal(File.ReadAllBytes(dll), File.ReadAllBytes(t[@"g\System\OpenGLDrv.dll"]));
    }

    [Fact]
    public void OpenGlDrvIsEnteredInFourPlacesAndOnlyForGamesItWasMadeFor()
    {
        using var t = new TempDir();
        var file = t["Game.ini"];
        var all = Ini + "ViewportManager=WinDrv.WindowsClient\r\nRender=Render.Render\r\n";
        File.WriteAllText(file, all);
        static void Write(IReadOnlyList<FixEdit> edits) { foreach (var e in edits) e.Write(); }
        var (edits, before) = UnrealEngine.Choosing(file, Engines.UnrealOpenGlDrv, null);
        Write(edits);
        var now = File.ReadAllText(file);
        Assert.All(new[] { "GameRenderDevice=OpenGLDrv.OpenGLRenderDevice", "WindowedRenderDevice=OpenGLDrv.OpenGLRenderDevice", "ViewportManager=OpenGLDrv.OpenGLWindowsClient", "\nRender=OpenGLDrv.OpenGLRender\r" }, s => Assert.Contains(s, now));
        // another renderer draws in the window of the game again
        (edits, before) = UnrealEngine.Choosing(file, Engines.UnrealDirect3D9, before);
        Write(edits);
        Assert.Equal(all.Replace("GameRenderDevice=GlideDrv.GlideRenderDevice", "GameRenderDevice=D3D9Drv.D3D9RenderDevice").Replace("WindowedRenderDevice=SoftDrv.SoftwareRenderDevice", "WindowedRenderDevice=D3D9Drv.D3D9RenderDevice"), File.ReadAllText(file));
        Write(UnrealEngine.Restoring(file, before));
        Assert.Equal(all, File.ReadAllText(file));

        var deus = GameAnalyzer.Analyze(Game(t), null);
        static Computer Pc(string card) => new() { Cards = [new(card, "", 0, null, null)] };
        Assert.Null(Suitability.Of(Engines.UnrealOpenGlDrv, deus, Pc("NVIDIA GeForce RTX 4090"), []));
        Assert.True(Suitability.Of(Engines.UnrealOpenGlDrv, deus, Pc("Intel(R) UHD Graphics"), [])!.IsCertain);
        Assert.True(Suitability.Of(Engines.UnrealOpenGlDrv, deus with { UnrealPackage = "HarryPotter" }, null, [])!.IsCertain);
    }

    [Fact]
    public void ARendererDrawsWith32BitsUntilItIsTakenOut()
    {
        using var t = new TempDir();
        var file = t["Game.ini"];
        var all = Ini + "\r\n[WinDrv.WindowsClient]\r\nWindowedColorBits=16\r\nFullscreenColorBits=16\r\n";
        File.WriteAllText(file, all);
        static void Write(IReadOnlyList<FixEdit> edits) { foreach (var e in edits) e.Write(); }
        var (edits, before) = UnrealEngine.Choosing(file, Engines.UnrealDirect3D10, null);
        Write(edits);
        (edits, before) = UnrealEngine.Choosing(file, Engines.UnrealOpenGl, before);
        Write(edits);
        Assert.Contains("WindowedColorBits=32\r\nFullscreenColorBits=32\r\n", File.ReadAllText(file));
        Write(UnrealEngine.Restoring(file, before));
        Assert.Equal(all, File.ReadAllText(file));
        // what was there before is left as it is, also if nobody knows any more what that was
        File.WriteAllText(file, all.Replace("=16", "=32"));
        (edits, before) = UnrealEngine.Choosing(file, Engines.UnrealDirect3D9, null);
        Write(edits);
        Write(UnrealEngine.Restoring(file, before));
        Assert.Equal(all.Replace("=16", "=32"), File.ReadAllText(file));
        Assert.DoesNotContain(UnrealEngine.Restoring(file, null), e => e.Key.EndsWith("ColorBits"));
    }

    [Fact]
    public void WhatAnUpdateOfTheGameOrTheUserHasPutThereIsNotLost()
    {
        using var t = new TempDir();
        t.Pe(@"g\Game.exe", text: "ddraw.dll");
        var (dir, glide, ini, backup) = (t["g"], t[@"g\glide3x.dll"], t[@"g\d2fps.ini"], t[@"g\WiReWrap-backup\glide3x.dll"]);
        IReadOnlyList<TreeFile> Files(string version)
        {
            File.WriteAllText(t["dll" + version], "dll " + version);
            File.WriteAllText(t["ini" + version], "ini " + version);
            return [new("glide3x.dll", SourceFile.Of(t["dll" + version]), Engines.D2dx), new("d2fps.ini", SourceFile.Of(t["ini" + version]), Engines.D2dx)];
        }
        File.WriteAllText(glide, "game 1");
        FileTree.Put(dir, Files("1"));
        // while it is set up
        File.WriteAllText(glide, "game 2");
        File.WriteAllText(ini, "ini 1 with changes");
        Assert.Contains(backup + "-1", FileTree.Touched(dir, Files("2")));
        FileTree.Put(dir, Files("2"));
        Assert.Equal(("dll 2", "game 2", "game 1", "ini 1 with changes"), (File.ReadAllText(glide), File.ReadAllText(backup), File.ReadAllText(backup + "-1"), File.ReadAllText(ini)));
        FileTree.Clear(dir, []);
        Assert.Equal(("game 2", "ini 1 with changes"), (File.ReadAllText(glide), File.ReadAllText(ini)));
        // a new version of ours takes the place of the older one and makes no backup of it
        FileTree.Put(dir, Files("1"));
        FileTree.Put(dir, Files("2"));
        Assert.Equal(("dll 2", "game 2", false), (File.ReadAllText(glide), File.ReadAllText(backup), File.Exists(backup + "-2")));
        // changed and taken out: the backup is still there, and the next one does not replace it
        File.WriteAllText(glide, "mod");
        FileTree.Clear(dir, []);
        FileTree.Put(dir, Files("2"));
        Assert.Equal(("mod", "game 2"), (File.ReadAllText(backup), File.ReadAllText(backup + "-2")));
    }

    [Fact]
    public void TheGameIsToldWhichRendererToUseAndForgetsIt()
    {
        using var t = new TempDir();
        var exe = Game(t);
        var folders = new GameFolders(Path.GetDirectoryName(exe)!, "", "");
        File.WriteAllText(t[@"g\System\Default.ini"], Ini);
        Assert.Null(UnrealEngine.SettingsOf(folders, exe));
        File.WriteAllText(t[@"g\System\Another.ini"], Ini);
        File.WriteAllText(t[@"g\System\DeusEx.ini"], Ini);
        var file = UnrealEngine.SettingsOf(folders, exe)!;
        Assert.Equal("DeusEx.ini", Path.GetFileName(file));
        void Write(IReadOnlyList<FixEdit> edits) { foreach (var e in edits) { Assert.True(e.IsAllowedFor(exe)); e.Write(); } }

        var (edits, before) = UnrealEngine.Choosing(file, Engines.UnrealDirect3D9, null);
        Write(edits);
        Assert.Equal(Ini.Replace("GameRenderDevice=GlideDrv.GlideRenderDevice", "GameRenderDevice=D3D9Drv.D3D9RenderDevice").Replace("SoftDrv.SoftwareRenderDevice", "D3D9Drv.D3D9RenderDevice"), File.ReadAllText(file));
        // the next one remembers what the game had at first
        (edits, before) = UnrealEngine.Choosing(file, Engines.UnrealOpenGl, before);
        Write(edits);
        Assert.Contains("GameRenderDevice=OpenGL1xDrv.OpenGLRenderDevice\r\n", File.ReadAllText(file));
        Write(UnrealEngine.Restoring(file, before));
        Assert.Equal(Ini, File.ReadAllText(file));
        // what the user has chosen since stays
        Assert.Empty(UnrealEngine.Restoring(file, before));
        // without a note, the game gets a renderer that it has
        Write(edits);
        Write(UnrealEngine.Restoring(file, null));
        Assert.Contains("GameRenderDevice=SoftDrv.SoftwareRenderDevice\r\n", File.ReadAllText(file));
    }

    [Fact]
    public void DiabloGetsOneOfTheTwoAndIsStartedWithGlide()
    {
        using var t = new TempDir();
        var (exe, store) = (t.Pe(@"g\Game.exe", text: "ddraw.dll"), Store(t));
        Assert.True(Suitability.Of(Engines.D2dx, GameAnalyzer.Analyze(exe, null), null, [])!.IsCertain);
        File.WriteAllText(t[@"g\d2data.mpq"], "x");
        var a = GameAnalyzer.Analyze(exe, null);
        Assert.Null(Suitability.Of(Engines.D2dx, a, null, []));
        Assert.Equal(Engines.D2gl, Wrappers.Adjust(Engines.D2dx | Engines.D2gl, Engines.D2gl, a));
        Assert.Equal(Engines.DgGlide, Wrappers.Adjust(Engines.D2gl | Engines.DgGlide, Engines.DgGlide, a));
        Installer.Apply(Request(exe, store, Engines.D2dx));
        Assert.Equal(["d2data.mpq", "d2fps.dll", "d2fps.ini", "Game.exe", "Glide3x.dll", "WiReWrap-files.json", "WiReWrap.json"], All(t));
        Installer.Apply(Request(exe, store, Engines.D2gl));
        Assert.Equal(["d2data.mpq", "d2gl.mpq", "Game.exe", "Glide3x.dll", "WiReWrap-files.json", "WiReWrap.json"], All(t));
        var s = Installer.GetState(exe);
        Assert.Equal((Engines.D2gl, null, "1.3.3"), (s.Engines, s.D2dxVersion, s.D2glVersion));
        Assert.Equal(("", "-3dfx"), (FileMarks.StartArguments(exe), FileMarks.StartArguments(exe, s.Engines)));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(["d2data.mpq", "Game.exe"], All(t));
    }

    [Theory]
    [InlineData(Engines.UnrealDirect3D9, null, null)]
    [InlineData(Engines.UnrealDirect3D10, null, "Unreal Engine 1 Renderers")]
    [InlineData(Engines.D2dx, null, "D2DX")]
    [InlineData(Engines.D2gl, null, "D2GL")]
    [InlineData(Engines.D2gl, "14.0.1", null)]
    public void TheRuntimeIsAskedForOnlyWhereItIsNeeded(Engines engine, string? version, string? name) => Assert.Equal(name, VcRuntime.LackedBy(engine, version));

    [Fact]
    public void TheOldDirectXFilesAreAskedForByDirect3D10()
    {
        using var t = new TempDir();
        var exe = Game(t);
        File.WriteAllBytes(t[@"g\System\D3D10Drv.dll"], TempDir.PeThatAsksFor("d3dx10_43.dll"));
        Assert.Equal([OldPart.DirectX], OldParts.Missing(exe, Bits.X86, new(t["windows"], t["sxs"]), () => false));
    }

    // ---------------------------------------------------------------- the packages

    private static string Asset(string repository, string name, byte[]? package) =>
        $$"""{"name":"{{name}}","browser_download_url":"https://github.com/{{repository}}/{{name}}","digest":{{(package is null ? "null" : $"\"sha256:{Convert.ToHexString(SHA256.HashData(package))}\"")}}}""";

    [Fact]
    public async Task EveryGameHasAPackageOfItsOwn()
    {
        const string Repository = "theastropath/UnrealEngine1Renderers";
        string[] files = ["D3D10Drv.dll", "D3D10Drv.int", "D3D9Drv.dll", "D3D9Drv.int", "OpenGL1xDrv.dll", "OpenGL1xDrv.int", "d3d10drv/hdr.fx", "d3d10drv/../evil.fx", "setup.exe"];
        var packages = Packages.Append("Rune").ToDictionary(p => p + ".zip", p => Fake.Zip(Encoding.ASCII.GetBytes(p), files));
        string Answer(string? without = null) => $$"""{"tag_name":"v30.1.1","html_url":"","assets":[{{string.Join(',', packages.Select(p => Asset(Repository, p.Key, p.Key == without ? null : p.Value)))}}]}""";
        using var t = new TempDir();
        var (answer, asked) = (Answer(), new List<string>());
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(url =>
        {
            if (url.Contains("api.github.com")) return Encoding.UTF8.GetBytes(answer);
            asked.Add(url.Split('/')[^1]);
            return packages.GetValueOrDefault(url.Split('/')[^1]);
        }));
        var release = await store.GetLatestAsync(ComponentKind.UnrealRenderers);
        Assert.Equal(("30.1.1", 8), (release.Version, release.Parts!.Count));
        var (good, last) = (packages["DeusEx.zip"], 0.0);
        // one of them is not what it should be: nothing is kept
        packages["DeusEx.zip"] = Fake.Zip("other"u8, files);
        await Assert.ThrowsAsync<UserException>(() => store.DownloadAsync(ComponentKind.UnrealRenderers, release));
        Assert.Null(store.InstalledVersion(ComponentKind.UnrealRenderers));
        packages["DeusEx.zip"] = good;
        asked.Clear();
        await store.DownloadAsync(ComponentKind.UnrealRenderers, release, new Progress(p => last = p));
        Assert.Equal((1.0, 8), (last, asked.Count));
        Assert.DoesNotContain("Rune.zip", asked);
        var folder = store.Folder(ComponentKind.UnrealRenderers)!;
        Assert.Equal("DeusEx", File.ReadAllText(Path.Combine(folder, "DeusEx", "D3D9Drv.dll")));
        Assert.Equal("Nerf", File.ReadAllText(Path.Combine(folder, "Nerf", "d3d10drv", "hdr.fx")));
        Assert.DoesNotContain(Directory.GetFiles(t.Path, "*", SearchOption.AllDirectories), f => Path.GetFileName(f) is "evil.fx" or "setup.exe");
        // a single one without a checksum is enough to ask
        answer = Answer(without: "Nerf.zip");
        release = await store.GetLatestAsync(ComponentKind.UnrealRenderers);
        await Assert.ThrowsAsync<UserException>(() => store.DownloadAsync(ComponentKind.UnrealRenderers, release));
    }

    private sealed class Progress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    [Theory]
    [InlineData(ComponentKind.D2dx, "Jarcho/d2dx", "v0.103.4", "d2dx-2024-02-25.zip", "d2dx-2024-02-25-external-res.zip", "1A78")]
    [InlineData(ComponentKind.D2gl, "bayaraa/d2gl", "v1.3.3", "D2GL.v1.3.3.zip", "Source.zip", "3386")]
    public async Task PackagesWithoutAChecksumAreKnownByOneFromHere(ComponentKind kind, string repository, string tag, string name, string other, string sum)
    {
        string Answer(string t) => $$"""{"tag_name":"{{t}}","html_url":"","assets":[{{string.Join(',', new[] { other, name }.Select(n => $$"""{"name":"{{n}}","browser_download_url":"https://github.com/{{repository}}/releases/download/{{t}}/{{n}}","digest":null}"""))}}]}""";
        using var t = new TempDir();
        var answer = Answer(tag);
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(url => url.Contains("api.github.com") ? Encoding.UTF8.GetBytes(answer) : Fake.Zip("x"u8, "glide3x.dll", "d2fps.dll", "d2gl.mpq")));
        var release = await store.GetLatestAsync(kind);
        Assert.Equal(name, release.AssetName);
        Assert.StartsWith(sum, release.Sha256, StringComparison.OrdinalIgnoreCase);
        // another file at that address is refused, and another version is asked about
        await Assert.ThrowsAsync<UserException>(() => store.DownloadAsync(kind, release, unverified: true));
        answer = Answer("v9.9");
        Assert.Null((await store.GetLatestAsync(kind)).Sha256);
    }

    [Theory]
    [InlineData("glide3x.dll", "glide3x.dll")]
    [InlineData("d2gl.mpq", "d2gl.mpq")]
    [InlineData("licenses/LICENSE.txt", @"licenses\LICENSE.txt")]
    [InlineData("ddraw.dll", null)]
    [InlineData("../glide3x.dll", null)]
    public void OnlyWhatIsNeededIsTaken(string entry, string? expected) => Assert.Equal(expected, ComponentStore.Wanted(ComponentKind.D2gl, entry));
}
