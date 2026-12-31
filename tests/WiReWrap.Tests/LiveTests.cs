using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class LiveTests
{
    private const string Url = "https://dl.glitchyscripts.com/xlln/XLiveLessNess-v1.6.2.1-Release.zip";
    private static readonly string Sum = new('a', 64);

    private static ComponentStore.GlRelease Release(string text, string tag = "v1.6.2.1") => new(tag, default, text);

    [Fact]
    public void ThePackageIsReadFromTheTextOfTheRelease()
    {
        var r = ComponentStore.PickXlln(Release($"# Download\n{Url}\n<br>SHA-256: `{Sum}`\n\nmore"))!;
        Assert.Equal(("1.6.2.1", Url, "XLiveLessNess-v1.6.2.1-Release.zip", Sum), (r.Version, r.Url, r.AssetName, r.Sha256));
        Assert.Equal("https://gitlab.com/GlitchyScripts/xlivelessness/-/releases/v1.6.2.1", r.Page);
        // (as older releases have it)
        Assert.NotNull(ComponentStore.PickXlln(Release($"{Url}<br>\r\nSHA-256: {Sum}\r\n")));
    }

    [Theory]
    [InlineData("https://example.org/xlln/XLiveLessNess-v1.6.2.1-Release.zip\n<br>SHA-256: `{0}`", "v1.6.2.1")]
    [InlineData("https://dl.glitchyscripts.com/xlln/XLiveLessNess-v1.6.2.1-Release.zip", "v1.6.2.1")]
    [InlineData("https://dl.glitchyscripts.com/xlln/XLiveLessNess-v1.6.2.1-Release.zip\n<br>SHA-256: `{0}`", "v1.7")]
    [InlineData("https://dl.glitchyscripts.com/xlln/XLiveLessNess-v1.6.2.1-Release.zip\n<br>SHA-256: `{0}ff`", "v1.6.2.1")]
    [InlineData(null, "v1.6.2.1")]
    public void AnythingElseIsNotTaken(string? text, string tag) => Assert.Null(ComponentStore.PickXlln(Release(text?.Replace("{0}", Sum)!, tag)));

    private static byte[] Package => Fake.Zip("x"u8, "X/xlive.dll", "X/LICENSE.md", "X/XLiveLessNess/xlln-config-1.ini", "X/XLiveLessNess/modules/xlln-upnp.dll",
        "X/XLiveLessNess/profile/defaults/10040002.dat", "X/XLiveLessNess/profile/defaults/10040003.dat", "X/XLLN-Hub-Server/hub.exe");

    private static async Task<(ComponentStore Store, AppPaths Paths)> StoreAsync(TempDir t)
    {
        var (paths, package) = (new AppPaths(t["data"], t["roaming"]), Package);
        var answer = $$"""[{"tag_name":"v1.6.2.1","released_at":"2026-08-19T10:13:59Z","description":"{{Url}}\n<br>SHA-256: `{{Installer.Hash(package)}}`"},{"tag_name":"v1.0","released_at":"2020-01-01T00:00:00Z","description":null}]""";
        var store = new ComponentStore(paths, new Fake(u => u == Url ? package : u.StartsWith("https://gitlab.com/api/v4/projects/GlitchyScripts%2Fxlivelessness/releases") ? Encoding.UTF8.GetBytes(answer) : null));
        await store.DownloadAsync(ComponentKind.XLiveLessNess, await store.GetLatestAsync(ComponentKind.XLiveLessNess));
        return (store, paths);
    }

    [Fact]
    public async Task OnlyWhatAGameNeedsIsTakenAndSetUp()
    {
        using var t = new TempDir();
        var (store, paths) = await StoreAsync(t);
        var dir = store.Folder(ComponentKind.XLiveLessNess)!;
        Assert.Equal(["LICENSE.md", "release.json", "xlive.dll", @"XLiveLessNess\profile\defaults\10040002.dat", @"XLiveLessNess\profile\defaults\10040003.dat"],
            Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f)).Order(StringComparer.OrdinalIgnoreCase));
        t.Pe(Path.Combine(dir, "xlive.dll"));
        var exe = t.Pe(@"g\game.exe", text: "xlive.dll");
        var a = GameAnalyzer.Analyze(exe, null);
        Assert.True(a.Live);
        Assert.False(a.Recommended.HasFlag(Engines.XLiveLessNess));
        Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = Wrappers.Files(Engines.XLiveLessNess, a, store) });
        Assert.Equal((Engines.XLiveLessNess, "1.6.2.1"), (Installer.GetState(exe).Engines, Installer.GetState(exe).VersionOf(ComponentKind.XLiveLessNess)));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(["game.exe"], t.Names("g"));

        // (a player's own value stays)
        var defaults = Path.Combine(paths.Known(Environment.SpecialFolder.LocalApplicationData), LiveGames.Defaults);
        Directory.CreateDirectory(defaults);
        File.WriteAllText(Path.Combine(defaults, "10040002.dat"), "own");
        LiveGames.PutDefaults(store, paths);
        Assert.Equal(("own", "x"), (File.ReadAllText(Path.Combine(defaults, "10040002.dat")), File.ReadAllText(Path.Combine(defaults, "10040003.dat"))));
    }

    [Fact]
    public void IsOfferedOnlyToA32BitGameWithTheService()
    {
        GameAnalysis Game(bool live, Bits bits = Bits.X86) => new(bits, true, false, Engines.Real, "") { Live = live };
        Assert.Null(Suitability.Of(Engines.XLiveLessNess, Game(true), null, []));
        Assert.True(Suitability.Of(Engines.XLiveLessNess, Game(false), null, [])!.IsCertain);
        Assert.True(Suitability.Of(Engines.XLiveLessNess, Game(true, Bits.X64), null, [])!.IsCertain);
    }

    [Theory]
    [InlineData("Grand Theft Auto IV: The Complete Edition", LiveState.Works)]
    [InlineData("Colin McRae: DiRT 2", LiveState.Works)]
    [InlineData("Kane and Lynch: Dead Men", LiveState.Works)]
    [InlineData("Gears of War", LiveState.LosesProgress)]
    [InlineData("Lost Planet: Extreme Condition", LiveState.Unlisted)]
    [InlineData("Lost Planet® 2", LiveState.Works)]
    [InlineData("Something else", LiveState.Unlisted)]
    public void WhatTheProjectSaysIsFoundByTheTitle(string title, LiveState state) => Assert.Equal(state, LiveGames.StateOf(title));

    [Fact]
    public void SavesAndProfilesAreCopiedAndTheOriginalsStay()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        Assert.Null(LiveGames.Backup("Fallout 3", t["g"], paths));
        Assert.False(Directory.Exists(paths.SavesDir));
        void Write(Environment.SpecialFolder root, string name) { var f = Path.Combine(paths.Known(root), name); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, name); }
        Write(Environment.SpecialFolder.MyDocuments, @"My Games\Fallout3\Saves\deep\one.fos");
        Write(Environment.SpecialFolder.LocalApplicationData, @"Microsoft\XLive\Content\profile");
        Write(Environment.SpecialFolder.LocalApplicationData, @"Microsoft\XLive\DLC\big");
        Assert.Single(LiveGames.SavesOf("Fallout 3", t["g"], paths));
        var copy = LiveGames.Backup("Fallout 3: Game of the Year", t["g"], paths)!;
        Assert.Equal(["one.fos", "profile"], Directory.GetFiles(copy, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)).Order());
        Assert.StartsWith(Path.Combine(paths.SavesDir, "Fallout 3_ Game of the Year"), copy);
        Assert.True(File.Exists(Path.Combine(paths.Known(Environment.SpecialFolder.MyDocuments), @"My Games\Fallout3\Saves\deep\one.fos")));
    }

    [Fact]
    public void WhatCannotBeCopiedIsSaidAndLeavesNothingHalf()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        Directory.CreateDirectory(t[@"g\WarGame\Checkpoints"]);
        using (new FileStream(t[@"g\WarGame\Checkpoints\a"], FileMode.Create, FileAccess.Write, FileShare.None))
            Assert.Throws<UserException>(() => LiveGames.Backup("Gears of War", t["g"], paths));
        Assert.Empty(Directory.GetFileSystemEntries(LiveGames.BackupsOf("Gears of War", paths)));
    }
}
