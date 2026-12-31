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
        // (a folder without its drive would be looked for wherever WiReWrap runs)
        Assert.Null(new GameScanner(GameDatabase.LoadEmbedded()).Resolve(new Candidate("Deus Ex", t["Deus Ex"][2..], "Test")));
    }

    [Theory]
    [InlineData("F.E.A.R.", "FEAR.exe", "FEARMP.exe")]
    [InlineData("F.E.A.R.", "FEAR.exe", "FEARXP.exe")]
    [InlineData("Another Title", "game.exe", "gameMP.exe")]
    public void AnAdditionOrThePartForSeveralPlayersComesSecond(string title, string game, string other)
    {
        using var t = new TempDir();
        var both = new[] { t.Pe(@"g\" + game), t.Pe(@"g\" + other, text: new string('x', 300000)) };
        Assert.Equal(both, GameAnalyzer.FindExecutables(t["g"], title));
    }

    [Fact]
    public void NothingIsRecommendedForAVersionWithoutEax()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"SpellForce 2\bin\SpellForce2.exe", text: "dsound.dll");
        var info = GameDatabase.LoadEmbedded().Match("SpellForce 2 - Anniversary Edition");
        var disc = GameAnalyzer.Analyze(exe, info);
        Assert.Equal((Engines.Real, true), (disc.Recommended, Suitability.IsFor(GameFilter.Eax, disc, info, Engines.None)));
        File.WriteAllText(t[@"SpellForce 2\goggame-1.info"], "{}");
        var gog = GameAnalyzer.Analyze(exe, info);
        Assert.Equal((false, true), (gog.Supported, gog.DirectSound));
        Assert.DoesNotContain(new[] { GameFilter.Eax, GameFilter.Sound }, f => Suitability.IsFor(f, gog, info, Engines.None));
        // (other games by GOG keep theirs)
        Assert.Equal(Engines.Real, GameAnalyzer.Analyze(exe, info! with { GogWithoutEax = false }).Recommended);
    }

    [Fact]
    public void WhatAStoreHasInstalledIsFoundUnderItsOwnTitle()
    {
        using var t = new TempDir();
        t.Pe(@"TPH\TPH.exe");
        t.Pe(@"TPH\EOSBootstrapper.exe", text: "dsound.dll");
        t.Pe(@"Dos\DOSBOX\dosbox.exe");
        t.Pe(@"Dos\DOSBOX\GOGDOSConfig.exe", text: "dsound.dll");
        FoundGame? Find(string title, string folder, string source) => new GameScanner(GameDatabase.LoadEmbedded()).Resolve(new Candidate(title, t[folder], source));
        var g = Find("Two Point Hospital", "TPH", "Steam")!;
        Assert.Equal(("Two Point Hospital", t[@"TPH\TPH.exe"], null), (g.Title, g.Exe, g.Info));
        Assert.Equal("TPH", Find("", "TPH", "Steam")?.Title);
        Assert.Null(Find("Two Point Hospital", "TPH", GameScanner.InstalledPrograms));
        Assert.Null(Find("Two Point Hospital", "TPH", GameScanner.OwnFolder));
        // (nothing here has an effect in a game for DOS)
        Assert.Null(Find("Wizardry 6", "Dos", "GOG"));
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
    public void AGameThatAsksItsStarterIsStartedByIt()
    {
        using var t = new TempDir();
        static string Wide(string s) => string.Concat(s.Select(c => c + "\0"));
        const string Pipe = @"\\.\pipe\%08x";
        var game = t.Pe(@"game\UAWEA.exe", text: Wide(Pipe) + new string(' ', 500));
        Assert.Null(FileMarks.StarterOf(game));
        t.Pe(@"game\Another.exe", text: Wide("UAWEA.exe"));
        t.Pe(@"game\testapp.exe", text: Wide(Pipe + "LaunchUAW.exe UAWEA.exe"));
        var starter = t.Pe(@"game\LaunchUAW.exe", text: Wide(Pipe + "LaunchUAW.exe UAWEA.exe"));
        Assert.Equal((starter, null), (FileMarks.StarterOf(game), FileMarks.StarterOf(starter)));
    }

    [Theory]
    [InlineData("1026", "Steam"), InlineData("4", null), InlineData("6", null), InlineData("", null)]
    public void SteamSaysWhetherAGameIsComplete(string flags, string? store)
    {
        using var t = new TempDir();
        var exe = t.Pe(@"steamapps\common\Thief Gold\bin\thief.exe");
        File.WriteAllText(t[@"steamapps\appmanifest_1.acf"], $"\"AppState\"\n{{\n\"StateFlags\"  \"{flags}\"\n\"installdir\"  \"thief gold\"\n}}");
        File.WriteAllText(t[@"steamapps\appmanifest_2.acf"], "\"AppState\"\n{\n\"StateFlags\"  \"2\"\n\"installdir\"  \"Another\"\n}");
        Assert.Equal(store, GameScanner.InstallingStore(exe));
    }

    [Fact]
    public void APackedGameOfSteamIsStartedBySteam()
    {
        using var t = new TempDir();
        string packed = t.Pe(@"steamapps\common\Squad\System\squad.exe"), other = t.Pe(@"steamapps\common\Squad\System\other.exe"), elsewhere = t.Pe(@"Squad\squad.exe");
        File.WriteAllText(t[@"steamapps\appmanifest_6000.acf"], "\"AppState\"\n{\n\"StateFlags\"  \"4\"\n\"installdir\"  \"squad\"\n}");
        foreach (var exe in new[] { packed, elsewhere }) File.WriteAllBytes(exe, TempDir.PeThatAsksFor("KERNEL32.dll"));
        File.WriteAllBytes(other, TempDir.PeThatAsksFor("kernel32.dll", "user32.dll"));
        Assert.Equal(["kernel32.dll", "user32.dll"], PeFile.Read(other).Imports.Order());
        Assert.Equal("steam://rungameid/6000", GameScanner.SteamStart(packed));
        Assert.Null(GameScanner.SteamStart(other));
        Assert.Null(GameScanner.SteamStart(elsewhere));
    }

    [Theory, InlineData("Prey"), InlineData("STAR WARS™ Battlefront™"), InlineData("STAR WARS™ Battlefront™ II")]
    public void ALaterGameOfTheSameNameIsAnotherOne(string title)
    {
        using var t = new TempDir();
        var games = new GameScanner(GameDatabase.LoadEmbedded());
        t.Pe(@"new\game.exe", x64: true);
        var old = t.Pe(@"old\game.exe");
        // (a store has it all the same, only not as the game of the lists)
        Assert.Equal((title, null), games.Resolve(new Candidate(title, t["new"], "Steam")) is { } later ? (later.Title, later.Info) : default);
        Assert.Null(games.FromExe(t[@"new\game.exe"], title).Info);
        Assert.Equal(old, games.Resolve(new Candidate(title, t["old"], "Steam"))?.Exe);
        Assert.NotNull(games.FromExe(old, title).Info);
    }

    [Fact]
    public void AHugeProgramDoesNotEndTheSearch()
    {
        using var t = new TempDir();
        var huge = t.Pe(@"Doom 3\mod-setup.exe");
        // (sparse: it takes no room on the drive)
        using (var mark = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("fsutil", ["sparse", "setflag", huge]) { CreateNoWindow = true })!) mark.WaitForExit();
        using (var s = new FileStream(huge, FileMode.Open)) s.SetLength((2L << 30) + 1);
        var game = t.Pe(@"Doom 3\doom3.exe");
        Assert.Equal(Bits.Unknown, PeFile.Read(huge).Bits);
        Assert.False(PeFile.HasInResources(huge, "x"u8));
        Assert.Equal([game], new GameScanner(GameDatabase.LoadEmbedded()).Resolve(new Candidate("Doom 3", t["Doom 3"], "Steam"))?.Executables);
    }

    [Fact]
    public void WhatRunsElsewhereOnADriveIsNotTheGame()
    {
        Assert.True(StartWatch.RunsFrom(AppContext.BaseDirectory) || StartWatch.RunsFrom(Path.GetDirectoryName(Environment.ProcessPath)!));
        Assert.False(StartWatch.RunsFrom(Path.GetPathRoot(Environment.SystemDirectory)!));
    }

    [Fact]
    public void ASpareCopyBelowTheGameIsNotTakenForIt()
    {
        using var t = new TempDir();
        var game = t.Pe(@"Quest\System\quest.exe");
        // (larger than the game, as the larger one is mostly the game)
        var spare = t[@"Quest\System\Spare\quest.exe"];
        Directory.CreateDirectory(Path.GetDirectoryName(spare)!);
        const string needed = "engine.dll";
        File.WriteAllBytes(spare, [.. TempDir.PeThatAsksFor("dsound.dll", needed), .. new byte[1 << 20]]);
        // (a wrapper is no part of the game)
        t.Pe(@"Quest\System\dsound.dll");
        Assert.Equal(spare, GameAnalyzer.FindExecutables(t["Quest"], "Quest")[0]);
        t.Pe($@"Quest\System\{needed}");
        Assert.Equal([game, spare], GameAnalyzer.FindExecutables(t["Quest"], "Quest"));
        t.Pe($@"Quest\System\Spare\{needed}");
        Assert.Equal(spare, GameAnalyzer.FindExecutables(t["Quest"], "Quest")[0]);
    }

    [Fact]
    public void RepublicCommandoKeepsItsSettingsInAFolderBeside()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"GameData\System\SWRepublicCommando.exe");
        string usual = t[@"GameData\System\System.ini"], own = t[@"GameData\Save\System.ini"];
        Directory.CreateDirectory(Path.GetDirectoryName(own)!);
        File.WriteAllText(usual, "[ALAudio.ALAudioSubsystem]\r\nUseEAX=True\r\nUse3DSound=True\r\nUseDefaultDriver=True\r\n");
        // (what is as usual stands there as a comment)
        File.WriteAllText(own, "[URL]\r\n;  Port=1\r\n[ALAudio.ALAudioSubsystem]\r\nUseEAX=False\r\nUse3DSound=False\r\n;  UseDefaultDriver=True\r\n");
        var info = GameDatabase.LoadEmbedded().Match("Star Wars Republic Commando")!;
        var eax = EaxSwitch.Find(exe, info)!;
        Assert.Equal((own, false), (eax.File, eax.IsOn));
        var recommended = Recommendation.For(info.Name, info)!;
        // (its menus move the mouse faster the more frames there are)
        Assert.Equal((DgVoodooOptions.FrameLimit, "60"), (recommended.Settings.Single().Option, recommended.Settings[0].Value));
        Assert.Equal(DgVoodooOptions.FrameLimit, Wrappers.FrameLimitOf(recommended.EnginesFor(GameAnalyzer.Analyze(exe, info), Engines.None))?.Option);
        var fixes = recommended.Fixes;
        foreach (var edit in fixes.Select(f => f.Look(exe, Bits.X86)).Select(l => l.Edit!).Concat(eax.Turning(true).Edits)) edit.Write();
        Assert.All(fixes, f => Assert.Equal(FixState.Same, f.Look(exe, Bits.X86).State));
        Assert.Equal("[URL]\r\n;  Port=1\r\n[ALAudio.ALAudioSubsystem]\r\nUseDefaultDriver=False\r\nUseEAX=True\r\nUse3DSound=True\r\n;  UseDefaultDriver=True\r\n", File.ReadAllText(own));
        Assert.True(EaxSwitch.Find(exe, info)!.IsOn);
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
    public void LeadsDirectSoundOverComToTheDllBesideTheGame()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var date = new DateTime(2004, 5, 25, 12, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(exe, date);
        var src = t.Pe("dsound.dll", text: Real + "DllGetClassObject\0");
        Installer.Apply(Request(exe, ds: src));
        Assert.False(File.Exists(exe + ".manifest"));     // nothing here asks over COM
        Installer.Apply(Request(exe));

        File.WriteAllBytes(t[@"g\eax.dll"], [1, 2, .. new Guid("3901CC3F-84B5-4FA4-BA35-AA8172B8A09B").ToByteArray()]);
        for (var i = 0; i < 2; i++)
        {
            Installer.Apply(Request(exe, ds: src));
            Assert.Contains("{3901cc3f-84b5-4fa4-ba35-aa8172b8a09b}", File.ReadAllText(exe + ".manifest"));
            // (without another date, Windows would go on as if the file were not there)
            Assert.NotEqual(date, File.GetLastWriteTimeUtc(exe));
            Assert.Equal((Engines.Real, Engines.None), (Installer.GetState(exe).Engines, Installer.GetState(exe).Lost));
        }
        Installer.Apply(Request(exe));
        Assert.Equal(["eax.dll", "game.exe"], t.Names("g"));
        Assert.Equal(date, File.GetLastWriteTimeUtc(exe));

        File.WriteAllText(exe + ".manifest", "own");
        Installer.Apply(Request(exe, ds: src));
        Installer.Apply(Request(exe));
        Assert.Equal("own", File.ReadAllText(exe + ".manifest"));
        File.Delete(exe + ".manifest");

        File.AppendAllText(exe, "");
        Installer.Apply(Request(exe, ds: t.Pe("old.dll", text: Real)));     // a DLL that does not answer to COM
        Assert.False(File.Exists(exe + ".manifest"));
    }

    [Fact]
    public void TheDateOfTheProgramIsThatOfItsOwn()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var (first, updated) = (new DateTime(2004, 5, 25, 12, 0, 0, DateTimeKind.Utc), new DateTime(2020, 1, 2, 3, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(exe, first);
        File.SetAttributes(exe, FileAttributes.ReadOnly);
        File.WriteAllBytes(t[@"g\eax.dll"], [1, 2, .. new Guid("3901CC3F-84B5-4FA4-BA35-AA8172B8A09B").ToByteArray()]);
        var src = t.Pe("dsound.dll", text: Real + "DllGetClassObject\0");
        void SetUp(Engines marks = 0) => Installer.Apply(Request(exe, ds: src) with { Marks = marks });

        SetUp();
        Assert.True(File.GetAttributes(exe).HasFlag(FileAttributes.ReadOnly));
        SetUp(Engines.LargeAddress);
        File.Delete(exe + ".manifest");
        SetUp(Engines.LargeAddress);
        // (what fails leaves the date as it is: with the old one, Windows would not look for the manifest)
        var given = File.GetLastWriteTimeUtc(exe);
        Assert.NotEqual(first, given);
        File.WriteAllText(t[@"g\reAL.ini"], "x");
        using (new FileStream(t[@"g\reAL.ini"], FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<Exception>(() => Rollback.Guard(Installer.Touched(Request(exe)), [], () => { Installer.ApplySteps(Request(exe)); File.Delete(t[@"g\reAL.ini"]); }));
        Assert.Equal(given, File.GetLastWriteTimeUtc(exe));
        Assert.True(File.Exists(exe + ".manifest"));
        Installer.Apply(Request(exe));
        Assert.Equal(first, File.GetLastWriteTimeUtc(exe));

        // (an update of the game while it is set up)
        SetUp();
        File.SetAttributes(exe, FileAttributes.Normal);
        File.AppendAllText(exe, "newer");
        File.SetLastWriteTimeUtc(exe, updated);
        Installer.Apply(Request(exe));
        Assert.Equal(updated, File.GetLastWriteTimeUtc(exe));
    }

    [Fact]
    public void KnowsTheMarksOfALargeProgram()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        using (var s = File.OpenWrite(exe)) s.SetLength(33 << 20);
        Installer.Apply(Request(exe) with { Marks = Engines.LargeAddress });
        Assert.Equal((Engines.LargeAddress, Engines.None), (Installer.GetState(exe).Engines, Installer.GetState(exe).Lost));
        using (var s = File.OpenWrite(exe)) s.SetLength(34 << 20);
        Assert.Equal(Engines.LargeAddress, Installer.GetState(exe).Lost);
    }

    [Fact]
    public void ADefOpenAlThatIsGoneCanBeSetUpAgain()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var al = t.Pe("soft_oal.dll", text: "OpenAL Soft ALSOFT 1.25.0\0");
        File.WriteAllText(t[@"g\DefOpenAL32.dll"], "def");
        Installer.Apply(Request(exe, al: al));
        foreach (var f in new[] { "", ".WiReWrap-backup" }) File.Delete(t[@"g\DefOpenAL32.dll" + f]);
        Assert.Equal(Engines.OpenAlSoft, Installer.GetState(exe).Lost);
        Installer.Apply(Request(exe, al: al));
        Assert.Equal(Engines.None, Installer.GetState(exe).Lost);
        File.Delete(t[@"g\DefOpenAL32.dll"]);
        Installer.Apply(Request(exe));
        Assert.Equal(["game.exe"], t.Names("g"));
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
    public async Task UnpacksDxWndInAFolderWithAnyName()
    {
        using var t = new TempDir();
        // (Windows' tar reads this as well as RAR)
        var package = Fake.Zip("x"u8, "dxwnd.dll", "proxy/ddraw.dll", "proxy/d3d8.dll", "proxy/d3d9.dll", "proxy/opengl32.dll", "gpl-3.0.txt");
        var store = new ComponentStore(new AppPaths(t["Łukasz Иван"], t.Path), new Fake(_ => package));
        await store.DownloadAsync(ComponentKind.DxWnd, new Release("9.0", "v9_build.rar", "https://sourceforge.net/x", null, default, "", ""), unverified: true);
        Assert.Equal("9.0", store.InstalledVersion(ComponentKind.DxWnd));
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
    [InlineData("1.0.0-beta.1", "1.0.0", -1)]
    [InlineData("1.0.0-beta.10", "v1.0.0-beta.2", 1)]
    [InlineData("1.0.1-beta.1", "1.0.0", 1)]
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
