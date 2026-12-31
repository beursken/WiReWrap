using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class RecommendationTests
{
    private static GameAnalysis Game(Engines graphics = Engines.None, Bits bits = Bits.X86, bool large = false) =>
        new(bits, false, false, Engines.None, "") { Graphics = graphics, LargeAddress = large };

    private static Recommendation Parse(string json) => Recommendation.Parse(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void EveryEntryOfTheListIsUsable()
    {
        Assert.True(Recommendation.All.Count >= 75);
        foreach (var r in Recommendation.All)
        {
            Assert.StartsWith("https://", r.Source);
            Assert.NotEqual("", r.Why);
            Assert.Same(r, Recommendation.For(r.Name, null));
            // (each setting belongs to something that is set up with it, and nothing rules out anything else)
            Assert.Equal(r.Settings.Count, r.SettingsFor(r.Engines).Count);
            var e = r.EnginesFor(Game(), Engines.None);
            Assert.Equal(e, Recommendation.Merge(Engines.None, e));
        }
    }

    [Fact]
    public void EveryEntryIsForAGameOfTheList()
    {
        var games = GameDatabase.LoadEmbedded();
        // (these have no EAX and are therefore not in the list; their entries are found by title)
        Assert.All(Recommendation.All.Where(r => !r.Name.StartsWith("Emperor", StringComparison.Ordinal) && r.Name != "Total Annihilation"), r => Assert.NotNull(games.Match(r.Name)));
    }

    [Theory]
    [InlineData("Gothic II: Gold Edition", "Gothic 2")]
    [InlineData("Gothic 3", null)]
    [InlineData("Total Annihilation: Commander Pack", "Total Annihilation")]
    [InlineData("Total Annihilation: Kingdoms", null)]
    [InlineData("STAR WARS™ Knights of the Old Republic™ II - The Sith Lords™", "Star Wars: Knights of the Old Republic 2")]
    [InlineData("Max Payne 2", null)]
    [InlineData("Supreme Commander 2", null)]
    [InlineData("Motocross Madness", null)]
    [InlineData("Blood II: The Chosen (1998)", "Blood II: The Chosen")]
    public void FindsTheGame(string title, string? expected) => Assert.Equal(expected, Recommendation.For(title, null)?.Name);

    [Theory, InlineData("Unreal Tournament 2003"), InlineData("Unreal Tournament 2004: Editor's Choice Edition"), InlineData("Unreal Tournament 2004")]
    public void AYearMayTellAnotherGame(string title)
    {
        var info = GameDatabase.LoadEmbedded().Match(title) ?? GameDatabase.LoadEmbedded().Match("Unreal Tournament 2004");
        Assert.Matches(@"200[34]$", info!.Name);
        Assert.Null(Recommendation.For(title, info));
    }

    private static readonly InstallState Nothing = new(null, false, null, null);
    private static Recommendation? Supposed(GameAnalysis a, InstallState? state = null) => Recommendation.For("Any game", null, a, state ?? Nothing);

    [Theory]
    [InlineData(Engines.DgGlide, Engines.DgGlide, false)]
    [InlineData(Engines.DgDirectDraw, Engines.DgDirectDraw, true)]
    [InlineData(Engines.DgDirectDraw | Engines.DgGlide, Engines.DgDirectDraw, true)]
    [InlineData(Engines.DgDirectDraw | Engines.DgDirect3D8, Engines.DgDirect3D8, true)]
    public void TheFilesOfAGameSuggestAWrapper(Engines graphics, Engines expected, bool isForTrouble)
    {
        var r = Supposed(Game(graphics))!;
        Assert.Equal((expected, isForTrouble, true), (r.Engines, r.IsForTrouble, r.IsSupposed));
        // (set up this way it stays; what does the same otherwise ends it)
        Assert.Same(r, Supposed(Game(graphics), Nothing with { Wrappers = expected }));
        Assert.Null(Supposed(Game(graphics), Nothing with { Wrappers = Engines.DxWnd }));
        Assert.Null(Supposed(Game(graphics), Nothing with { ForeignWrappers = "DDraw.dll" }));
        Assert.Same(r, Supposed(Game(graphics), Nothing with { ForeignWrappers = "dinput.dll|winmm.dll" }));
    }

    [Fact]
    public void WhatStillWorksNeedsNoAdvice()
    {
        foreach (var a in new[] { Game(), Game(Engines.DgDirectDraw | Engines.DgDirect3D9), Game(Engines.DgDirectDraw) with { OpenGl = true }, Game(Engines.DgDirectDraw) with { Newer = NewDirect3D.Direct3D11 },
                     Game(Engines.DgDirectDraw) with { Emulator = "DOSBox" }, Game(Engines.DgDirectDraw) with { Year = 2006 }, Game(Engines.DgDirectDraw, Bits.X64) }) Assert.Null(Supposed(a));
        Assert.NotNull(Supposed(Game(Engines.DgDirect3D8) with { Year = 2006 }));
        // what somebody has reported counts for more
        Assert.False(Recommendation.For("Gothic 2", null, Game(Engines.DgDirectDraw), Nothing)!.IsSupposed);
    }

    [Fact]
    public void AGameThatLacksLiveIsToldOfXLiveLessNess()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe", text: "xlive.dll");
        var lacks = GameAnalyzer.Analyze(exe, null).LacksLive;
        Assert.Equal(!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), "xlive.dll")), lacks);
        Assert.Equal(Engines.XLiveLessNess, Supposed(Game() with { Live = true, LacksLive = true })!.Engines);
        Assert.Null(Supposed(Game() with { Live = true }));
        // (somebody has put the real one into the folder)
        t.Pe(@"game\xlive.dll");
        Assert.False(GameAnalyzer.Analyze(exe, null).LacksLive);
    }

    [Fact]
    public void OneAndTrueAreTheSame()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        File.WriteAllText(t[@"game\reAL.ini"], "redm=1\r\n");
        var saved = Recommendation.Of("Some Game", exe, Engines.Real, [], "", "");
        Assert.Equal("true", Assert.Single(saved.Settings).Value);
        Assert.Empty(Recommendation.Differences(exe, saved.Settings));
    }

    [Fact]
    public void FitsTheProgram()
    {
        var r = Parse("""{"name":"x","install":["DgVoodoo","LargeAddress","Real"]}""");
        Assert.Equal(Engines.DgDirect3D8 | Engines.LargeAddress | Engines.Real, r.EnginesFor(Game(Engines.DgDirect3D8), Engines.None));
        Assert.Equal(Engines.DgDirect3D8 | Engines.Real, r.EnginesFor(Game(Engines.DgDirect3D8, large: true), Engines.None));
        Assert.Equal(Engines.DgDirect3D8 | Engines.Real | Engines.LargeAddress, r.EnginesFor(Game(Engines.DgDirect3D8, large: true), Engines.LargeAddress));
        Assert.Equal(Engines.DgDirect3D9, r.EnginesFor(Game(bits: Bits.X64), Engines.None));
    }

    [Fact]
    public void LeavesTheSoundAloneAndRulesOutWhatDoesNotGoTogether()
    {
        Assert.Equal(Engines.Real | Engines.Xidi | Engines.DgDirect3D8, Recommendation.Merge(Engines.Real | Engines.DxWnd | Engines.Xidi, Engines.DgDirect3D8));
        Assert.Equal(Engines.OpenAlSoft, Recommendation.Merge(Engines.Real | Engines.RealWinmm, Engines.OpenAlSoft));
    }

    [Theory]
    [InlineData("no json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"install":["Real"]}""")]
    [InlineData("""{"name":"x","run":"cmd.exe"}""")]
    [InlineData("""{"name":"x","install":["Sound"]}""")]
    [InlineData("""{"name":"x","install":["1"]}""")]
    [InlineData("""{"name":"x","install":["evil.dll"]}""")]
    [InlineData("""{"name":"x","install":[null]}""")]
    [InlineData("""{"name":"x","options":{"Real":{"default/hrtf":"C:\\x"}}}""")]
    [InlineData("""{"name":"x","options":{"DgVoodoo":{"DirectX/VideoCard":"other"}}}""")]
    [InlineData("""{"name":"x","options":{"DgVoodoo":{"DirectX/VRAM":"1\nX=2"}}}""")]
    [InlineData("""{"name":"x","options":{"DgVoodoo":{"DirectX/VRAM":null}}}""")]
    [InlineData("""{"name":"x","options":{"DxWnd":{"target/path0":"*"}}}""")]
    [InlineData("""{"name":"x","options":{"DxWrapper":{"Plugins/LoadPlugins":"1"}}}""")]
    [InlineData("""{"name":"x","fixes":[null]}""")]
    [InlineData("""{"name":"x","fixes":[{"style":"Ini","place":"{exe}\\a.ini","key":"a"}]}""")]
    [InlineData("""{"name":"x","fixes":[{"style":0,"place":"{exe}\\a.ini","key":"a","value":"1"}]}""")]
    [InlineData("""{"name":"x","fixes":[{"style":"Ini","place":"{exe}\\a.ini","key":"a","value":null}]}""")]
    [InlineData("""{"name":"x","fixes":[{"style":"Ini","place":"{exe}\\a.exe","key":"a","value":"1"}]}""")]
    [InlineData("""{"name":"x","fixes":[{"style":"Ini","place":"{exe}\\a.ini","key":"a","value":"C:\\x"}]}""")]
    [InlineData("""{"name":"x","fixes":[{"style":"Text","place":"HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run","key":"a","value":"cmd"}]}""")]
    public void TakesNothingUnknownFromAFile(string json) => Assert.Throws<UserException>(() => Parse(json));

    [Fact]
    public void AFileCannotBringALink()
    {
        var r = Parse("""{"name":"x","why":"a\nb","source":"https://example.com"}""");
        Assert.Equal(("", "a b"), (r.Source, r.Why));
    }

    [Fact]
    public void PassesOnAConfiguration()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        File.WriteAllText(t["dgVoodoo.conf"], "[DirectX]\nVideoCard = internal3D\nVRAM = 256\n");
        var file = OptionFile.ForGame(ComponentKind.DgVoodoo, exe, t["dgVoodoo.conf"]);
        foreach (var (key, value) in new[] { ("VideoCard", "geforce_9800_gt"), ("VRAM", "512") })
            file.Set(DgVoodooOptions.All.First(o => o.Section == "DirectX" && o.Key == key), value);
        file.Save();
        var saved = Recommendation.Of("Some Game", exe, Engines.Real | Engines.DgDirect3D8 | Engines.OneCore, [new(FixStyle.Ini, @"{exe}\a.ini", "A", "x", "1", "why")], "my note", "today").ToBytes();
        Assert.DoesNotContain("wirewrap-test", Encoding.UTF8.GetString(saved));

        var r = Recommendation.Parse(saved);
        Assert.Equal((Engines.Real | Engines.DgDirect3D8 | Engines.OneCore, "Some Game", "today"), (r.Engines, r.Name, r.Tested));
        Assert.Equal(("my note", new GameFix(FixStyle.Ini, @"{exe}\a.ini", "A", "x", "1", "why")), (r.Why, Assert.Single(r.Fixes)));
        Assert.Equal(["geforce_9800_gt", "512"], r.Settings.Select(s => s.Value));
        Assert.True(r.IsFollowed(exe, Game(), r.Engines));
        Assert.False(r.IsFollowed(exe, Game(), Engines.Real));

        file.Set(DgVoodooOptions.All.First(o => o.Key == "VRAM"), "1024");
        file.Save();
        Assert.Equal("1024", Assert.Single(Recommendation.Differences(exe, r.Settings)).Now);
        Assert.False(r.IsFollowed(exe, Game(), r.Engines));
    }

    [Fact]
    public void WritesTheSettingsAlong()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        var r = Recommendation.For("Planescape: Torment", null)!;
        var files = Wrappers.Settings(exe, Engines.None, Engines.DxWnd, new ComponentStore(new AppPaths(t.Path, t.Path)), r.Settings);
        Assert.Single(files).Save();
        Assert.Empty(Recommendation.Differences(exe, r.Settings));
        Assert.Equal(@"*\game.exe", files[0].Get(DxWndOptions.Target));
    }
}
