using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class DatabaseTests
{
    private static readonly GameDatabase Db = GameDatabase.LoadEmbedded();

    [Theory]
    [InlineData("Deus Ex: Game of the Year Edition", "Deus Ex")]
    [InlineData("Thief™ Gold", "Thief: The Dark Project")]
    [InlineData("Unreal Tournament: Game of the Year Edition", "Unreal Tournament")]
    [InlineData("Grand Theft Auto: San Andreas", "Grand Theft Auto: San Andreas")]
    [InlineData("STAR WARS™ Battlefront (Classic, 2004)", "Star Wars: Battlefront")]
    [InlineData("S.T.A.L.K.E.R.: Shadow of Chernobyl", "S.T.A.L.K.E.R.: Shadow of Chernobyl")]
    [InlineData("The Lord of the Rings, The Rise of the Witch-king", "Battle for Middle-earth 2: The Rise of the Witch-king")]
    [InlineData("BFME1", "Battle for Middle-earth")]
    [InlineData("Gothic II: Gold Edition", "Gothic 2")]
    public void FindsTheGameUnderItsStoreTitle(string title, string expected) => Assert.Equal(expected, Db.Match(title)?.Name);

    [Theory]
    [InlineData("Gothic 1 Remake")]
    [InlineData("Half-Life 2")]
    [InlineData("Grand Theft Auto: San Andreas – The Definitive Edition")]
    [InlineData("Mafia: Definitive Edition")]
    [InlineData("Microsoft Edge")]
    [InlineData("Baldur's Gate 3")]
    [InlineData("Edition")]
    [InlineData("")]
    public void DoesNotTakeAnotherGameForIt(string title) => Assert.Null(Db.Match(title));

    [Fact]
    public void EveryGameIsFoundByItsOwnName() => Assert.All(Db.Games, g => Assert.NotNull(Db.Match(g.Name)));
}

public class AnalyzerTests
{
    private static GameInfo Info(string? api) => new() { Name = "x", Api = api };

    [Theory]
    [InlineData(Bits.X86, true, false, null, Engines.Real)]
    [InlineData(Bits.X86, false, true, null, Engines.OpenAlSoft)]
    [InlineData(Bits.X86, true, true, null, Engines.Real | Engines.OpenAlSoft)]
    [InlineData(Bits.X86, true, true, "openal", Engines.OpenAlSoft)]
    [InlineData(Bits.X86, true, true, "dsound", Engines.Real)]
    [InlineData(Bits.X64, true, true, null, Engines.OpenAlSoft)]
    [InlineData(Bits.X64, true, false, null, Engines.None)]
    public void PicksTheEngine(Bits bits, bool ds, bool al, string? api, Engines expected) =>
        Assert.Equal(expected, GameAnalyzer.Decide(bits, ds, al, false, Info(api)).Recommended);

    [Theory]
    [InlineData("", null, Engines.None)]
    [InlineData("OPENAL32.dll", null, Engines.Real | Engines.OpenAlSoft)]
    [InlineData("", "dsound", Engines.Real)]
    [InlineData("", null, Engines.Real, 2)]
    public void FmodOnTodaysWindowsPassesDirectSoundBy(string also, string? api, Engines expected, params int[] eax)
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe", text: "FMOD WASAPI Output\0dsound.dll\0" + also);
        Assert.Equal(expected, GameAnalyzer.Analyze(exe, Info(api) with { Eax = eax }).Recommended);
        // (a library beside the game tells less: many a game asks it for DirectSound)
        t.Pe("fmodex.dll", text: "FMOD WASAPI Output\0dsound.dll");
        Assert.Equal(Engines.Real, GameAnalyzer.Analyze(t.Pe("other.exe"), null).Recommended);
    }

    [Fact]
    public void SeesSoundLoadedByAnEngineDll()
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe");
        t.Pe("mss32.dll", text: "....DSOUND.DLL\0");
        var a = GameAnalyzer.Analyze(exe, null);
        Assert.True(a.DirectSound);
        Assert.Equal(Engines.Real, a.Recommended);
    }

    [Fact]
    public void PrefersTheGameToItsHelpers()
    {
        using var t = new TempDir();
        t.Pe("unins000.exe");
        t.Pe("Launcher.exe", text: new string('x', 400000));
        t.Pe(@"System\WorldBuilder.exe", text: "dsound.dll" + new string('x', 4000000));
        var exe = t.Pe(@"System\DeusEx.exe");
        Assert.Equal(exe, GameAnalyzer.FindExecutables(t.Path, "Deus Ex")[0]);
    }

    [Theory]
    [InlineData("Test Drive", "TestDrive.exe"), InlineData("Test Drive Unlimited", "TestDrive.exe"), InlineData("Crash Bandicoot", "CrashBandicoot.exe")]
    public void AWordOfTheTitleDoesNotRuleAProgramOut(string title, string name)
    {
        using var t = new TempDir();
        t.Pe("Movie.exe");
        t.Pe(GameDatabase.Key(title) + "Editor.exe");
        Assert.Equal(t.Pe(name), GameAnalyzer.FindExecutables(t.Path, title)[0]);
    }

    [Fact]
    public void TitlesInOtherScriptsAreToldApart()
    {
        string[] titles = ["Игра", "Другая игра", "游戏", "Игра 2", "Другая 2", "???", "!!!"];
        Assert.Equal(titles.Length, titles.Select(GameDatabase.Key).Distinct().Count());
        Assert.Equal(GameDatabase.Key("ИГРА II"), GameDatabase.Key("Игра 2"));
    }

    [Theory]
    [InlineData("Against.log", true), InlineData("game.log", true)]
    [InlineData("install.log", false), InlineData("unins000.log", false), InlineData("GameSetup.log", false), InlineData("inst_1.log", false)]
    public void OnlyLogsOfASetupAreLeftOut(string name, bool isShown)
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        File.WriteAllText(t[@"g\" + name], "x");
        Assert.Equal(isShown, GameLogs.Find(new AppPaths(t["d"], t["r"]), exe, t["desk"]).Count == 1);
    }

    [Fact]
    public void SettingsThatCannotBeReadDoNotCountAsAGamesOwn()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var ini = t[@"g\reAL.ini"];
        File.WriteAllText(ini, "[default]\r\nhrtf=off\r\n");
        using (new FileStream(ini, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.False(Profile.IsOverridden(exe));
        Assert.True(Profile.IsOverridden(exe));
    }

    [Fact]
    public void FindsAGameInAFolder()
    {
        using var t = new TempDir();
        t.Pe(@"Deus Ex\System\DeusEx.exe", text: "dsound.dll");
        t.Pe(@"Something\Something.exe");
        var g = new GameScanner(GameDatabase.LoadEmbedded()).Resolve(new Candidate("Deus Ex", t["Deus Ex"], "Test"));
        Assert.Equal(t[@"Deus Ex\System\DeusEx.exe"], g?.Exe);
        Assert.Null(new GameScanner(GameDatabase.LoadEmbedded()).Resolve(new Candidate("Something", t["Something"], "Test")));
    }

    [Fact]
    public void AnOldProgramLeftBesideTheGameIsNotTakenForIt()
    {
        using var t = new TempDir();
        var old = t.Pe(@"StarCraft\StarCraft.exe", text: "dsound.dll");
        var now = t.Pe(@"StarCraft\x86\StarCraft.exe", text: "dsound.dll\0Do not check for the presence of Blizzard Launcher");
        string? Found(string? icon) => new GameScanner(GameDatabase.LoadEmbedded()).Resolve(new Candidate("StarCraft", t["StarCraft"], GameScanner.InstalledPrograms, icon))?.Exe;
        Assert.Equal((old, now, old), (Found(null), Found(now), Found(t["StarCraft.ico"])));
        Assert.Equal(("", "-launch"), (FileMarks.StartArguments(old), FileMarks.StartArguments(now)));
    }

    [Fact]
    public void AFolderOfManyProgramsIsNoGame()
    {
        static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        using var t = new TempDir();
        t.Pe(@"Games\Other\Other.exe");
        var windows = Folder(Environment.SpecialFolder.Windows);
        foreach (var f in new[] { windows, Path.Combine(windows, "Installer"), Path.GetPathRoot(windows)!, Folder(Environment.SpecialFolder.ProgramFilesX86) + "\\", Folder(Environment.SpecialFolder.UserProfile), t["Games"] })
            Assert.Null(new GameScanner(GameDatabase.LoadEmbedded()).Resolve(new Candidate("Deus Ex", f, GameScanner.InstalledPrograms)));
        Assert.False(GameScanner.IsShared(t[@"Games\Other"]));
    }

    [Theory]
    [InlineData(@"My Quest\Game.exe", "My Quest"), InlineData(@"My Quest\bin\win32\launcher.exe", "My Quest"), InlineData(@"My Quest\Quest.exe", "Quest"), InlineData(@"Games\game.exe", "game")]
    public void AGameInNoListHasATitleThatTellsItApart(string file, string title)
    {
        using var t = new TempDir();
        Assert.Equal(title, new GameScanner(new GameDatabase([])).FromExe(t.Pe(file)).Title);
    }
}

public class IniTests
{
    [Fact]
    public void KeepsWhatItDoesNotKnow()
    {
        var ini = IniFile.Parse("; note\nlog=1\n\n[default]\n;hrtf=auto\nbuffers=4\n\n[game.exe]\nbuffers=9\n", true);
        ini.Set("default", "Buffers", "6", true);
        ini.Set("default", "hrtf", "builtin", true);
        ini.Set("default", "log", null, true);
        Assert.Equal("; note\r\n\r\n[default]\r\n;hrtf=auto\r\nBuffers=6\r\nhrtf=builtin\r\n\r\n[game.exe]\r\nbuffers=9\r\n", ini.ToString());
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    public void AFileSavedAsUnicodeLosesNothing(string name)
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe");
        File.WriteAllText(t["reAL.ini"], "; Привет, Größe\r\n[default]\r\nhrtf=off\r\nlogfile=C:\\ä\\a.log\r\n", System.Text.Encoding.GetEncoding(name));
        var file = OptionFile.ForGame(ComponentKind.Real, exe);
        Assert.Equal("off", file.Get(RealOptions.All.First(o => o.Key == "hrtf")));
        file.Set(RealOptions.ReDm, "true");
        file.Save();
        byte[] expected = [.. IniFile.Utf8.GetBytes("; Привет, Größe\r\n"), .. IniFile.Ansi.GetBytes("[default]\r\nhrtf=off\r\nlogfile=C:\\ä\\a.log\r\nredm=true\r\n")];
        Assert.Equal(expected, File.ReadAllBytes(t["reAL.ini"]));
        // (and from then on it stays that way)
        file = OptionFile.ForGame(ComponentKind.Real, exe);
        file.Save();
        Assert.Equal(expected, File.ReadAllBytes(t["reAL.ini"]));
    }

    [Fact]
    public void AddsAMissingSectionAndMindsCase()
    {
        var ini = IniFile.Parse("", false);
        ini.Set("eax", "enable", "false");
        Assert.Equal("[eax]\r\nenable=false\r\n", ini.ToString());
        Assert.Null(ini.Get("EAX", "enable"));
    }

    [Fact]
    public void OptionsAreConsistent()
    {
        foreach (var list in new[] { RealOptions.All, AlsoftOptions.All })
        {
            Assert.Equal(list.Count, list.Select(o => (o.Section, o.Key)).Distinct().Count());
            Assert.All(list, o =>
            {
                if (o.Default.Length > 0) Assert.Null(o.Validate(o.Default));
                if (o.Type == OptionType.Choice) Assert.Contains(o.Choices, c => c.Value == o.Default);
            });
        }
    }

    [Fact]
    public void SavesAndRemovesAFile()
    {
        using var t = new TempDir();
        var o = RealOptions.All.First(x => x.Key == "gmdls");
        var f = new OptionFile(ComponentKind.Real, t[@"sub\reAL.ini"]);
        f.Set(o, @"D:\Töne\a.sf2");
        f.Save();
        Assert.Equal(@"D:\Töne\a.sf2", new OptionFile(ComponentKind.Real, f.Path).Get(o));
        Assert.Throws<UserException>(() => f.Set(o, @"D:\音\a.sf2"));
    }
}

public class InstallerTests
{
    private const string Real = "reAL_winmm_bind reAL-version:3.2.2\0", Al = "OpenAL Soft 1.1 ALSOFT 1.25.2\0";

    private static InstallRequest Request(string exe, string? ds = null, string? mm = null, string? al = null) => new(exe,
        ds is null ? null : SourceFile.Of(ds), mm is null ? null : SourceFile.Of(mm), al is null ? null : SourceFile.Of(al));

    [Fact]
    public void SetsTheGamesOwnDllAsideAndPutsItBack()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        File.WriteAllText(t[@"g\dsound.dll"], "own");
        var src = t.Pe("dsound.dll", text: Real);
        Installer.Apply(Request(exe, ds: src));
        Assert.Equal("3.2.2", Installer.GetState(exe).RealVersion);
        Assert.Equal("own", File.ReadAllText(t[@"g\dsound.dll.reAL-backup"]));
        Installer.Apply(Request(exe, ds: src));         // again: the backup must survive
        Assert.Equal("own", File.ReadAllText(t[@"g\dsound.dll.reAL-backup"]));
        Installer.Apply(Request(exe));
        Assert.Equal("own", File.ReadAllText(t[@"g\dsound.dll"]));
        Assert.Equal(["dsound.dll", "game.exe"], Directory.GetFiles(t["g"]).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void LeavesAnOpenAlSoftOfTheGamesOwnAlone()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe", x64: true);
        var own = t.Pe(@"g\OpenAL32.dll", x64: true, text: Al + "own");
        Assert.Null(Installer.GetState(exe).OpenAlSoftVersion);
        Installer.Apply(Request(exe));
        Assert.True(File.Exists(own));
        Installer.Apply(Request(exe, al: t.Pe("soft_oal.dll", x64: true, text: Al)));
        Assert.Equal("1.25.2", Installer.GetState(exe).OpenAlSoftVersion);
        Installer.Apply(Request(exe));
        Assert.EndsWith("own", File.ReadAllText(own));
        Assert.Equal(2, Directory.GetFiles(t["g"]).Length);
    }

    [Fact]
    public void ReplacesUnrealsSecondOpenAlOnlyWhereThereIsOne()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\ut2004.exe");
        File.WriteAllText(t[@"g\DefOpenAL32.dll"], "def");
        var al = t.Pe("soft_oal.dll", text: Al);
        Installer.Apply(Request(exe, al: al));
        Assert.Equal(File.ReadAllBytes(al), File.ReadAllBytes(t[@"g\DefOpenAL32.dll"]));
        Installer.Apply(Request(exe));
        Assert.Equal("def", File.ReadAllText(t[@"g\DefOpenAL32.dll"]));
        Assert.False(File.Exists(t[@"g\OpenAL32.dll"]));
    }

    [Fact]
    public void RefusesWhatWouldBreakAGame()
    {
        using var t = new TempDir();
        var real = t.Pe("dsound.dll", text: Real);
        var al = t.Pe("soft_oal.dll", text: Al);
        var x64 = t.Pe(@"g\game.exe", x64: true);
        Assert.Throws<UserException>(() => Installer.Apply(Request(x64, ds: real)));
        Assert.Throws<UserException>(() => Installer.Apply(Request(x64, al: al)));
        Assert.Single(Directory.GetFiles(t["g"]));
    }

    [Fact]
    public void RefusesTwoOwnDllsAndChangedSources()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var src = t.Pe("dsound.dll", text: Real);
        File.WriteAllText(t[@"g\dsound.dll"], "one");
        File.WriteAllText(t[@"g\dsound.dll.reAL-backup"], "two");
        Assert.Throws<UserException>(() => Installer.Apply(Request(exe, ds: src)));
        File.Delete(t[@"g\dsound.dll.reAL-backup"]);
        var r = Request(exe, ds: src);
        File.AppendAllText(src, "changed");
        Assert.Throws<UserException>(() => Installer.Apply(r));
        Assert.Equal("one", File.ReadAllText(t[@"g\dsound.dll"]));
    }

    [Fact]
    public void AChangedJobIsNotRun()
    {
        using var t = new TempDir();
        File.WriteAllText(t["job.json"], "{}");
        Assert.Throws<UserException>(() => Elevation.RunJobFile(t["job.json"], "00"));
    }
}

public class SystemTests
{
    [Fact]
    public void RedirectsComAndUndoesIt()
    {
        using var t = new TempDir();
        var root = $@"Software\WiReWrapTest-{Guid.NewGuid():N}";
        var src = t.Pe("dsound.dll", text: "reAL_winmm_bind reAL-version:3.2.2\0");
        var s = new SystemIntegration(new AppPaths(t["data"], t["roaming"]), root);
        try
        {
            Assert.False(s.ComRedirected);
            s.SetComRedirect(true, src);
            Assert.True(s.ComRedirected);
            s.SetComRedirect(false, "");
            Assert.False(s.ComRedirected);
            Assert.Empty(Directory.GetFiles(t[@"data\registered"], "*", SearchOption.AllDirectories));
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root, false); }
    }

    [Fact]
    public void RegistersReDmForThisUserAndUndoesIt()
    {
        using var t = new TempDir();
        var root = $@"Software\WiReWrapTest-{Guid.NewGuid():N}";
        var s = new SystemIntegration(new AppPaths(t["data"], t["roaming"]), root);
        var (old, newer) = (t.Pe(@"3.2.2\dsound.dll", text: "reAL.ini reAL-version:3.2.2\0"), t.Pe(@"3.3.1\dsound.dll", text: "reAL.ini reAL-version:3.3.1\0"));
        var copy = t[@"data\registered\reDM.dll"];
        try
        {
            s.SetReDm(true, old);
            Assert.True(s is { ReDmRegistered: true, IsReDmHere: true, ComRedirected: false, IsRedirectedHere: false });
            // (Windows' own, so that games without reDM go on with it)
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(root + @"\{D2AC2881-B39B-11D1-8704-00600893B1BD}\InprocServer32")!)
            {
                Assert.Equal(copy, k.GetValue(null));
                Assert.True(k.GetValue("reAL.previous") is not string before || File.Exists(before));
            }

            // (both copies of reAL in a game would write over each other's lines in one log)
            var ini = t[@"data\registered\dsound.ini"];
            Assert.Contains($"logfile={t[@"data\logs\reDM.log"]}", File.ReadAllText(ini));
            File.Delete(ini);

            // a game that uses it keeps it from being updated until the next start
            using (new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.Read)) s.Refresh(newer);
            Assert.Equal("3.2.2", FileMarks.RealVersion(copy));
            s.Refresh(newer);
            Assert.Equal("3.3.1", FileMarks.RealVersion(copy));
            Assert.True(File.Exists(ini));

            File.Delete(copy);
            Assert.False(s.ReDmRegistered);
            Assert.True(s.IsReDmHere);
            Assert.Equal((false, true), s.RemoveDead());
            Assert.False(s.IsReDmHere);

            s.SetReDm(true, newer);
            s.SetReDm(false, "");
            Assert.False(s.IsReDmHere);
            Assert.False(File.Exists(copy) || File.Exists(ini));

            // somebody else's stays
            using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(root + @"\{D2AC2881-B39B-11D1-8704-00600893B1BD}\InprocServer32")) k.SetValue(null, t.Pe("other.dll"));
            Assert.Throws<UserException>(() => s.SetReDm(true, newer));
            s.RemoveAll();
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(root)!) Assert.Single(k.GetSubKeyNames());
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root, false); }
    }

    [Fact]
    public void ARedirectWithoutItsFileIsTakenBack()
    {
        using var t = new TempDir();
        var root = $@"Software\WiReWrapTest-{Guid.NewGuid():N}";
        var src = t.Pe("dsound.dll", text: "reAL_winmm_bind reAL-version:3.2.2\0");
        var s = new SystemIntegration(new AppPaths(t["data"], t["roaming"]), root);
        try
        {
            s.SetComRedirect(true, src);
            Assert.Equal((false, false), s.RemoveDead());
            File.Delete(t[@"data\registered\com\dsound.dll"]);
            Assert.True(s.IsRedirectedHere);
            Assert.Equal((true, false), s.RemoveDead());
            Assert.Empty(Left());

            // what another program has redirected stays, even if its file is gone
            s.SetComRedirect(true, src);
            var theirs = $@"{root}\{Left()[0]}\InprocServer32";
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(theirs, true)!) k.SetValue(null, @"C:\other\dsound.dll");
            s.RemoveAll();
            Assert.Single(Left());
            Assert.False(s.IsRedirectedHere);
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(root, false); }

        string[] Left()
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(root);
            return k?.GetSubKeyNames() ?? [];
        }
    }
}

public class ComponentTests
{
    [Fact]
    public async Task DownloadsChecksAndLeavesWinmmOut()
    {
        using var t = new TempDir();
        var zip = Fake.Zip("reAL_winmm_bind reAL-version:9.0\0"u8, "reAL-9.0/dsound.dll", "reAL-9.0/winmm.dll", "reAL-9.0/LICENSE", "reAL-9.0/../evil.dll");
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(_ => zip));
        var good = new Release("9.0", "a.zip", "https://github.com/x", Installer.Hash(zip).ToLowerInvariant(), default, "", "");
        await Assert.ThrowsAsync<UserException>(() => store.DownloadAsync(ComponentKind.Real, good with { Sha256 = "00" }));
        Assert.Null(store.InstalledVersion(ComponentKind.Real));
        await store.DownloadAsync(ComponentKind.Real, good);
        Assert.Equal("9.0", store.InstalledVersion(ComponentKind.Real));
        Assert.False(File.Exists(store.RealWinmm));
        Assert.Empty(Directory.GetFiles(t.Path, "evil.dll", SearchOption.AllDirectories));
        await store.EnsureWinmmAsync();
        Assert.True(File.Exists(store.RealWinmm));
    }

    [Fact]
    public void TakesOnlyTheProjectsOwnDownloads()
    {
        var a = new ComponentStore.GhAsset("reAL-1.zip", "https://example.com/reAL-1.zip", null);
        Assert.Throws<UserException>(() => ComponentStore.Pick(ComponentKind.Real, new("1", "", default, "", [a])));
        Assert.Throws<UserException>(() => ComponentStore.Pick(ComponentKind.Real, new("../1", "", default, "", [a with { Url = "https://github.com/PlayNeth/reAL/x.zip" }])));
    }

    [Theory]
    [InlineData("1.25.2", "1.9", 1)]
    [InlineData("3.2.2", "3.2.2", 0)]
    [InlineData("3.2", "3.2.1", -1)]
    [InlineData("r700", "r99", 1)]
    public void ComparesVersionsByNumber(string a, string b, int expected) => Assert.Equal(expected, VersionComparer.Instance.Compare(a, b));

    [Fact]
    public void AReadOnlySettingsFileIsWrittenAndStaysReadOnly()
    {
        using var t = new TempDir();
        t.Pe("game.exe");
        var file = t["reAL.ini"];
        File.WriteAllText(file, "hrtf=off\r\n");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            var options = new OptionFile(ComponentKind.Real, file);
            options.Set(RealOptions.All.First(o => o.Key == "hrtf"), "builtin");
            options.Save();
            Assert.Equal("hrtf=builtin\r\n", File.ReadAllText(file));
            Assert.True(new FileInfo(file).IsReadOnly);
        }
        finally { File.SetAttributes(file, FileAttributes.Normal); }
    }
}
