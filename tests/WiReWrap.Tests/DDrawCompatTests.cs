using System.Security.Cryptography;
using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class DDrawCompatTests
{
    [Theory]
    [InlineData("0", 1, "10")] // (off, and the least value)
    [InlineData("10", -1, "0")]
    [InlineData("60", 1, "61")]
    [InlineData("195", 10, "200")]
    [InlineData("", -1, "0")]
    [InlineData("abc", 10, "10")]
    public void AStepLeadsOnlyToWhatIsPossible(string from, int by, string to)
    {
        var limit = DDrawCompatOptions.FrameLimit;
        Assert.Equal((to, null), (limit.StepFrom(from, by), limit.Validate(limit.StepFrom(from, by))));
    }

    [Fact]
    public void NumbersCanBeNegativeWhereTheirRangeSaysSo()
    {
        var level = RealOptions.All.Single(o => o.Key == "cmssintensity");
        Assert.Equal(("-1", null, null), (level.StepFrom("0", -1), level.Validate("-100"), level.Validate("99")));
        Assert.Equal(("-100", "Please enter a whole number from -100 to 99."), (level.StepFrom("-95", -10), level.Validate("-101")));
    }

    private static readonly byte[] Package = Fake.Zip("content"u8, "ddraw.dll", "LICENSE.txt", "sub/other.dll");

    private static GameAnalysis Game(Engines graphics, Bits bits = Bits.X86) => new(bits, false, false, Engines.None, "") { Graphics = graphics };

    private static string ReleaseOf(string version, bool isEarly) => $$"""
        {"tag_name":"v{{version}}","name":"v{{version}}","draft":false,"prerelease":{{(isEarly ? "true" : "false")}},"published_at":"2026-10-14T10:00:00Z","body":"","html_url":"https://github.com/narzoul/DDrawCompat/releases/tag/v{{version}}",
        "assets":[{"name":"DDrawCompat-v{{version}}.zip","browser_download_url":"https://github.com/narzoul/DDrawCompat/releases/download/v{{version}}/DDrawCompat-v{{version}}.zip","digest":"sha256:{{Convert.ToHexString(SHA256.HashData(Package))}}","size":{{Package.Length}}}]}
        """;

    [Fact]
    public async Task ItsNewestVersionIsTakenThoughAllAreMarkedAsEarly()
    {
        using var t = new TempDir();
        var asked = new List<string>();
        var store = new ComponentStore(new AppPaths(t[@"home\data"], t["home"]), new Fake(url =>
        {
            asked.Add(url);
            return url.Contains("api.github.com") ? Encoding.UTF8.GetBytes($"[{ReleaseOf("0.6.0", true)},{ReleaseOf("0.7.10", true)},{ReleaseOf("0.7.2", true)}]") : Package;
        }));
        var latest = await store.GetLatestAsync(ComponentKind.DDrawCompat);
        Assert.Equal("0.7.10", latest?.Version);
        await store.DownloadAsync(ComponentKind.DDrawCompat, latest!);
        Assert.Equal(["ddraw.dll", "release.json"], Directory.GetFiles(store.Folder(ComponentKind.DDrawCompat)!, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal));
        Assert.All(asked, a => Assert.Contains("DDrawCompat", a));
    }

    [Fact]
    public void GoesAloneAndOnlyIntoOldGames()
    {
        Assert.Equal(Engines.Real | Engines.DDrawCompat, Wrappers.Adjust(Engines.Real | Engines.DgDirectDraw | Engines.DDrawCompat, Engines.DDrawCompat));
        Assert.Equal(Engines.DgDirectDraw, Wrappers.Adjust(Engines.DgDirectDraw | Engines.DDrawCompat, Engines.DgDirectDraw));
        Assert.Equal(["DDraw.dll"], Wrappers.Names(Engines.DDrawCompat, Game(Engines.DgDirectDraw)));
        Assert.True(Wrappers.Possible(Bits.X86).HasFlag(Engines.DDrawCompat));
        Assert.False(Wrappers.Possible(Bits.X64).HasFlag(Engines.DDrawCompat));
        Assert.Equal([ComponentKind.DDrawCompat], Wrappers.Needed(Engines.DDrawCompat, Game(Engines.DgDirectDraw)));
        Assert.Equal((ComponentKind.DDrawCompat, "FpsLimiter"), Wrappers.FrameLimitOf(Engines.DDrawCompat) is { } l ? (l.Kind, l.Option.Key) : default);
    }

    [Fact]
    public void TheFrameLimitKeepsTheWayItIsMeasured()
    {
        using var t = new TempDir();
        var (exe, limit) = (t.Pe("game.exe"), DDrawCompatOptions.FrameLimit);
        string? Get() => OptionFile.ForGame(ComponentKind.DDrawCompat, exe).Get(limit);
        void Set(string? value)
        {
            var f = OptionFile.ForGame(ComponentKind.DDrawCompat, exe);
            f.Set(limit, value);
            f.Save();
        }
        Set("60");
        Assert.Equal(("FpsLimiter=flipstart(60)", "60"), (File.ReadAllText(t["DDrawCompat.ini"]).Trim(), Get()));
        Set("60.0");
        Assert.Equal("60", Get());
        Set("0.0");
        Assert.Null(Get());
        File.WriteAllText(t["DDrawCompat.ini"], "# mine\r\nFpsLimiter = msgloop(75)\r\nVSync = on\r\n");
        Assert.Equal("75", Get());
        Set("100");
        Assert.Contains("msgloop(100)", File.ReadAllText(t["DDrawCompat.ini"]));
        Assert.StartsWith("# mine\r\n", File.ReadAllText(t["DDrawCompat.ini"]));
        Set(null);
        Assert.DoesNotContain("FpsLimiter", File.ReadAllText(t["DDrawCompat.ini"]));
        Assert.Contains("VSync = on", File.ReadAllText(t["DDrawCompat.ini"]));
        foreach (var no in new[] { "9", "201", "x" }) Assert.NotNull(limit.Validate(no));
        foreach (var yes in new[] { "0", "10", "200" }) Assert.Null(limit.Validate(yes));
    }
}
