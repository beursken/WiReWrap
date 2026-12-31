using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

/// <summary>Updating itself, starts that fail, reports, and what is left behind.</summary>
public class CareTests
{
    private static string System32(string name) => Path.Combine(Environment.SystemDirectory, name);

    private static ComponentStore Offering(TempDir t, byte[] zip, string? sha, string url = "https://github.com/me/WiReWrap/releases/download/v1.1.0/WiReWrap-1.1.0-win-x64.zip")
    {
        var release = JsonSerializer.SerializeToUtf8Bytes(new
        {
            tag_name = "v1.1.0", html_url = "https://github.com/me/WiReWrap", published_at = "2027-01-02T00:00:00Z", body = "",
            assets = new[]
            {
                new { name = "WiReWrap-1.1.0-win-x64-standalone.zip", browser_download_url = "https://github.com/me/WiReWrap/big", digest = "sha256:00" },
                new { name = "WiReWrap-1.1.0-win-x64.zip", browser_download_url = url, digest = sha is null ? null! : "sha256:" + sha },
            },
        });
        return new ComponentStore(new AppPaths(t["data"], t["roaming"]), new Fake(new Dictionary<string, byte[]> { ["https://api.github.com/repos/me/WiReWrap/releases/latest"] = release, [url] = zip }.GetValueOrDefault));
    }

    private static readonly AppBuild Build = new("me/WiReWrap", false, "1.0.0", "WiReWrap.exe");

    [Fact]
    public async Task FetchesItsOwnVariantAndChecksIt()
    {
        using var t = new TempDir();
        byte[] program = [1, 2, 3], zip = Fake.Zip(program, "WiReWrap.exe");
        var store = Offering(t, zip, Convert.ToHexString(SHA256.HashData(zip)));
        var r = await store.GetLatestAsync(Build);
        Assert.Equal(("1.1.0", "WiReWrap-1.1.0-win-x64.zip"), (r!.Version, r.AssetName));
        Assert.Equal(program, await store.FetchAppAsync(r));
        Assert.EndsWith("-standalone.zip", (await store.GetLatestAsync(Build with { Standalone = true }))!.AssetName);
    }

    /// <summary>GitHub's "latest" leaves beta versions out.</summary>
    [Fact]
    public async Task OnlyABetaVersionLearnsOfOthers()
    {
        using var t = new TempDir();
        static object Made(string version) => new { tag_name = "v" + version, html_url = "", published_at = "2027-01-02T00:00:00Z", body = "", prerelease = version.Contains('-'), assets = new[] { new { name = $"WiReWrap-{version}-win-x64.zip", browser_download_url = $"https://github.com/me/WiReWrap/{version}", digest = "sha256:00" } } };
        async Task<string?> Latest(AppBuild build, params string[] versions) => (await new ComponentStore(new AppPaths(t["data"], t["roaming"]), new Fake(new Dictionary<string, byte[]>
        {
            ["https://api.github.com/repos/me/WiReWrap/releases?per_page=100"] = JsonSerializer.SerializeToUtf8Bytes(versions.Select(Made)),
        }.GetValueOrDefault)).GetLatestAsync(build))?.Version;
        var beta = Build with { Version = "1.0.0-beta.1" };
        Assert.Equal("1.0.0-beta.10", await Latest(beta, "1.0.0-beta.2", "1.0.0-beta.10", "1.0.0-beta.1"));
        Assert.Equal("1.0.0", await Latest(beta, "1.0.0-beta.2", "1.0.0"));
        Assert.Null(await Latest(beta));
        Assert.Null(await Latest(Build, "1.1.0-beta.1"));
    }

    [Fact]
    public async Task NoPublishedVersionIsNoErrorAndIsAskedForOnceADay()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        Assert.Null(await new ComponentStore(paths, new Fake(_ => null)).GetLatestAsync(Build));
        var s = new AppSettings();
        s.Remember("WiReWrap", null);
        s.Save(paths);
        var again = AppSettings.Load(paths);
        Assert.Null(again.Checked["WiReWrap"].Release);
        Assert.False(again.IsDue("WiReWrap", DateTime.Now));
    }

    [Fact]
    public async Task TakesNoProgramThatIsUnknownForeignOrIncomplete()
    {
        using var t = new TempDir();
        var zip = Fake.Zip([1], "WiReWrap.exe");
        async Task Refused(ComponentStore s) => await Assert.ThrowsAsync<UserException>(async () => await s.FetchAppAsync((await s.GetLatestAsync(Build))!));
        await Refused(Offering(t, zip, null));
        await Refused(Offering(t, zip, new string('0', 64)));
        await Refused(Offering(t, zip, Convert.ToHexString(SHA256.HashData(zip)), "https://github.com/other/WiReWrap/x.zip"));
        var other = Fake.Zip([1], "other.exe");
        await Refused(Offering(t, other, Convert.ToHexString(SHA256.HashData(other))));
    }

    [Fact]
    public async Task ReplacesAProgramThatIsRunning()
    {
        using var t = new TempDir();
        var exe = t["WiReWrap.exe"];
        File.Copy(System32("PING.EXE"), exe);
        var update = File.ReadAllBytes(t.Pe("new.exe", x64: true, text: "new"));
        using var p = Process.Start(new ProcessStartInfo(exe, "-n 30 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        try
        {
            SelfUpdate.Replace(exe, update);
            Assert.False(p.HasExited);
            Assert.Equal(update, File.ReadAllBytes(exe));
            Assert.True(File.Exists(exe + ".old"));
        }
        finally
        {
            p.Kill();
            p.WaitForExit();
        }
        await SelfUpdate.CleanUpAsync(exe);
        Assert.Equal(["WiReWrap.exe", "new.exe"], Directory.GetFiles(t.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void KeepsTheOldProgramWhenTheNewOneIsNone()
    {
        using var t = new TempDir();
        var exe = t.Pe("WiReWrap.exe", x64: true, text: "old");
        var before = File.ReadAllBytes(exe);
        Assert.Throws<UserException>(() => SelfUpdate.Replace(exe, [1, 2, 3]));
        Assert.Equal(before, File.ReadAllBytes(exe));
        Assert.Single(Directory.GetFiles(t.Path));
    }

    [Theory]
    [InlineData("me/WiReWrap", true)]
    [InlineData("", false)]
    [InlineData("me/../x", false)]
    [InlineData("https://github.com/me/x", false)]
    public void LooksForItselfOnlyWhereItCameFrom(string repository, bool can)
    {
        using var t = new TempDir();
        var build = Build with { Repository = repository, Exe = t.Pe("WiReWrap.exe", x64: true) };
        Assert.Equal(can, build.CanUpdate);
        File.WriteAllText(t["WiReWrap.dll"], "");
        Assert.False(build.CanUpdate);
    }

    [Fact]
    public void AsksAProjectOnceADay()
    {
        var now = new DateTime(2027, 1, 2, 9, 0, 0, DateTimeKind.Local);
        var s = new AppSettings();
        Assert.True(s.IsDue("reAL", now));
        s.Checked["reAL"] = new CheckedRelease(new Release("1", "", "", null, default, "", ""), new DateTimeOffset(now.AddHours(-1)));
        Assert.False(s.IsDue("reAL", now));
        Assert.True(s.IsDue("Xidi", now));
        Assert.True(s.IsDue("reAL", now.AddDays(1)));
        Assert.True(s.IsDue("reAL", now.AddDays(-1)));
        s.LimitedAt = new DateTimeOffset(now.AddHours(-1));
        Assert.False(s.IsDue("Xidi", now));
        Assert.True(s.IsDue("Xidi", now.AddDays(1)));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    public async Task KnowsWhenGitHubTakesNoMoreQuestions(HttpStatusCode code, bool isLimit)
    {
        using var t = new TempDir();
        var store = new ComponentStore(new AppPaths(t["data"], t["roaming"]), new Fake(_ => null, code));
        Assert.Equal(isLimit, (await Assert.ThrowsAsync<UserException>(() => store.GetLatestAsync(ComponentKind.Real))).IsLimit);
    }

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    [Fact]
    public void FeedbackNamesTheGameAndItsWrappersOnly()
    {
        Assert.Equal("https://github.com/me/WiReWrap/issues/new?template=configuration.yml&title=Tom%20%26%20Jerry&game=Tom%20%26%20Jerry&versions=reAL%203.2.2%20%2B%204%20GB",
            Build.FeedbackUrl("Tom & Jerry", "reAL 3.2.2 + 4 GB"));
        var form = File.ReadAllText(Path.Combine(Here(), "..", "..", ".github", "ISSUE_TEMPLATE", "configuration.yml"));
        foreach (var field in new[] { "game", "versions" }) Assert.Contains($"id: {field}\n", form.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void RemembersWhatItNeedsLater()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        var s = new AppSettings { Before = { [@"C:\g\g.exe"] = Engines.Real | Engines.DxWnd } };
        s.SetOwn(@"C:\g\dgVoodoo.conf", true);
        s.SetOwn(@"c:\G\DGVOODOO.conf", true);
        s.Checked["reAL"] = new CheckedRelease(new Release("3.2.2", "a", "b", "c", default, "n", "p"), DateTimeOffset.UnixEpoch);
        s.Save(paths);
        var r = AppSettings.Load(paths);
        Assert.Equal(Engines.Real | Engines.DxWnd, r.Before[@"C:\g\g.exe"]);
        Assert.Single(r.OwnFiles);
        Assert.True(r.IsOwn(@"C:\g\dgvoodoo.conf"));
        Assert.Equal(s.Checked["reAL"], r.Checked["reAL"]);
    }

    [Fact]
    public async Task NoticesAGameThatEndsAtOnce()
    {
        using var t = new TempDir();
        static Process Run(string exe, string args) => Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false })!;
        async Task<TimeSpan?> Watch(string exe, string args, double early)
        {
            using var p = Run(exe, args);
            var r = await StartWatch.EndedEarlyAsync(p, t.Path, TimeSpan.FromSeconds(early), TimeSpan.FromSeconds(1));
            if (!p.HasExited) p.Kill();
            p.WaitForExit();
            return r;
        }
        Assert.NotNull(await Watch(System32("cmd.exe"), "/c exit 1", 20));
        Assert.Null(await Watch(System32("PING.EXE"), "-n 30 127.0.0.1", 1));

        // a launcher: it ends, and the game runs on from the folder
        File.Copy(System32("PING.EXE"), t["game.exe"]);
        using var game = Run(t["game.exe"], "-n 30 127.0.0.1");
        try { Assert.Null(await Watch(System32("cmd.exe"), "/c exit 0", 20)); }
        finally
        {
            game.Kill();
            game.WaitForExit();
        }
    }

    [Theory]
    [InlineData(@"from C:\Users\Max Muster\My Games\dsound.dll loaded", @"from …\dsound.dll loaded")]
    [InlineData(@"C:/Users/max/x.ini and D:\\Spiele\\Übung\\y.dll", @"…\x.ini and …\y.dll")]
    [InlineData(@"\\nas\privat\z.log", @"…\z.log")]
    [InlineData("user MAX on PC-7, Maximum 5", "user <user> on <computer>, Maximum 5")]
    [InlineData("https://github.com/x/y 12:30:05", "https://github.com/x/y 12:30:05")]
    public void TakesNamesAndFoldersOutOfAReport(string text, string expected) => Assert.Equal(expected, Report.Anonymize(text, ["max"], ["PC-7"]));

    [Fact]
    public void ReportsAGameWithoutItsFolder()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        var exe = t.Pe(@"Geheimer Ordner\game.exe");
        File.WriteAllText(t[@"Geheimer Ordner\reAL.log"], $"[1] reAL loaded into {exe}\r\n");
        File.WriteAllText(t[@"Geheimer Ordner\reAL.ini"], "[reAL]\r\nbuffers=7\r\n");
        t.Pe(@"Geheimer Ordner\dsound.dll");
        var r = Report.Create(paths, new ComponentStore(paths), "1.0.0", new Report.Game("Test", exe, GameAnalyzer.Analyze(exe, null)));
        Assert.Contains("Program: game.exe", r);
        Assert.Contains(@"loaded into …\game.exe", r);
        Assert.Contains("dsound.dll: ", r);
        Assert.DoesNotContain("Geheimer Ordner", r);
        Assert.DoesNotContain(@":\", r);
    }

    [Fact]
    public void KnowsTheNamesOfSettingsFiles()
    {
        Assert.All(["reAL.ini", "alsoft.ini", "dgVoodoo.conf", "XIDI.INI", "dxwnd.dxw", "dxwrapper.ini", "dxvk.conf", "dxgi.ini", "DDrawCompat.ini"], n => Assert.True(OptionFile.IsName(n)));
        Assert.All(["", "game.exe", "WiReWrap.json", @"..\reAL.ini", "reAL.ini.bak"], n => Assert.False(OptionFile.IsName(n)));
        Assert.Equal(9, OptionFile.Kinds.Count);
    }

    [Fact]
    public void DeletesOnlySettingsBesideTheGame()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        foreach (var f in new[] { @"game\dgVoodoo.conf", @"game\save.dat", "Xidi.ini" }) File.WriteAllText(t[f], "x");
        File.SetAttributes(t[@"game\dgVoodoo.conf"], FileAttributes.ReadOnly);
        var nothing = new InstallRequest(exe, null, null, null);
        Assert.Throws<UserException>(() => Elevation.Install(nothing, null, ["save.dat"]));
        Assert.Throws<UserException>(() => Elevation.Install(nothing, null, [@"..\Xidi.ini"]));
        Elevation.Install(nothing, null, ["dgVoodoo.conf", "Xidi.ini"]);
        Assert.Equal(["game.exe", "save.dat"], Directory.GetFiles(t["game"]).Select(Path.GetFileName).Order());
        Assert.True(File.Exists(t["Xidi.ini"]));
    }
}

public class DamagedSettingsTests
{
    [Theory]
    [InlineData("{ \"Language\": \"d")]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("{ \"ExtraFolders\": null }")]
    public void AreSetAsideAndNotOverwritten(string damaged)
    {
        using var t = new TempDir();
        var paths = new AppPaths(t.Path, t.Path);
        File.WriteAllText(paths.StateFile, damaged);
        var s = AppSettings.Load(paths);
        s.Save(paths);
        Assert.Equal(damaged, File.ReadAllText(s.SetAside!));
        Assert.Null(AppSettings.Load(paths).SetAside);
    }

    [Fact]
    public void KnowAFolderHoweverItIsWritten()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t.Path, t.Path);
        File.WriteAllText(paths.StateFile, """{ "ChosenExe": { "C:\\Games\\Quest": "a.exe", "c:\\games\\quest": "b.exe" } }""");
        Assert.Equal("b.exe", AppSettings.Load(paths).ChosenExe[@"C:\GAMES\QUEST"]);
    }

    [Fact]
    public void AreLeftAloneWhileTheyCannotBeRead()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t.Path, t.Path);
        new AppSettings { Language = "fr" }.Save(paths);
        AppSettings s;
        using (new FileStream(paths.StateFile, FileMode.Open, FileAccess.Read, FileShare.None)) s = AppSettings.Load(paths);
        Assert.True(s.IsUnreadable);
        s.Save(paths);
        Assert.Equal("fr", AppSettings.Load(paths).Language);
    }
}
