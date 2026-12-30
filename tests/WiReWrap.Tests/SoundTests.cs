using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class EaxSwitchTests
{
    private static EaxSwitch? Find(TempDir t, string? game = null, string exe = "game") =>
        EaxSwitch.Find(new GameFolders(t.Path, t["roaming"], t["public"]), exe, game is null ? null : new GameInfo { Name = game });

    private static string Write(TempDir t, string name, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(t[name])!);
        File.WriteAllBytes(t[name], data);
        return t[name];
    }

    [Fact]
    public void ChangesOnlyItsLineAndPutsItBack()
    {
        using var t = new TempDir();
        // mixed line ends, a byte outside ASCII, the same key in another section, no line end at the end
        var before = "[Other]\nUseEAX=False\r\n[ALAudio.ALAudioSubsystem]\r\nName=T\u00F6n\nUseEAX=False ;x\r\nUse3DSound=False\r\n\r\n[Z]\r\nUseEAX=False";
        var file = Write(t, "UT2004.ini", System.Text.Encoding.Latin1.GetBytes(before));
        Write(t, "Default.ini", System.Text.Encoding.Latin1.GetBytes(before));
        var s = Find(t, exe: "UT2004")!;
        Assert.Equal((file, false), (s.File, s.IsOn));
        var old = s.Turning(true).Before;
        s.Turn(true);
        Assert.Equal(before.Replace("\nUseEAX=False ;x\r\nUse3DSound=False", "\nUseEAX=True ;x\r\nUse3DSound=True"), File.ReadAllText(file, System.Text.Encoding.Latin1));
        s = Find(t, exe: "UT2004")!;
        Assert.True(s.IsOn);
        Elevation.Edit(t.Path, s.Restoring(old));
        Assert.Equal(before, File.ReadAllText(file, System.Text.Encoding.Latin1));
    }

    [Fact]
    public void KeepsUtf16()
    {
        using var t = new TempDir();
        var file = Write(t, "game.ini", [0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("[Galaxy.GalaxyAudioSubsystem]\r\nUse3dHardware=False\r\n")]);
        Find(t)!.Turn(true);
        Assert.Equal([0xFF, 0xFE, .. System.Text.Encoding.Unicode.GetBytes("[Galaxy.GalaxyAudioSubsystem]\r\nUse3dHardware=True\r\n")], File.ReadAllBytes(file));
    }

    [Theory]
    [InlineData("Doom 3", @"base\DoomConfig.cfg", "seta s_useOpenAL \"0\"\nseta s_useEAXReverb \"0\"\n", "seta s_useOpenAL \"1\"\nseta s_useEAXReverb \"1\"\n")]
    [InlineData("Star Wars: Knights of the Old Republic", "swkotor.ini", "[Sound Options]\r\nEAX=0\r\n", "[Sound Options]\r\nEAX=3\r\n")]
    [InlineData("Battle for Middle Earth 2", @"roaming\My Battle for Middle-earth II Files\Options.ini", "A = 1\r\nUseEAX3 = no\r\nB = 2\r\n", "A = 1\r\nUseEAX3 = yes\r\nB = 2\r\n")]
    [InlineData("S.T.A.L.K.E.R.: Clear Sky", @"public\STALKER-STCS\user.ltx", "snd_cache_size 32\r\nsnd_efx off\r\n", "snd_cache_size 32\r\nsnd_efx on\r\n")]
    public void KnowsTheGame(string game, string name, string off, string on)
    {
        using var t = new TempDir();
        var file = Write(t, name, System.Text.Encoding.Latin1.GetBytes(off));
        Assert.NotNull(GameDatabase.LoadEmbedded().Games.Single(g => g.Name == game));
        var s = Find(t, game)!;
        Assert.False(s.IsOn);
        s.Turn(true);
        Assert.Equal(on, File.ReadAllText(file));
        Assert.True(Find(t, game)!.IsOn);
    }

    [Fact]
    public void LeavesALowerEaxLevelAndOtherGamesAlone()
    {
        using var t = new TempDir();
        var file = Write(t, "swkotor.ini", "[Sound Options]\r\nEAX=2\r\n"u8.ToArray());
        var s = Find(t, "Star Wars: Knights of the Old Republic")!;
        Assert.True(s.IsOn);
        Assert.Empty(s.Turning(true).Edits);
        Assert.Equal("[Sound Options]\r\nEAX=2\r\n", File.ReadAllText(file));
        Assert.Null(Find(t, "Gothic 2"));
        Assert.Null(Find(t));
    }

    [Fact]
    public void TheRulesOfTheListAreAboutGamesOfTheList()
    {
        var games = GameDatabase.LoadEmbedded().Games.Select(g => g.Name).ToHashSet();
        Assert.All(Recommendation.EaxRules, r => Assert.True(r.Places.Length > 0 && r.Settings.Length > 0 && r.Settings[0].Off is not null && (r.Games ?? []).All(games.Contains)));
    }
}

public class SoundLogTests
{
    private const string Loaded = "[       1 0001] reAL 3.2.2 (8830de5) loaded into C:\\g.exe\n";
    private const string Open = "[       2 0002] WASAPI: 48000 Hz, 6 ch, float32, buffer 2400 frames, period 480 frames\n";

    [Theory]
    [InlineData(Loaded, SoundState.NoSound, 0)]
    [InlineData(Loaded + "[ 2 2] device init failed (88890008)\n", SoundState.DeviceFailed, 0)]
    [InlineData(Loaded + Open, SoundState.Plain, 0)]
    [InlineData(Loaded + Open + "[ 3 3] A3D: made for {x}: refused\n", SoundState.Plain, 0)]
    [InlineData(Loaded + Open + "[ 3 3] A3D: made for {x}: A3D 2.0\n", SoundState.A3d, 0)]
    [InlineData(Loaded + Open + "[ 3 3] A3D: made for {x}: A3D 1.x\n", SoundState.A3d, 0)]
    [InlineData(Loaded + Open + "[ 3 3] EAX 3.0 in use: reverb enabled\n[ 4 3] EAX 2.0 in use\n", SoundState.Eax, 3)]
    public void ReadsRealsLog(string log, SoundState state, int eax)
    {
        var c = SoundLog.ParseReal(log, default)!;
        Assert.Equal((state, eax), (c.State, c.Eax));
    }

    /// <summary>A collection of instruments with sounds in these formats: 1 is PCM, 2 is ADPCM.</summary>
    internal static byte[] Dls(params short[] formats)
    {
        static byte[] Chunk(string id, params byte[][] parts)
        {
            var data = parts.SelectMany(p => p).ToArray();
            return [.. Encoding.ASCII.GetBytes(id), .. BitConverter.GetBytes(data.Length), .. data, .. new byte[data.Length & 1]];
        }
        var waves = formats.Select(f => Chunk("LIST", "wave"u8.ToArray(), Chunk("fmt ", BitConverter.GetBytes(f), new byte[15]), Chunk("data", new byte[7]))).ToArray();
        return Chunk("RIFF", "DLS "u8.ToArray(), Chunk("vers", new byte[8]), Chunk("LIST", ["wvpl"u8.ToArray(), .. waves]));
    }

    [Theory]
    [InlineData(new short[] { 1, 1 }, "3.3.1", false)]
    [InlineData(new short[] { 1, 2 }, "3.3.1", true)]
    // (a newer one may have learned it; if not, its log says so)
    [InlineData(new short[] { 1, 2 }, "3.4.0", false)]
    [InlineData(new short[] { 1, 2 }, null, false)]
    public void FindsCompressedInstruments(short[] formats, string? real, bool expected)
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\System\Gothic2.exe");
        Directory.CreateDirectory(t[@"g\_work\Data\Music"]);
        File.WriteAllBytes(t[@"g\_work\Data\Music\a.dls"], Dls(formats));
        Assert.Equal(expected, Gothic.LosesInstruments(exe, real));
    }

    [Fact]
    public void ReadsTheLogWhereTheUserHasPutIt()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        var (one, two) = (t.Pe(@"one\g.exe"), t.Pe(@"two\g.exe"));
        static string Run(string exe) => $"[1 1] reAL 3.3.1 (x) loaded into {exe}\n";
        void Choose(string ini, string log)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ini)!);
            File.WriteAllText(ini, $"[default]\r\nlogfile={log}\r\n");
        }
        // one place for all games: it is the log of the one that ran last
        Choose(paths.RealIni, t["all.log"]);
        File.WriteAllText(t["all.log"], Run(two) + Run(one));
        Assert.Equal((t["all.log"], null), (SoundLog.RealFile(paths, one), SoundLog.RealFile(paths, two)));
        Assert.Equal([1, 0], new[] { one, two }.Select(e => GameLogs.Find(paths, e, t["desktop"]).Count));
        // a game's own
        Choose(t[@"two\reAL.ini"], "mine.log");
        Assert.Null(SoundLog.RealFile(paths, two));
        File.WriteAllText(t[@"two\mine.log"], Run(two));
        Assert.Equal(t[@"two\mine.log"], SoundLog.RealFile(paths, two));
    }

    [Theory]
    [InlineData(0, null, true)]
    [InlineData(1, null, false)]
    [InlineData(0, -1, true)]
    [InlineData(1, -1, false)]
    [InlineData(0, 1, false)]
    public void ARunWithReDmDoesNotShowThatRealIsLoadedAlone(int redm, int? startedAfter, bool expected)
    {
        using var t = new TempDir();
        File.WriteAllText(t["reAL.log"], Loaded + $"[ 1 1]   redm={redm} (set by x)\n");
        Assert.Equal(expected, SoundLog.ShowsRealAlone(t["reAL.log"], startedAfter is { } h ? DateTime.Now.AddHours(h) : null));
    }

    [Fact]
    public void AReportShowsTheLastRun()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        var exe = t.Pe(@"g\game.exe");
        static string Run(int pid) => Loaded + $"[       1 0001]   module: C:\\dsound.dll (pid {pid})\n" + string.Concat(Enumerable.Range(0, 300).Select(i => $"[1 1] run {pid}\n"));
        File.WriteAllText(t[@"g\reAL.log"], Run(7) + Run(8));
        var r = Report.Create(paths, new ComponentStore(paths), "1.0.0", new Report.Game("Test", exe, GameAnalyzer.Analyze(exe, null)));
        Assert.Contains("] run 8", r);
        Assert.DoesNotContain("] run 7", r);
    }

    [Fact]
    public void OnlyTheLastRunCounts()
    {
        static string Copy(int pid) => Loaded + $"[       1 0001]   module: C:\\dsound.dll (pid {pid})\n";
        const string Eax = "[ 3 3] EAX 2.0 in use\n";
        Assert.Equal(SoundState.Plain, SoundLog.ParseReal(Copy(7) + Open + Eax + Copy(8) + Open, default)!.State);
        // (two copies of reAL in one game)
        Assert.Equal(SoundState.Eax, SoundLog.ParseReal(Copy(7) + Copy(8) + Open + Eax + Copy(8), default)!.State);
    }

    [Fact]
    public void TheLastRunCountsInAHugeLogToo()
    {
        using var t = new TempDir();
        static string Copy(int pid) => Loaded + $"[       1 0001]   module: C:\\dsound.dll (pid {pid})\n";
        var filler = string.Concat(Enumerable.Repeat("[ 4 4] a detailed log says much\n", 300_000));
        File.WriteAllText(t["a.log"], Copy(7) + Open + "[ 3 3] EAX 4.0 in use\n" + filler + Copy(8) + "device init failed\n");
        Assert.Equal(SoundState.DeviceFailed, SoundLog.Read(ComponentKind.Real, t["a.log"])!.State);
        File.WriteAllText(t["b.log"], Copy(7) + Open + "[ 3 3] EAX 4.0 in use\n" + filler);
        Assert.Equal(SoundState.Eax, SoundLog.Read(ComponentKind.Real, t["b.log"])!.State);
    }

    [Theory]
    [InlineData("[ALSOFT] (II) Initializing library v1.25.2-x y\n", SoundState.NoSound)]
    [InlineData("[ALSOFT] (II) Initializing library v1.25.2-x y\n[ALSOFT] (II) Post-start: Stereo\n", SoundState.Plain)]
    [InlineData("[ALSOFT] (II) Initializing library v1.25.2-x y\n[ALSOFT] (II) Post-start: Stereo\n[ALSOFT] (II) Reverb commit:\n", SoundState.Eax)]
    public void ReadsOpenAlSoftsLog(string log, SoundState state) => Assert.Equal(state, SoundLog.ParseAlsoft(log, default)!.State);

    [Fact]
    public void AnythingElseIsNoLog()
    {
        Assert.Null(SoundLog.ParseReal("hello", default));
        Assert.Null(SoundLog.ParseAlsoft("", default));
    }
}

public class ProfileTests
{
    [Fact]
    public void ValuesAreOnesTheOptionsKnow()
    {
        foreach (var p in Profile.All)
        {
            Assert.All(p.Real, v => Assert.Contains(RealOptions.All.Single(o => o.Key == v.Key).Choices, c => c.Value == v.Value));
            Assert.All(p.Alsoft, v => Assert.Contains(AlsoftOptions.All.Single(o => o.Section == "general" && o.Key == v.Key).Choices, c => c.Value == v.Value));
        }
    }

    [Fact]
    public void EachIsRecognisedAndOtherSettingsStay()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        Assert.Equal("auto", Profile.Detect(paths)?.Id);
        var buffers = RealOptions.All.Single(o => o.Key == "buffers");
        var f = OptionFile.Global(ComponentKind.Real, paths);
        f.Set(buffers, "8");
        f.Save();
        foreach (var p in Profile.All.Reverse())
        {
            p.Apply(paths);
            Assert.Equal(p, Profile.Detect(paths));
        }
        Assert.Equal("8", OptionFile.Global(ComponentKind.Real, paths).Get(buffers));
        f = OptionFile.Global(ComponentKind.Real, paths);
        f.Set(RealOptions.All.Single(o => o.Key == "speakers"), "quad");
        f.Save();
        Assert.Null(Profile.Detect(paths));
    }
}
