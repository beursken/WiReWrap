using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class DxWrapperTests
{
    private const string Preset = "[General]\r\nWrapperMode = AUTO\r\n\r\n[Plugins]\r\nLoadPlugins = 0\r\n\r\n[Compatibility]\r\nDd7to9 = 0\r\nD3d8to9 = 0\r\nDDrawCompat = 0\r\nEnableD3d9Wrapper = 0\r\n";

    private static GameAnalysis Game(Engines graphics, Bits bits = Bits.X86) => new(bits, false, false, Engines.None, "") { Graphics = graphics };

    /// <summary>A store that already has dxwrapper.</summary>
    private static ComponentStore Store(TempDir t)
    {
        t.Pe(@"components\dxwrapper\1.0\dxwrapper.dll", text: "dxwrapper");
        foreach (var n in new[] { "ddraw", "d3d8", "d3d9" }) t.Pe($@"components\dxwrapper\1.0\Stub\{n}.dll", text: "stub");
        File.WriteAllText(t[@"components\dxwrapper\1.0\dxwrapper.ini"], Preset);
        File.WriteAllText(t[@"components\dxwrapper\1.0\License.txt"], "zlib");
        File.WriteAllText(t[@"components\dxwrapper\1.0\release.json"], "{\"Version\":\"1.0\",\"AssetName\":\"dxwrapper.zip\",\"Url\":\"\",\"Notes\":\"\",\"Page\":\"\"}");
        return new ComponentStore(new AppPaths(t.Path, t.Path));
    }

    private static void SetUp(string exe, Engines before, Engines after, ComponentStore store)
    {
        var settings = Wrappers.Settings(exe, before, after, store);
        Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = Wrappers.Files(after, Game(after), store) });
        settings?.Save();
    }

    private static string On(string exe) => string.Join(' ', File.ReadAllLines(Path.Combine(Path.GetDirectoryName(exe)!, "dxwrapper.ini"))
        .Where(l => l.Replace(" ", "").EndsWith("=1")).Select(l => l.Split('=')[0].Trim()));

    [Theory]
    [InlineData(Engines.DxDirectDraw, "DDraw.dll dxwrapper.dll")]
    [InlineData(Engines.DxDDrawCompat, "DDraw.dll dxwrapper.dll")]
    [InlineData(Engines.DxDirect3D8, "D3D8.dll dxwrapper.dll")]
    [InlineData(Engines.DxDirect3D9, "D3D9.dll dxwrapper.dll")]
    [InlineData(Engines.DgDirectDraw, "DDraw.dll D3DImm.dll")]
    public void PutsOneLoaderAndTheWrapper(Engines way, string expected)
    {
        Assert.Equal(expected, string.Join(' ', Wrappers.Names(way, Game(Engines.None))));
        if ((way & Engines.DxWrapper) != 0) Assert.Empty(Wrappers.Names(way, Game(Engines.None, Bits.X64)));
    }

    [Fact]
    public void StartsWithTheNewestInterfaceTheGameKnows()
    {
        Assert.Equal(Engines.DxDirect3D9, Wrappers.DxWrapperFor(Game(Engines.DgVoodoo)));
        Assert.Equal(Engines.DxDirect3D8, Wrappers.DxWrapperFor(Game(Engines.DgDirectDraw | Engines.DgDirect3D8)));
        Assert.Equal(Engines.DxDirectDraw, Wrappers.DxWrapperFor(Game(Engines.None)));
    }

    [Theory]
    [InlineData(Engines.DgDirect3D8, "FPSLimit")]
    [InlineData(Engines.DgGlide | Engines.Real, "FPSLimit")]
    [InlineData(Engines.DxWnd, "maxfps0")]
    [InlineData(Engines.DxDirect3D9, "LimitPerFrameFPS")]
    [InlineData(Engines.DxDDrawCompat, null)]
    [InlineData(Engines.Real | Engines.Xidi, null)]
    public void TheFrameRateIsHeldDownByWhatDraws(Engines choice, string? key) => Assert.Equal(key, Wrappers.FrameLimitOf(choice)?.Option.Key);

    [Fact]
    public void ALimiterIsOnlyOfferedWhereItCanWork()
    {
        Assert.Equal(Engines.DgDirect3D8, Wrappers.FrameLimiterFor(Game(Engines.DgDirect3D8) with { OpenGl = true }));
        Assert.Equal(Engines.DgDirectDraw | Engines.DgDirect3D8 | Engines.DgDirect3D9, Wrappers.FrameLimiterFor(Game(Engines.None)));
        Assert.Equal(Engines.None, Wrappers.FrameLimiterFor(Game(Engines.None) with { OpenGl = true }));
        Assert.Equal(Engines.DgDirect3D9, Wrappers.FrameLimiterFor(Game(Engines.DgDirect3D9, Bits.X64)));
        Assert.Equal(Engines.None, Wrappers.FrameLimiterFor(Game(Engines.None, Bits.X64)));
    }

    [Fact]
    public void OnlyOneTakesTheGraphics()
    {
        Assert.Equal(Engines.DxDirect3D8, Wrappers.Adjust(Engines.DxDirect3D8 | Engines.DgVoodoo | Engines.GlideSplash | Engines.DxWnd, Engines.DxWrapper));
        Assert.Equal(Engines.DxDDrawCompat | Engines.Real, Wrappers.Adjust(Engines.DxDirectDraw | Engines.DxDDrawCompat | Engines.Real, Engines.DxDDrawCompat));
        Assert.Equal(Engines.DgGlide, Wrappers.Adjust(Engines.DxDirect3D9 | Engines.DgGlide, Engines.DgGlide));
        Assert.Equal(Engines.DxWnd, Wrappers.Adjust(Engines.DxDirect3D9 | Engines.DxWnd, Engines.DxWnd));
        Assert.Equal(Engines.DxDirect3D9, Wrappers.Adjust(Engines.DxDirect3D9, Engines.DgVoodoo));
    }

    [Fact]
    public void SetsItUpChangesItAndTakesItOut()
    {
        using var t = new TempDir();
        var (exe, store) = (t.Pe(@"g\game.exe"), Store(t));
        SetUp(exe, Engines.None, Engines.DxDirectDraw, store);
        Assert.Equal(["DDraw.dll", "dxwrapper.dll", "dxwrapper.ini", "game.exe", "WiReWrap.json"], t.Names("g"));
        Assert.Equal("Dd7to9", On(exe));
        var state = Installer.GetState(exe);
        Assert.Equal((Engines.DxDirectDraw, "1.0", ""), (state.Engines, state.DxWrapperVersion, state.ForeignWrappers));
        Assert.Null(Wrappers.Settings(exe, state.Engines, state.Engines, store));

        var file = OptionFile.ForGame(ComponentKind.DxWrapper, exe);
        file.Set(DxWrapperOptions.All.Single(o => o.Key == "EnableVSync"), "1");
        file.Save();
        SetUp(exe, Engines.DxDirectDraw, Engines.DxDirect3D8, store);
        Assert.Equal(["D3D8.dll", "dxwrapper.dll", "dxwrapper.ini", "game.exe", "WiReWrap.json"], t.Names("g"));
        Assert.Equal(["D3d8to9", "EnableVSync"], On(exe).Split(' ').Order());
        Assert.Equal(Engines.DxDirect3D8, Installer.GetState(exe).Engines);

        SetUp(exe, Engines.DxDirect3D8, Engines.None, store);
        Assert.Equal(["dxwrapper.ini", "game.exe"], t.Names("g"));
    }

    [Theory, InlineData(false, "Dd7to9 LoadPlugins"), InlineData(true, "Dd7to9")]
    public void LoadsTheModsOfTheLoaderItReplaces(bool hasSecond, string expected)
    {
        using var t = new TempDir();
        var (exe, store) = (t.Pe(@"g\game.exe"), Store(t));
        foreach (var n in hasSecond ? new[] { "DDraw.dll", "dinput8.dll" } : ["DDraw.dll"])
            File.AppendAllText(t.Pe(@"g\" + n), "ASI Loader dsoundHooked.dll", new UnicodeEncoding(false, false));
        var before = t.Names("g");
        SetUp(exe, Engines.None, Engines.DxDirectDraw, store);
        Assert.Contains("DDraw.dll.WiReWrap-backup", t.Names("g"));
        Assert.DoesNotContain("DDrawHooked.dll", t.Names("g"));
        Assert.Equal(expected.Split(' '), On(exe).Split(' ').Order());

        // elsewhere the loader is back in its place and loads them itself
        SetUp(exe, Engines.DxDirectDraw, Engines.DxDirect3D9, store);
        Assert.Equal("EnableD3d9Wrapper", On(exe));
        SetUp(exe, Engines.DxDirect3D9, Engines.None, store);
        Assert.Equal(before, t.Names("g").Except(["dxwrapper.ini"]));
    }

    [Fact]
    public void LeavesTheModsToALoaderThatIsBack()
    {
        using var t = new TempDir();
        var (exe, store) = (t.Pe(@"g\game.exe"), Store(t));
        File.AppendAllText(t.Pe(@"g\DDraw.dll"), "ASI Loader dsoundHooked.dll", new UnicodeEncoding(false, false));
        SetUp(exe, Engines.None, Engines.DxDirectDraw, store);
        SetUp(exe, Engines.DxDirectDraw, Engines.None, store);
        SetUp(exe, Engines.None, Engines.DxDirect3D9, store);
        Assert.Equal("EnableD3d9Wrapper", On(exe));
    }

    [Theory]
    [InlineData("dxwrapper.dll", true), InlineData("dxwrapper.ini", true), InlineData("License.txt", true), InlineData("Stub/ddraw.dll", true), InlineData("Stub/d3d9.dll", true)]
    [InlineData("dxwrapper.asi", false), InlineData("Stub/cryptbase.dll", false), InlineData("Stub/winmm.dll", false), InlineData("Stub/../ddraw.dll", false), InlineData("AllSettings.ini", false)]
    public void TakesOnlyWhatAGameNeeds(string entry, bool wanted) => Assert.Equal(wanted, ComponentStore.Wanted(ComponentKind.DxWrapper, entry) is not null);

    [Fact]
    public void FindsItsLog()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\Game.exe");
        File.WriteAllText(t[@"g\dxwrapper-game.log"], "x");
        Assert.Equal(ComponentKind.DxWrapper, Assert.Single(GameLogs.Find(new AppPaths(t.Path, t.Path), exe, t.Path)).Source);
    }
}
