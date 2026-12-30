using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class IntroTests
{
    private static readonly GameInfo Commando = GameDatabase.LoadEmbedded().Match("Star Wars: Republic Commando")!;

    /// <summary>The head of a Bink film of so many seconds.</summary>
    internal static byte[] Bink(uint seconds)
    {
        var b = new byte[128];
        "BIKi"u8.CopyTo(b);
        foreach (var (at, value) in new[] { (8, seconds * 30), (28, 30u), (32, 1u) }) BitConverter.TryWriteBytes(b.AsSpan(at), value);
        return b;
    }

    private static string Put(TempDir t, string name, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(t[name])!);
        File.WriteAllBytes(t[name], content);
        return t[name];
    }

    [Fact]
    public void OnlyRealFilmsAreOffered()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"Game\System\game.exe");
        Put(t, @"Game\Movies\logo.bik", Bink(12));
        Put(t, @"Game\Movies\UbiSoft.bik", Bink(5));
        Put(t, @"Game\Movies\intro_story.bik", Bink(600));
        Put(t, @"Game\Movies\level1.bik", Bink(12));
        Put(t, @"Game\Movies\introduction.bik", Bink(12));
        Put(t, @"Game\Movies\fake_logo.bik", new byte[128]);
        Put(t, @"Game\Movies\empty_logo.bik", []);
        Put(t, @"Game\Backup\logo.bik", Bink(12));
        Put(t, @"Game\logo.png", Bink(12));
        Put(t, @"Other\logo.bik", Bink(12));
        var found = IntroVideos.Find(exe, Path.GetDirectoryName(exe)!, null);
        Assert.Equal([("logo.bik", 12), ("UbiSoft.bik", 5)], found.Select(v => (Path.GetFileName(v.File), (int)v.Length!.Value.TotalSeconds)));
        Assert.All(found, v => Assert.False(v.IsKnown || v.IsSkipped));
    }

    [Fact]
    public void TheListsOwnComeFirstAndGamesThatNeedTheirFilmsAreLeftAlone()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"Game\GameData\System\game.exe");
        Put(t, @"Game\GameData\Movies\LECIntro.avi", Bink(12));
        Put(t, @"Game\GameData\Movies\alogo.bik", Bink(12));
        Assert.Equal([("LECIntro.avi", true), ("alogo.bik", false)], IntroVideos.Find(exe, t["Game"], Commando).Select(v => (Path.GetFileName(v.File), v.IsKnown)));
        Assert.Empty(IntroVideos.Find(exe, t["Game"], GameDatabase.LoadEmbedded().Match("Manhunt")));
    }

    [Theory]
    [InlineData(@"C:\G\Data\Video\G3_Logo_04.bik", @"Data\Video\G3_Logo_0*.bik", true)]
    [InlineData(@"C:\G\MOVIES\ealogo.VP6", @"movies\EALogo.vp6", true)]
    [InlineData(@"C:\G\Other\ealogo.vp6", @"movies\EALogo.vp6", false)]
    [InlineData(@"C:\G\video\new world logo.bik", @"New?World?Logo.bik", true)]
    public void PlacesAreComparedFromTheirEnd(string file, string place, bool fits) => Assert.Equal(fits, IntroVideos.Fits(file, place));

    [Fact]
    public void LengthsAreReadFromTheHead()
    {
        using var t = new TempDir();
        static byte[] Of(ReadOnlySpan<byte> start, params (int At, uint Value)[] values)
        {
            var b = new byte[256];
            start.CopyTo(b);
            foreach (var (at, value) in values) BitConverter.TryWriteBytes(b.AsSpan(at), value);
            return b;
        }
        var avi = Of("RIFF\0\0\0\0AVI LIST\0\0\0\0hdrlavih"u8, (32, 40000), (48, 250));
        foreach (var (content, seconds) in new (byte[], double?)[]
        {
            (Of("SMK2"u8, (12, 150), (16, 100)), 15), (Of("SMK2"u8, (12, 150), (16, unchecked((uint)-6667))), 10), (Of("SMK4"u8, (12, 50)), 5), (avi, 10),
            // (one of The Battle for Middle-earth)
            (Of("AVP6\x08\0\0\0MVhd"u8, (24, 310), (32, 982027), (36, 32767)), 10.3), (Of([0, 0, 1, 0xBA]), null), (Of("BIKi"u8), null),
        })
        {
            Assert.True(IntroVideos.TryRead(Put(t, "a", content), out var length));
            Assert.Equal(seconds, length is { } l ? Math.Round(l.TotalSeconds, 1) : null);
        }
        Assert.False(IntroVideos.TryRead(Put(t, "a", Of("MZ"u8)), out _));
        Assert.False(IntroVideos.TryRead(t["none"], out _));
    }

    [Fact]
    public void FilmsAreSetAsideAndBroughtBack()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"Game\game.exe");
        string logo = Put(t, @"Game\logo.bik", Bink(12)), intro = Put(t, @"Game\intro.bik", Bink(20));
        void Turn(bool skip, params string[] files) => Elevation.Edit(t["Game"], [], [.. files.Select(f => new VideoMove(f, skip))]);
        IReadOnlyList<IntroVideo> Look() => IntroVideos.Find(exe, t["Game"], null);
        Turn(true, logo, intro);
        Assert.False(File.Exists(logo));
        Assert.All(Look(), v => Assert.True(v.IsSkipped));
        Assert.Equal([intro, logo], Look().Select(v => v.File));
        // (a repair of the game brings one back, and it is skipped once more)
        File.WriteAllBytes(logo, Bink(13));
        Assert.Equal([true, false], Look().Select(v => v.IsSkipped));
        Turn(true, logo);
        Assert.Equal(13, Look()[1].Length!.Value.TotalSeconds);
        Turn(false, logo, intro);
        Assert.Equal(["game.exe", "intro.bik", "logo.bik"], t.Names("Game"));
        // (what is left over goes where the game has its own again)
        Turn(true, logo);
        File.WriteAllBytes(logo, Bink(14));
        Turn(false, logo);
        Assert.Equal(["game.exe", "intro.bik", "logo.bik"], t.Names("Game"));
        Assert.Equal(14, Look()[1].Length!.Value.TotalSeconds);
    }

    [Fact]
    public void AllAreSetAsideOrNone()
    {
        using var t = new TempDir();
        string logo = Put(t, @"Game\logo.bik", Bink(12)), intro = Put(t, @"Game\intro.bik", Bink(20));
        using (new FileStream(intro, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<UserException>(() => Elevation.Edit(t["Game"], [], [new(logo, true), new(intro, true)]));
        Assert.Equal(["intro.bik", "logo.bik"], t.Names("Game"));
    }

    [Theory]
    [InlineData(@"C:\Games\G\Movies\logo.bik", true)]
    [InlineData(@"C:\Games\G\System\..\..\..\Windows\logo.bik", false)]
    [InlineData(@"C:\Games\G\game.dll", false)]
    [InlineData(@"C:\Users\logo.bik", false)]
    [InlineData(@"logo.bik", false)]
    public void AdministratorsRightsAreForFilmsOfTheGameOnly(string file, bool isAllowed)
    {
        var job = new ElevatedJob(null) { Exe = @"C:\Games\G\System\game.exe", Videos = [new(file, true)] };
        if (isAllowed) Elevation.CheckPlaces(job);
        else Assert.Throws<UserException>(() => Elevation.CheckPlaces(job));
        Assert.Throws<UserException>(() => Elevation.CheckPlaces(job with { Exe = null }));
    }

    [Fact]
    public void TheListIsConsistent()
    {
        var games = GameDatabase.LoadEmbedded().Games.Select(g => g.Name).ToHashSet();
        Assert.All(GameExtras.All, e =>
        {
            Assert.Contains(e.Name, games);
            Assert.True(e.Intros.Length > 0 || e.NeedsVideos || e.Links.Length > 0);
            Assert.False(e.NeedsVideos && e.Intros.Length > 0);
            Assert.Equal(e.Intros.Length > 0, e.Source is not null);
            Assert.All(e.Intros, i => Assert.True(IntroVideos.IsVideo(i) && !i.Contains('/')));
            Assert.All(e.Links, l => Assert.True(l.Url.StartsWith("https://") && l.Name.Length > 0));
        });
        Assert.NotNull(GameExtras.For(Commando));
    }
}
