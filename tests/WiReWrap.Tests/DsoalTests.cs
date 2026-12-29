using System.Security.Cryptography;
using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

/// <summary>DSOAL, which takes reAL's place as the game's dsound.dll.</summary>
public class DsoalTests
{
    private static SourceFile Real(TempDir t) => SourceFile.Of(t.Pe(@"src\real\dsound.dll", text: "reAL.ini reAL-version:3.2.2"));
    private static SourceFile Winmm(TempDir t) => SourceFile.Of(t.Pe(@"src\real\winmm.dll", text: "reAL_winmm_bind reAL-version:3.2.2"));

    private static InstallRequest Dsoal(TempDir t, string exe, string build = "r1") => new(exe, null, null, null)
    {
        Wrappers = [.. new[] { "dsound.dll", "dsoal-aldrv.dll" }.Select(n => new WrapperFile(n, SourceFile.Of(t.Pe($@"src\{build}\{n}", text: build + n)), Engines.Dsoal, build))],
    };

    private static Dictionary<string, string> Files(TempDir t) => Directory.GetFiles(t["g"], "*", SearchOption.AllDirectories)
        .ToDictionary(f => Path.GetRelativePath(t["g"], f), f => Convert.ToBase64String(File.ReadAllBytes(f)));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangesPlacesWithRealAndGoesWithoutATrace(bool hasOwn)
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        if (hasOwn) foreach (var n in new[] { "dsound.dll", "dsoal-aldrv.dll" }) t.Pe(@"g\" + n, text: "the user's own");
        var before = Files(t);
        var remove = new InstallRequest(exe, null, null, null);
        var real = remove with { Dsound = Real(t), Winmm = Winmm(t) };
        foreach (var (request, expected) in new[] { (Dsoal(t, exe), Engines.Dsoal), (Dsoal(t, exe, "r2"), Engines.Dsoal), (real, Engines.Real | Engines.RealWinmm), (Dsoal(t, exe), Engines.Dsoal) })
        {
            Installer.Apply(request);
            var s = Installer.GetState(exe);
            Assert.Equal((expected, expected, Engines.None), (s.Engines, s.Wanted, s.Lost));
            Assert.Equal(expected == Engines.Dsoal ? request.Wrappers[0].Version : null, s.DsoalVersion);
            if (expected == Engines.Dsoal) Assert.Null(s.ForeignDsound);
        }
        Installer.Apply(remove);
        Assert.Equal(before, Files(t));
        Assert.Throws<UserException>(() => Installer.Apply(Dsoal(t, exe) with { Dsound = Real(t) }));
        Assert.Equal(before, Files(t));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GothicGetsItWhereItLooks(bool hasUnion)
    {
        using var t = new TempDir();
        t.Pe(@"g\vdfs32g.dll");
        var exe = t.Pe(@"g\Gothic2.exe");
        File.WriteAllText(t[@"g\SystemPack.ini"], "[DEBUG]\r\nFixMss=1\r\n");
        if (hasUnion) File.WriteAllText(t[@"g\Union.patch"], "");
        var before = Files(t);
        foreach (var build in new[] { "r1", "r1", "r2" }) Installer.Apply(Dsoal(t, exe, build));
        Assert.Equal(!hasUnion, File.Exists(t[@"g\pre.load"]));
        if (hasUnion) Assert.Equal(File.ReadAllBytes(t[@"g\dsound.dll"]), File.ReadAllBytes(t[@"g\Autorun\dsound.dll"]));
        Assert.Equal((Engines.Dsoal, null), (Installer.GetState(exe).Engines, Installer.GetState(exe).ForeignDsound));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(before, Files(t));
        Assert.False(Directory.Exists(t[@"g\Autorun"]));
    }

    [Fact]
    public void AFileThatIsGoneIsNoticed()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        Installer.Apply(Dsoal(t, exe));
        t.Pe(@"g\dsound.dll", text: "an update of the game");
        var s = Installer.GetState(exe);
        Assert.Equal((Engines.Dsoal, "dsound.dll"), (s.Lost, s.LostFiles));
        Installer.Apply(Dsoal(t, exe));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.EndsWith("an update of the game", File.ReadAllText(t[@"g\dsound.dll"]));
    }

    [Fact]
    public void ReplacesRealInTheChoiceAndTheOtherWayRound()
    {
        const Engines all = Engines.Real | Engines.RealWinmm | Engines.Dsoal | Engines.OpenAlSoft;
        Assert.Equal(Engines.Dsoal | Engines.OpenAlSoft, Wrappers.Adjust(all, Engines.Dsoal));
        Assert.Equal(all & ~Engines.Dsoal, Wrappers.Adjust(all, Engines.Real));
        Assert.Equal(Engines.OpenAlSoft, Wrappers.Adjust(Engines.RealWinmm | Engines.OpenAlSoft, Engines.Real));
    }

    [Fact]
    public async Task TakesTheNewestBuildOutOfThePackageInThePackage()
    {
        string[] files = ["Win32/dsound.dll", "Win32/dsoal-aldrv.dll", "Win32/log.cmd", "Win64/dsound.dll", "Win64/dsoal-aldrv.dll", "Documentation/DSOAL-License.txt", "Documentation/../../evil.dll"];
        var package = Fake.Zip(Fake.Zip("x"u8, [.. files.SelectMany(f => new[] { "DSOAL/" + f, "DSOAL+HRTF/" + f })]), "DSOAL_r700.zip");
        string Asset(string name, string sha) => $$"""{"name":"{{name}}","browser_download_url":"https://github.com/kcat/dsoal/{{name}}","digest":"sha256:{{sha}}","created_at":"2026-12-28T04:50:05Z"}""";
        var answer = $$"""{"tag_name":"archive","html_url":"https://github.com/kcat/dsoal/p","prerelease":true,"assets":[{{Asset("DSOAL_r99.zip", "0")}},{{Asset("DSOAL_r700.zip", Convert.ToHexString(SHA256.HashData(package)))}},{{Asset("DSOAL_r701.7z", "0")}}]}""";
        using var t = new TempDir();
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(url => url.EndsWith("/releases/tags/archive") ? Encoding.UTF8.GetBytes(answer) : url.EndsWith("DSOAL_r700.zip") ? package : null));
        var release = await store.GetLatestAsync(ComponentKind.Dsoal);
        Assert.Equal(("r700", 2026), (release.Version, release.Published.Year));
        await store.DownloadAsync(ComponentKind.Dsoal, release);
        var folder = store.Folder(ComponentKind.Dsoal)!;
        Assert.Equal(["Documentation\\DSOAL-License.txt", "Win32\\dsoal-aldrv.dll", "Win32\\dsound.dll", "Win64\\dsoal-aldrv.dll", "Win64\\dsound.dll", "release.json"],
            Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f)).Order(StringComparer.Ordinal));
        Assert.Empty(Directory.GetFiles(t.Path, "evil.dll", SearchOption.AllDirectories));
    }

    [Fact]
    public void FindsItOnceWhereThePackageHasItTwice()
    {
        string[] files = ["Win32/dsound.dll", "Win32/dsoal-aldrv.dll", "Win64/dsound.dll", "Win64/dsoal-aldrv.dll"];
        IEnumerable<string> Tops(params string[] tops) => ComponentStore.Find([.. tops.SelectMany(top => files.Select(f => top + f))]).Where(f => f.Kind == ComponentKind.Dsoal).Select(f => f.Top);
        Assert.Equal(["a/DSOAL/"], Tops("a/DSOAL/", "a/DSOAL+HRTF/"));
        Assert.Equal([""], Tops(""));
    }

    [Fact]
    public void WritesOpenAlSoftsLog()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var paths = new AppPaths(t["data"], t["roaming"]);
        Assert.Equal(SoundLog.AlsoftFile(paths, exe), SoundLog.Variables(paths, exe, Engines.Dsoal)["ALSOFT_LOGFILE"]);
    }
}
