using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

/// <summary>GD3D11 and LegacyAltRenderer, which bring many files with them.</summary>
public class GothicRendererTests
{
    private static readonly string[] Files = ["ddraw.dll", "assimp-vc143-mt.dll", @"GD3D11\Bin\g1.dll", @"GD3D11\Bin\g2a.dll", @"GD3D11\shaders\deep\a.hlsl", @"GD3D11\look.ini"];

    /// <summary>A program with the numbers by which the renderers know the report version.</summary>
    private static string Program(TempDir t, string name, bool isKnown = true)
    {
        t.Pe(@"Gothic\System\vdfs32g.dll");
        var exe = t.Pe($@"Gothic\System\{name}", text: "ddraw.dll");
        if (isKnown)
        {
            var b = File.ReadAllBytes(exe);
            BitConverter.TryWriteBytes(b.AsSpan(0x168), 0x3D4318);
            File.WriteAllBytes(exe, b);
        }
        return exe;
    }

    private static ComponentStore Store(TempDir t, ComponentKind kind = ComponentKind.Gd3d11, string version = "1.0", string mark = "one", params string[] more)
    {
        var folder = $@"home\data\components\{(kind == ComponentKind.Gd3d11 ? "GD3D11" : "LegacyAltRenderer")}\{version}\";
        foreach (var f in (kind == ComponentKind.Gd3d11 ? Files : ["ddraw.dll", "dxvk2.dll", "wined3d.dll"]).Concat(more)) t.Pe(folder + f, text: f + mark);
        File.WriteAllText(t[folder + "release.json"], "{}");
        return new ComponentStore(new AppPaths(t[@"home\data"], t["home"]));
    }

    private static InstallRequest Request(string exe, ComponentStore store, Engines engine)
    {
        var a = GameAnalyzer.Analyze(exe, null);
        return new(exe, null, null, null) { Wrappers = Wrappers.Files(engine, a, store), Tree = Wrappers.Tree(engine, a, store) };
    }

    private static string[] All(string folder) => [.. Directory.GetFileSystemEntries(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Order(StringComparer.OrdinalIgnoreCase)];

    [Fact]
    public void AllFilesComeAndGoAgain()
    {
        using var t = new TempDir();
        var (exe, store) = (Program(t, "Gothic2.exe"), Store(t, more: @"Data\snow.vdf"));
        var before = All(t["Gothic"]);
        Installer.Apply(Request(exe, store, Engines.Gd3d11));
        Assert.Equal((Engines.Gd3d11, "1.0", Engines.None), (Installer.GetState(exe).Engines, Installer.GetState(exe).Gd3d11Version, Installer.GetState(exe).Lost));
        Assert.True(File.Exists(t[@"Gothic\System\GD3D11\shaders\deep\a.hlsl"]) && File.Exists(t[@"Gothic\Data\snow.vdf"]));
        // what the renderer brings does not pass for the game's own
        Assert.Equal((Engines.DgDirectDraw, NewDirect3D.None), (GameAnalyzer.Analyze(exe, null).Graphics, GameAnalyzer.Analyze(exe, null).Newer));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        // (the folder Data was not there before)
        Assert.Equal(before, All(t["Gothic"]).Except(["Data"]));
    }

    [Fact]
    public void AFileOfTheUsersOwnComesBackAndAChangedOneStays()
    {
        using var t = new TempDir();
        var (exe, store) = (Program(t, "Gothic2.exe"), Store(t));
        t.Pe(@"Gothic\System\GD3D11\Bin\g1.dll", text: "mine");
        File.Copy(t[@"home\data\components\GD3D11\1.0\GD3D11\Bin\g2a.dll"], t[@"Gothic\System\GD3D11\Bin\g2a.dll"]);
        Installer.Apply(Request(exe, store, Engines.Gd3d11));
        Assert.EndsWith("g1.dllone", File.ReadAllText(t[@"Gothic\System\GD3D11\Bin\g1.dll"]));
        File.WriteAllText(t[@"Gothic\System\GD3D11\UserSettings.ini"], "[General]");
        File.WriteAllText(t[@"Gothic\System\GD3D11\look.ini"], "changed");
        // setting up again leaves the settings as they are
        Installer.Apply(Request(exe, store, Engines.Gd3d11));
        Assert.Equal("changed", File.ReadAllText(t[@"Gothic\System\GD3D11\look.ini"]));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.EndsWith("mine", File.ReadAllText(t[@"Gothic\System\GD3D11\Bin\g1.dll"]));
        Assert.Equal(["Bin", @"Bin\g1.dll", @"Bin\g2a.dll", "look.ini", "UserSettings.ini"], All(t[@"Gothic\System\GD3D11"]));
        Assert.False(Directory.Exists(t[@"Gothic\System\WiReWrap-backup"]));
    }

    [Fact]
    public void ANewVersionTakesAwayWhatTheOldOneAloneHad()
    {
        using var t = new TempDir();
        var exe = Program(t, "Gothic2.exe");
        Installer.Apply(Request(exe, Store(t, more: "AntTweakBar.dll"), Engines.Gd3d11));
        Installer.Apply(Request(exe, Store(t, version: "2.0", mark: "two"), Engines.Gd3d11));
        Assert.False(File.Exists(t[@"Gothic\System\AntTweakBar.dll"]));
        Assert.EndsWith("g1.dlltwo", File.ReadAllText(t[@"Gothic\System\GD3D11\Bin\g1.dll"]));
        Installer.Apply(Request(exe, Store(t, ComponentKind.AltRenderer), Engines.AltRenderer));
        Assert.Equal(["ddraw.dll", "dxvk2.dll", "Gothic2.exe", "vdfs32g.dll", "wined3d.dll", "WiReWrap.json", "WiReWrap-files.json"], t.Names(@"Gothic\System").Order(StringComparer.OrdinalIgnoreCase).Select(n => n == "DDraw.dll" ? "ddraw.dll" : n).OrderBy(n => n.Replace('-', '~'), StringComparer.OrdinalIgnoreCase));
        Assert.False(Directory.Exists(t[@"Gothic\System\GD3D11"]));
    }

    [Fact]
    public void IfAFileCannotBeReplacedNothingChanges()
    {
        using var t = new TempDir();
        var (exe, store) = (Program(t, "Gothic2.exe"), Store(t));
        t.Pe(@"Gothic\System\ddraw.dll", text: "game");
        var before = All(t["Gothic"]);
        using (new FileStream(t[@"Gothic\System\ddraw.dll"], FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<Exception>(() => Installer.Apply(Request(exe, store, Engines.Gd3d11)));
        Assert.Equal(before, All(t["Gothic"]));
        Installer.Apply(Request(exe, store, Engines.Gd3d11));
        File.Delete(t[@"Gothic\System\GD3D11\Bin\g2a.dll"]);
        Assert.Equal((Engines.Gd3d11, "g2a.dll"), (Installer.GetState(exe).Lost, Installer.GetState(exe).LostFiles));
        Installer.Apply(Request(exe, store, Engines.Gd3d11));
        Assert.Equal(Engines.None, Installer.GetState(exe).Lost);
    }

    /// <summary>With administrator rights, a folder that stands for one of Windows must not be written to, not even by a list that came with the game.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFolderThatLeadsToWindowsIsRefused(bool isRestore)
    {
        using var t = new TempDir();
        var exe = Program(t, "Gothic2.exe");
        var request = isRestore ? new InstallRequest(exe, null, null, null) : Request(exe, Store(t), Engines.Gd3d11);
        Elevation.CheckPlaces(new ElevatedJob(request));
        var link = t[@"Gothic\System\GD3D11"];
        using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, Environment.GetFolderPath(Environment.SpecialFolder.Windows)]) { CreateNoWindow = true })!) p.WaitForExit();
        Assert.True(Directory.Exists(link));
        try
        {
            if (isRestore) File.WriteAllText(t[@"Gothic\System\WiReWrap-files.json"], System.Text.Json.JsonSerializer.Serialize(new { Files = new Dictionary<string, string> { [@"GD3D11\none\x.dll"] = "0" } }));
            Assert.Throws<UserException>(() => Elevation.CheckPlaces(new ElevatedJob(request)));
        }
        // (only the link itself)
        finally { Directory.Delete(link); }
    }

    [Theory]
    [InlineData(@"..\x.dll")]
    [InlineData(@"..\Data\..\..\x.dll")]
    [InlineData(@"C:\x.dll")]
    [InlineData(@"GD3D11\x.exe")]
    [InlineData(@"GD3D11\\x.dll")]
    [InlineData("a:b")]
    [InlineData("")]
    public void NothingGoesElsewhere(string path)
    {
        using var t = new TempDir();
        var exe = Program(t, "Gothic2.exe");
        var source = SourceFile.Of(t.Pe("x.dll"));
        Assert.False(FileTree.IsAllowed(t[@"Gothic\System"], path));
        Assert.Throws<UserException>(() => Installer.Apply(new InstallRequest(exe, null, null, null) { Tree = [new(path, source, Engines.Gd3d11)] }));
        // a list that came with the game is not believed either
        File.WriteAllText(t[@"Gothic\System\WiReWrap-files.json"], System.Text.Json.JsonSerializer.Serialize(new { Files = new Dictionary<string, string> { [path] = source.Sha256 } }));
        Assert.Throws<UserException>(() => Installer.Apply(new InstallRequest(exe, null, null, null)));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("[DEBUG]\r\nFixBink=True\r\n", "[DEBUG]\r\nFixBink=True\r\n")]
    public void SystemPackIsAsItWasBeforeLegacyAltRenderer(string? before, string? after)
    {
        using var t = new TempDir();
        var (exe, store, ini) = (Program(t, "Gothic2.exe"), Store(t, ComponentKind.AltRenderer), t[@"Gothic\System\SystemPack.ini"]);
        if (before is not null) File.WriteAllText(ini, before);
        Installer.Apply(Request(exe, store, Engines.AltRenderer));
        // (this is what the renderer writes when the game starts)
        File.WriteAllText(ini, "[DEBUG]\r\nFixBink=False\r\nFixBinkNew=False\r\n");
        Installer.Apply(Request(exe, store, Engines.AltRenderer));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(after, File.Exists(ini) ? File.ReadAllText(ini) : null);
        Assert.False(File.Exists(t[@"Gothic\System\WiReWrap-files.json"]));
    }

    [Fact]
    public void OnlyOfferedForTheGamesAndVersionsTheyKnow()
    {
        using var t = new TempDir();
        Obstacle? Of(string exe, Computer? pc = null) => Suitability.Of(Engines.Gd3d11, GameAnalyzer.Analyze(exe, null), pc, []);
        Assert.True(Of(t.Pe("other.exe", text: "ddraw.dll"))!.IsCertain);
        var old = Program(t, "Gothic.exe", isKnown: false);
        Assert.Equal((false, true), Of(old) is { } o ? (o.IsCertain, o.CanChange) : default);
        Assert.Contains("this version", Of(old)!.Text);
        var known = Program(t, "GothicMod.exe");
        Assert.Null(Of(known));
        Assert.Contains("GothicMod.exe", Of(old)!.Text);
        Assert.Equal(Engines.Gd3d11 | Engines.Real, Wrappers.Adjust(Engines.Real | Engines.DgDirectDraw | Engines.AltRenderer | Engines.Gd3d11, Engines.Gd3d11));
        Assert.Equal((null, "GD3D11", "LegacyAltRenderer", null, "Xidi"), (VcRuntime.LackedBy(Engines.Gd3d11, "14.44.1"), VcRuntime.LackedBy(Engines.Gd3d11, "14.29.0"), VcRuntime.LackedBy(Engines.AltRenderer, (string?)null), VcRuntime.LackedBy(Engines.Real, (string?)null), VcRuntime.LackedBy(Engines.Xidi, (string?)null)));
    }

    /// <summary>As in the programs of the game itself: its report version, the one sold, and something else.</summary>
    [Theory]
    [InlineData("GOTHIC 1.08k_mod", "Gothic 1.08k")]
    [InlineData("GOTHIC 1.08k", "Gothic 1.08k")]
    [InlineData("Gothic II - 2.6 (fix)", "Gothic II 2.6")]
    [InlineData("Gothic II - 1.30", "Gothic II 1.30")]
    [InlineData("gothic.ini", null)]
    public void TheVersionStandsInTheProgram(string text, string? version)
    {
        using var t = new TempDir();
        t.Pe(@"System\vdfs32g.dll");
        Assert.Equal(version, GameAnalyzer.Analyze(t.Pe(@"System\Gothic.exe", text: text), null).GothicVersion);
        // (only for Gothic)
        Assert.Null(GameAnalyzer.Analyze(t.Pe("other.exe", text: text), null).GothicVersion);
    }

    [Fact]
    public void APackageIsFoundOnce()
    {
        // (any ddraw.dll could be DDrawCompat until it is looked into)
        static (ComponentKind Kind, string Top, int Count) Only(params string[] files) => Assert.Single(ComponentStore.Find(files).Where(f => f.Kind != ComponentKind.DDrawCompat).Select(f => (f.Kind, f.Top, f.Files.Count)));
        Assert.Equal((ComponentKind.Gd3d11, "", 4), Only("System/ddraw.dll", "System/GD3D11/Bin/g1.dll", "System/GD3D11/Bin/g2a.dll", "Data/snow.vdf"));
        Assert.Equal((ComponentKind.AltRenderer, "x/", 3), Only("x/System/ddraw.dll", "x/System/dxvk2.dll", "x/System/wined3d.dll"));
    }

    [Theory]
    [InlineData(ComponentKind.Gd3d11, "System/ddraw.dll", "ddraw.dll")]
    [InlineData(ComponentKind.Gd3d11, "System/GD3D11/shaders/a.h", @"GD3D11\shaders\a.h")]
    [InlineData(ComponentKind.Gd3d11, "GD3D11/Bin/g1.dll", @"GD3D11\Bin\g1.dll")]
    [InlineData(ComponentKind.Gd3d11, "Data/snow.vdf", @"Data\snow.vdf")]
    [InlineData(ComponentKind.Gd3d11, "System/../x.dll", null)]
    [InlineData(ComponentKind.Gd3d11, "other/x.dll", null)]
    [InlineData(ComponentKind.Gd3d11, "GD3D11/Textures/texconv.exe", null)]
    [InlineData(ComponentKind.AltRenderer, "System/dxvk2.dll", "dxvk2.dll")]
    [InlineData(ComponentKind.AltRenderer, "System/sub/x.dll", null)]
    public void BothLayoutsOfThePackagesAreKnown(ComponentKind kind, string entry, string? to) => Assert.Equal(to, ComponentStore.Wanted(kind, entry));
}
