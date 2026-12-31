using System.Diagnostics;
using System.Security.Cryptography;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class SpecialKTests
{
    private const string Url = "https://github.com/SpecialKO/SpecialK/releases/download/SK_26_10_10/SpecialK.7z";

    private static GameAnalysis Game(Engines graphics, Bits bits = Bits.X86, NewDirect3D newer = 0, bool openGl = false) =>
        new(bits, false, false, Engines.None, "") { Graphics = graphics, Newer = newer, OpenGl = openGl };

    /// <summary>A store with Special K, unpacked from a real 7z package, and dgVoodoo's settings file.</summary>
    private static async Task<ComponentStore> StoreAsync(TempDir t)
    {
        t.Pe(@"pack\SpecialK32.dll");
        t.Pe(@"pack\SpecialK64.dll", x64: true);
        File.WriteAllText(t[@"pack\other.txt"], "x");
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-c --format 7zip -f SpecialK.7z SpecialK32.dll SpecialK64.dll other.txt") { WorkingDirectory = t["pack"], CreateNoWindow = true };
        using (var p = Process.Start(start)!) p.WaitForExit();
        var package = File.ReadAllBytes(t[@"pack\SpecialK.7z"]);
        var store = new ComponentStore(new AppPaths(t[@"home\data"], t["home"]), new Fake(_ => package));
        await store.DownloadAsync(ComponentKind.SpecialK, new Release("26.10.10", "SpecialK.7z", Url, Convert.ToHexString(SHA256.HashData(package)), default, "", ""));
        return store;
    }

    [Fact]
    public async Task IsUnpackedAndSetUpUnderTheNameTheGameLoads()
    {
        using var t = new TempDir();
        var store = await StoreAsync(t);
        Assert.Equal(["SpecialK32.dll", "SpecialK64.dll", "release.json"], Directory.GetFiles(store.Folder(ComponentKind.SpecialK)!).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
        foreach (var (bits, name) in new[] { (Bits.X86, "SpecialK32.dll"), (Bits.X64, "SpecialK64.dll") })
        {
            var exe = t.Pe($@"{bits}\game.exe", bits == Bits.X64);
            File.WriteAllText(t[$@"{bits}\dxgi.dll"], "of a mod");
            var files = Wrappers.Files(Engines.SpecialK, Game(0, bits, NewDirect3D.Direct3D11), store);
            Assert.Equal(("dxgi.dll", name), (Assert.Single(files).Name, Path.GetFileName(files[0].Source.Path)));
            Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = files });
            var state = Installer.GetState(exe);
            Assert.Equal((Engines.SpecialK, "26.10.10"), (state.Engines, state.VersionOf(ComponentKind.SpecialK)));
            Installer.Apply(new InstallRequest(exe, null, null, null));
            Assert.Equal("of a mod", File.ReadAllText(t[$@"{bits}\dxgi.dll"]));
            Assert.Equal(["dxgi.dll", "game.exe"], Directory.GetFiles(t[$"{bits}"]).Select(f => Path.GetFileName(f)).Order());
        }
    }

    [Fact]
    public void ItsVersionIsReadFromTheTag()
    {
        var r = ComponentStore.Pick(ComponentKind.SpecialK, new ComponentStore.GhRelease("SK_26_10_10", "", default, "", [new("SpecialK.7z", Url, "sha256:ab")]));
        Assert.Equal(("26.10.10", "ab"), (r.Version, r.Sha256));
    }

    [Fact]
    public void BringsDgVoodooAlongWhereTheGameIsOlder()
    {
        var old = Game(Engines.DgDirect3D8);
        var on = Wrappers.Adjust(Engines.Real | Engines.SpecialK, Engines.SpecialK, old);
        Assert.Equal(Engines.Real | Engines.SpecialK | Engines.DgDirect3D8, on);
        // (and goes with it)
        Assert.Equal(Engines.Real, Wrappers.Adjust(on & ~Engines.DgVoodoo, Engines.DgVoodoo, old));
        Assert.Equal(Engines.Real | Engines.DgDirect3D8, Wrappers.Adjust(on & ~Engines.SpecialK, Engines.SpecialK, old));
        var newer = Game(Engines.DgDirect3D9, newer: NewDirect3D.Direct3D10);
        Assert.Equal(Engines.SpecialK, Wrappers.Adjust(Engines.SpecialK, Engines.SpecialK, newer));
        Assert.Equal(Engines.SpecialK, Wrappers.Adjust(Engines.SpecialK, Engines.DgVoodoo, newer));
    }

    [Theory]
    [InlineData(Engines.DxWnd)]
    [InlineData(Engines.DxDirect3D9)]
    [InlineData(Engines.Dxvk)]
    public void DoesNotGoWithTheOtherWrappersForGraphics(Engines other)
    {
        var a = Game(Engines.DgDirect3D9);
        Assert.Equal(other, Wrappers.Adjust(Engines.SpecialK | Engines.DgDirect3D9 | other, other, a));
        Assert.Equal(Engines.SpecialK | Engines.DgDirect3D9, Wrappers.Adjust(Engines.SpecialK | other, Engines.SpecialK, a));
    }

    [Fact]
    public void IsOfferedOnlyWhereItCanWorkAndNeverRecommended()
    {
        Assert.Null(Wrappers.SpecialKNeeds(Game(0, openGl: true)));
        Assert.Null(Wrappers.SpecialKNeeds(Game(0, Bits.X64)));
        Assert.Equal(Engines.None, Wrappers.SpecialKNeeds(Game(0, Bits.X64, NewDirect3D.Direct3D12)));
        Assert.Equal(Engines.DgDirect3D9, Wrappers.SpecialKNeeds(Game(Engines.DgDirect3D9, Bits.X64)));
        Assert.Equal(Engines.DgGlide, Wrappers.SpecialKNeeds(Game(Engines.DgGlide, openGl: true)));
        Assert.DoesNotContain(Recommendation.All, r => r.Engines.HasFlag(Engines.SpecialK));
        Assert.Equal(ComponentKind.SpecialK, Wrappers.FrameLimitOf(Engines.SpecialK)?.Kind);
        Assert.Equal(ComponentKind.DgVoodoo, Wrappers.FrameLimitOf(Engines.SpecialK | Engines.DgDirect3D9)?.Kind);
    }

    [Fact]
    public void DgVoodooShowsThePictureTheWayItNeeds()
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe");
        var store = new ComponentStore(new AppPaths(t["data"], t["home"]));
        const Engines dg = Engines.DgDirect3D9, both = dg | Engines.SpecialK;
        string? Model() => OptionFile.ForGame(ComponentKind.DgVoodoo, exe).Get(DgVoodooOptions.Presentation);
        Wrappers.Settings(exe, Engines.None, both, store)!.Save();
        Assert.Equal("flip_discard", Model());
        Assert.Null(Wrappers.Settings(exe, both, both, store));
        Wrappers.Settings(exe, both, dg, store)!.Save();
        Assert.Null(Model());
        // (what the user has chosen stays)
        var own = OptionFile.ForGame(ComponentKind.DgVoodoo, exe);
        own.Set(DgVoodooOptions.Presentation, "flip_sequential");
        own.Save();
        Assert.Null(Wrappers.Settings(exe, dg, dg, store));
        Wrappers.Settings(exe, both, dg, store)!.Save();
        Assert.Equal("flip_sequential", Model());
    }

    [Theory]
    [InlineData("60.000000", "60")]
    [InlineData("59.940000", "59.94")]
    [InlineData("0.000000", "0")]
    [InlineData("-60.000000", "0")]
    [InlineData("60000/1001", "60000/1001")]
    public void ItsOwnWayToWriteNumbersIsRead(string written, string expected)
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe");
        // (it writes its file with a mark for UTF-8 or without)
        File.WriteAllText(t["dxgi.ini"], $"[Render.FrameRate]\r\nTargetFPS={written}\r\n\r\n[Window.System]\r\nBorderless=true\r\n", new System.Text.UTF8Encoding(true));
        var file = OptionFile.ForGame(ComponentKind.SpecialK, exe);
        Assert.Equal(expected, file.Get(SpecialKOptions.FrameLimit));
        file.Set(SpecialKOptions.FrameLimit, "120");
        file.Save();
        Assert.Contains("[Render.FrameRate]\r\nTargetFPS=120\r\n\r\n[Window.System]\r\nBorderless=true\r\n", File.ReadAllText(t["dxgi.ini"]));
    }

    [Fact]
    public void ItsLogIsFound()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        Directory.CreateDirectory(t[@"g\logs"]);
        foreach (var n in new[] { "dxgi.log", "modules.log" }) File.WriteAllText(t[@"g\logs\" + n], "x");
        Assert.Equal("dxgi.log", Path.GetFileName(Assert.Single(GameLogs.Find(new AppPaths(t["data"], t["home"]), exe), l => l.Source == ComponentKind.SpecialK).File));
    }

    [Fact]
    public void ProtectionAgainstCheatingIsRecognised()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\bin\game.exe");
        Assert.Empty(AntiCheat.Find(exe, t["game"]));
        Directory.CreateDirectory(t[@"game\pb"]);
        foreach (var f in new[] { @"game\pb\PBSV.DLL", @"game\pb\pbcl.dll", @"game\beservice.exe" }) File.WriteAllText(t[f], "x");
        Assert.Equal(["BattlEye", "PunkBuster"], AntiCheat.Find(exe, t["game"]));
    }
}
