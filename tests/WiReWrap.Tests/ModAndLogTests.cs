using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class ModTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("~ WINXPSP3", true)]
    [InlineData("~ RUNASADMIN HIGHDPIAWARE", true)]
    [InlineData("WIN98", true)]
    [InlineData("~ WIN98ME", false)]
    [InlineData("~ WIN7RTM 640X480", false)]
    public void KnowsWhichCompatibilityModesNeedAdministratorRights(string? layers, bool expected) => Assert.Equal(expected, AdminStart.IsAdmin(layers));

    [Fact]
    public void ALogForAGameThatGetsNoVariables()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        var exe = t.Pe(@"g\game.exe");
        AddResources(exe, "<requestedExecutionLevel level=\"requireAdministrator\"/>");
        Assert.True(AdminStart.AsksItself(exe));
        Assert.False(AdminStart.AsksItself(t.Pe(@"g\other.exe")));
        var damaged = File.ReadAllBytes(t.Pe(@"g\damaged.exe"));
        BitConverter.TryWriteBytes(damaged.AsSpan(0x98 + 96 + 2 * 8), -1);
        File.WriteAllBytes(t[@"g\damaged.exe"], damaged);
        Assert.False(AdminStart.AsksItself(t[@"g\damaged.exe"]));
        // (it wants the highest rights there are, which only Windows is asked about)
        Assert.True(AdminStart.IsRaised(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe")));
        Assert.False(AdminStart.IsRaised(t[@"g\other.exe"]));
        File.WriteAllText(t[@"g\reAL.ini"], "hrtf=on\r\nlog=0\r\n");
        Assert.True(SoundLog.Variables(paths, exe, Engines.Real).ContainsKey("REAL_LOG"));
        SoundLog.TurnRealLogOn(exe);
        Assert.Equal("hrtf=on\r\nlog=1\r\n", File.ReadAllText(t[@"g\reAL.ini"]));
        Assert.True(SoundLog.HasRealLog(paths, exe));
        Assert.Empty(SoundLog.Variables(paths, exe, Engines.Real));
    }

    /// <summary>With a section for them, behind more than is read of other files.</summary>
    internal static void AddResources(string exe, string text)
    {
        var b = File.ReadAllBytes(exe);
        void Put(int at, int value) => BitConverter.TryWriteBytes(b.AsSpan(at), value);
        const int Start = 33 << 20, Address = 0x1000;
        b[0x86] = 1;
        Put(0x98 + 96 + 2 * 8, Address);
        Put(0x98 + 96 + 2 * 8 + 4, text.Length);
        const int Section = 0x98 + 224;
        Put(Section + 8, text.Length);
        Put(Section + 12, Address);
        Put(Section + 16, text.Length);
        Put(Section + 20, Start);
        using var f = File.Create(exe);
        f.Write(b);
        f.Position = Start;
        f.Write(Encoding.ASCII.GetBytes(text));
    }

    private static string Loader(TempDir t, string name)
    {
        var file = t.Pe(name);
        File.AppendAllText(file, "ASI Loader dsoundHooked.dll", new UnicodeEncoding(false, false));
        return file;
    }

    private static WrapperFile Wrapper(TempDir t, string name, Engines engine) => new(name, SourceFile.Of(t.Pe(@"src\" + name, text: engine.ToString())), engine, "1");
    [Fact]
    public void AWrapperGoesBehindAModLoaderAndOutAgain()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        foreach (var n in new[] { "dsound.dll", "D3D8.dll", "dinput8.dll" }) Loader(t, @"g\" + n);
        var (before, loader) = (t.Names("g"), File.ReadAllBytes(t[@"g\dsound.dll"]));
        Assert.Equal("dsound.dll|D3D8.dll|dinput8.dll", Installer.GetState(exe).Loaders);
        Assert.Null(Installer.GetState(exe).ForeignDsound);

        Installer.Apply(new InstallRequest(exe, SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2")), null, null)
        {
            Wrappers = [Wrapper(t, "D3D8.dll", Engines.DgDirect3D8), Wrapper(t, "dinput8.dll", Engines.Xidi), Wrapper(t, "Xidi.32.dll", Engines.Xidi)],
        });
        Assert.Equal(["D3D8.dll", "D3D8Hooked.dll", "dinput8.dll", "dinput8Hooked.dll", "dsound.dll", "dsoundHooked.dll", "game.exe", "WiReWrap.json", "Xidi.32.dll"], t.Names("g"));
        Assert.Equal(loader, File.ReadAllBytes(t[@"g\dsound.dll"]));
        Assert.Equal(Engines.Real | Engines.DgDirect3D8 | Engines.Xidi, Installer.GetState(exe).Engines);

        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(before, t.Names("g"));
    }

    [Fact]
    public void ALoaderThatWasSetAsideComesBackIntoItsPlace()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var real = SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2"));
        var winmm = SourceFile.Of(t.Pe(@"src\winmm.dll", text: "reAL_winmm_bind reAL-version:3.2.2"));
        Loader(t, @"g\dsound.dll");
        // reAL's winmm.dll needs reAL as dsound.dll itself
        Installer.Apply(new InstallRequest(exe, real, winmm, null));
        Assert.Equal(["dsound.dll", "dsound.dll.reAL-backup", "game.exe", "winmm.dll", "WiReWrap.json"], t.Names("g"));
        Installer.Apply(new InstallRequest(exe, real, null, null));
        Assert.Equal(["dsound.dll", "dsoundHooked.dll", "game.exe", "WiReWrap.json"], t.Names("g"));
        Assert.True(ModLoader.Is(t[@"g\dsound.dll"]));
    }

    [Fact]
    public void DxWndTakesTheLoadersPlace()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        Loader(t, @"g\DDraw.dll");
        Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = [Wrapper(t, "DDraw.dll", Engines.DxWnd)] });
        Assert.Equal(["DDraw.dll", "DDraw.dll.WiReWrap-backup", "game.exe", "WiReWrap.json"], t.Names("g"));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void XidiLoadsTheModItReplaces(bool hasSettings)
    {
        using var t = new TempDir();
        var (exe, ini) = (t.Pe(@"g\game.exe"), t[@"g\Xidi.ini"]);
        t.Pe(@"g\dinput8.dll", text: "a mod");
        if (hasSettings) File.WriteAllText(ini, "[Log]\r\nEnabled=yes\r\n");
        var before = t.Names("g");
        Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = [Wrapper(t, "dinput8.dll", Engines.Xidi), Wrapper(t, "dinput.dll", Engines.Xidi)] });
        Assert.Equal("dinput8.dll.WiReWrap-backup", IniFile.Load(ini, true, IniFile.Ansi).Get("Import", "dinput8.dll"));
        Assert.Null(IniFile.Load(ini, true, IniFile.Ansi).Get("Import", "dinput.dll"));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(before, t.Names("g"));
        if (hasSettings) Assert.Null(IniFile.Load(ini, true, IniFile.Ansi).Get("Import", "dinput8.dll"));
    }

    [Fact]
    public void XidiLoadsTheModAlsoWhereSettingsComeWithIt()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        t.Pe(@"g\dinput8.dll", text: "a mod");
        var settings = OptionFile.ForGame(ComponentKind.Xidi, exe, null);
        settings.Set(XidiOptions.All[0], "XInputNative");
        Elevation.Install(new InstallRequest(exe, null, null, null) { Wrappers = [Wrapper(t, "dinput8.dll", Engines.Xidi)] }, [settings]);
        var ini = IniFile.Load(t[@"g\Xidi.ini"], true, IniFile.Ansi);
        Assert.Equal(("dinput8.dll.WiReWrap-backup", "XInputNative"), (ini.Get("Import", "dinput8.dll"), ini.Get(XidiOptions.All[0].Section, XidiOptions.All[0].Key)));
    }
}

public class LogTests
{
    [Fact]
    public void FindsTheLogsOfAGame()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\Game.exe");
        Directory.CreateDirectory(t["desktop"]);
        foreach (var f in new[] { @"g\reAL.log", @"g\dxwnd.log", @"g\dxwnd(2).log", @"g\dinput.log", @"g\engine.log", @"g\INSTALL.LOG", @"g\readme.txt",
                     @"desktop\Xidi.dinput8_Game_12.log", @"desktop\Xidi_Game.exe_7.log", @"desktop\Xidi.dinput8_Other_12.log" }) File.WriteAllText(t[f], "x");
        var logs = GameLogs.Find(new AppPaths(t.Path, t.Path), exe, t["desktop"]);
        string[] Of(ComponentKind? k) => [.. logs.Where(l => l.Source == k).Select(l => Path.GetFileName(l.File)).Order(StringComparer.Ordinal)];
        Assert.Equal(["reAL.log"], Of(ComponentKind.Real));
        Assert.Equal(["dxwnd(2).log", "dxwnd.log"], Of(ComponentKind.DxWnd));
        Assert.Equal(["dinput.log"], Of(ComponentKind.DInputTo8));
        Assert.Equal(["Xidi.dinput8_Game_12.log", "Xidi_Game.exe_7.log"], Of(ComponentKind.Xidi));
        Assert.Equal(["engine.log"], Of(null));
    }

    [Fact]
    public void ShowsTheLogOfReDmWithTheGameThatUsedItLast()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        var (first, last) = (t.Pe(@"a\Gothic.exe"), t.Pe(@"b\Gothic2.exe"));
        Directory.CreateDirectory(paths.LogsDir);
        File.WriteAllText(paths.MusicLog, string.Concat(new[] { first, last }.Select(e => $"[1 1] reAL 3.3.1 (x) loaded into {e}\r\n[1 1] music: one\r\n")));
        File.WriteAllText(t[@"b\reAL.log"], "x");
        Assert.Empty(GameLogs.Find(paths, first, t["desktop"]));
        Assert.Equal(["reAL.log", "reDM.log"], GameLogs.Find(paths, last, t["desktop"]).Select(l => Path.GetFileName(l.File)));
        Assert.Equal([false, true], GameLogs.Find(paths, last, t["desktop"]).Select(l => l.IsMusic));

        SoundLog.StartAfresh(paths, last);
        Assert.Empty(GameLogs.Find(paths, last, t["desktop"]));
    }

    [Fact]
    public void ALogInUseIsNotDeleted()
    {
        using var t = new TempDir();
        File.WriteAllText(t["reAL.log"], "x");
        using (new FileStream(t["reAL.log"], FileMode.Open, FileAccess.Write, FileShare.Read))
            Assert.Throws<UserException>(() => GameLogs.Delete(t["reAL.log"]));
        Assert.True(File.Exists(t["reAL.log"]));
    }

    [Fact]
    public void ReadsEveryEncoding()
    {
        using var t = new TempDir();
        foreach (var e in new[] { Encoding.UTF8, Encoding.Unicode, Encoding.Latin1 })
        {
            File.WriteAllText(t["a.log"], "Töne\r\nzwei", e);
            Assert.Equal(["Töne", "zwei"], GameLogs.Lines(t["a.log"])!);
        }
    }

    [Fact]
    public void TheProgramsOwnLogStaysSmall()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t.Path, t.Path);
        for (var i = 0; i < 60; i++) ErrorLog.Write(paths, new InvalidOperationException(new string('x', 10_000)), "Test " + i);
        var text = File.ReadAllText(ErrorLog.FileOf(paths));
        Assert.InRange(text.Length, 10_000, 220_000);
        Assert.Contains("Test 59", text);
    }

    [Fact]
    public void WhatRepeatsStandsInTheLogOnce()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t.Path, t.Path);
        for (var i = 0; i < 5; i++) ErrorLog.Write(paths, new UserException("the same"), "Again");
        ErrorLog.Write(paths, new UserException("another"), "Again");
        Assert.Equal(["the same", "another"], File.ReadAllLines(ErrorLog.FileOf(paths)).Where(l => l is "the same" or "another"));
    }
}

public class DownloadTests
{
    /// <summary>Sends a little and then nothing more.</summary>
    private sealed class Stalled : HttpMessageHandler
    {
        private sealed class Dry : MemoryStream
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken stop = default)
            {
                await Task.Delay(Timeout.Infinite, stop);
                return 0;
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken stop) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Dry()) });
    }

    private static Release Di(string? hash) => new("1.0", "dinput.dll", "https://github.com/elishacloud/dinputto8/releases/download/v1/dinput.dll", hash, default, "", "");

    [Fact]
    public async Task AStalledDownloadIsGivenUpAndACancelledOneEnds()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t.Path, t.Path);
        await Assert.ThrowsAsync<UserException>(() => new ComponentStore(paths, new Stalled()) { Patience = TimeSpan.FromMilliseconds(100) }.DownloadAsync(ComponentKind.DInputTo8, Di("00")));
        using var stop = new CancellationTokenSource(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ComponentStore(paths, new Stalled()).DownloadAsync(ComponentKind.DInputTo8, Di("00"), stop: stop.Token));
    }

    [Fact]
    public async Task WithoutAChecksumOnlyIfTheUserAgrees()
    {
        using var t = new TempDir();
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(_ => [1, 2, 3]));
        await Assert.ThrowsAsync<UserException>(() => store.DownloadAsync(ComponentKind.DInputTo8, Di(null)));
        Assert.Null(store.InstalledVersion(ComponentKind.DInputTo8));
        await store.DownloadAsync(ComponentKind.DInputTo8, Di(null), unverified: true);
        Assert.Equal("1.0", store.InstalledVersion(ComponentKind.DInputTo8));
    }

    [Fact]
    public async Task OldVersionsGo()
    {
        using var t = new TempDir();
        var store = new ComponentStore(new AppPaths(t.Path, t.Path), new Fake(_ => [1, 2, 3]));
        foreach (var v in new[] { "1.0", "1.10", "1.9" }) await store.DownloadAsync(ComponentKind.DInputTo8, Di(null) with { Version = v }, unverified: true);
        var root = Path.GetDirectoryName(store.Folder(ComponentKind.DInputTo8))!;
        store.RemoveOld();
        Assert.Equal(["1.10"], Directory.GetDirectories(root).Select(Path.GetFileName));
    }
}

public class PlaceTests
{
    [Fact]
    public void AdministratorsRightsAreOnlyForGames()
    {
        using var t = new TempDir();
        var (exe, windows) = (t.Pe(@"g\game.exe"), Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        Directory.CreateDirectory(t["other"]);
        Elevation.CheckPlaces(new ElevatedJob(new InstallRequest(exe, null, null, null)) { Settings = [new(t[@"g\reAL.ini"], [])] });
        Elevation.CheckPlaces(new ElevatedJob(null) { Settings = [new(t[@"g\reAL.ini"], [])] });
        Assert.Throws<UserException>(() => Elevation.CheckPlaces(new ElevatedJob(new InstallRequest(exe, null, null, null)) { Settings = [new(t[@"other\reAL.ini"], [])] }));
        Assert.Throws<UserException>(() => Elevation.CheckPlaces(new ElevatedJob(null) { Settings = [new(t[@"other\reAL.ini"], [])] }));
        Assert.Throws<UserException>(() => Elevation.CheckPlaces(new ElevatedJob(null) { Settings = [new(Path.Combine(windows, "reAL.ini"), [])] }));
        Assert.Throws<UserException>(() => Elevation.CheckPlaces(new ElevatedJob(new InstallRequest(Path.Combine(windows, "SysWOW64", "x.exe"), null, null, null))));
    }

    [Fact]
    public void ASecondStartCallsTheFirst()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t.Path, t.Path);
        // (an update starts the new version at once, so the place has to be free at once, and every time)
        for (var i = 0; i < 300; i++)
        {
            using var called = new ManualResetEventSlim();
            using var first = SingleInstance.TryTake(paths, _ => called.Set());
            Assert.NotNull(first);
            Assert.Null(SingleInstance.TryTake(paths, _ => { }));
            Assert.True(called.Wait(5000));
        }
    }

    [Fact]
    public void ASecondStartHandsOverItsGame()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t.Path, t.Path);
        using var games = new System.Collections.Concurrent.BlockingCollection<string?>();
        using var first = SingleInstance.TryTake(paths, games.Add);
        foreach (var game in new[] { @"C:\Игра\a b.exe", null })
        {
            Assert.Null(SingleInstance.TryTake(paths, _ => { }, game));
            Assert.True(games.TryTake(out var got, 5000));
            Assert.Equal(game, got);
        }
        Assert.False(File.Exists(paths.PlayFile));
    }

    [Fact]
    public void AGameOnTheDesktopLeadsBackToItself()
    {
        using var t = new TempDir();
        string exe = t.Pe("WiReWrap.exe"), game = t.Pe(@"Игра\a b.exe");
        var own = new OwnShortcuts(new AppPaths(t["data"], t["roaming"]), exe);
        Assert.Equal("A  B (WiReWrap)", own.AddToDesktop("A: B", game));
        var link = Assert.Single(Directory.GetFiles(t["data"], "*.lnk", SearchOption.AllDirectories));
        Assert.Equal((game, false), Shortcut.TargetOf(link));
    }

    [Fact]
    public void TheStartMenuFollowsTheProgram()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        string before = t.Pe(@"a\WiReWrap.exe"), now = t.Pe(@"b\WiReWrap.exe");
        new OwnShortcuts(paths, before).AddToStartMenu();
        var own = new OwnShortcuts(paths, now);
        string? Target() => Shortcut.TargetOf(Directory.GetFiles(t["data"], "*.lnk", SearchOption.AllDirectories).Single()).Target;

        own.RepairStartMenu();
        Assert.Equal(before, Target(), ignoreCase: true);
        File.Delete(before);
        own.RepairStartMenu();
        Assert.Equal(now, Target(), ignoreCase: true);

        own.RemoveFromStartMenu();
        Assert.False(own.IsInStartMenu);
        own.RepairStartMenu();
        Assert.False(own.IsInStartMenu);
    }

    [Fact]
    public void AnExchangedLibraryIsNotLoaded()
    {
        using var t = new TempDir();
        var right = File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "version.dll"));
        var file = t[@"native\wirewrap-test.dll"];
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // (of the same length, as a changed one may be)
        File.WriteAllBytes(file, [.. right[..^1], (byte)(right[^1] ^ 1)]);
        var library = NativeParts.Load(file, right);
        try { Assert.Equal(right, File.ReadAllBytes(file)); }
        finally { NativeLibrary.Free(library); }
        Assert.Single(Directory.GetFiles(t["native"]));
    }

    [Fact]
    public void AShortcutLeadsToItsProgram()
    {
        using var t = new TempDir();
        var exe = t.Pe("Töne.exe");
        Link(t["a.lnk"], exe);
        Assert.Equal(exe, Shortcut.TargetOf(t["a.lnk"]).Target, ignoreCase: true);
        Assert.Equal((exe, false), Shortcut.TargetOf(exe));

        // letters that are in no code page of Windows here
        var other = t.Pe(@"Игра\游戏.exe");
        Link(t["Игра.lnk"], other);
        Assert.Equal((other, false), Shortcut.TargetOf(t["Игра.lnk"]));

        // that of a store starts the store
        var game = t.Pe(@"Thief Gold\thief.exe");
        Link(t["store.lnk"], t.Pe("GalaxyClient.exe"), $"/command=runGame /gameId=1 /path=\"{t["Thief Gold"]}\"");
        Assert.Equal((game, true), Shortcut.TargetOf(t["store.lnk"]));

        File.WriteAllText(t["damaged.lnk"], "x");
        Assert.Equal((null, false), Shortcut.TargetOf(t["damaged.lnk"]));
    }

    private static void Link(string file, string target, string arguments = "")
    {
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetArguments(arguments);
        ((IPersistFile)link).Save(file, true);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class ShellLink;

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath();
        void GetIDList();
        void SetIDList();
        void GetDescription();
        void SetDescription();
        void GetWorkingDirectory();
        void SetWorkingDirectory();
        void GetArguments();
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey();
        void SetHotkey();
        void GetShowCmd();
        void SetShowCmd();
        void GetIconLocation();
        void SetIconLocation();
        void SetRelativePath();
        void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }

    [Theory]
    [InlineData("steam://rungameid/211600", true)]
    [InlineData("steam://rungameid/2116", false)]
    [InlineData("https://example.org/211600", false)]
    public void AShortcutOfSteamLeadsToItsGame(string url, bool isFound)
    {
        using var t = new TempDir();
        var exe = t.Pe(@"steamapps\common\Thief Gold\thief.exe");
        File.WriteAllText(t[@"steamapps\appmanifest_211600.acf"], "\"AppState\"\n{\n\"name\"  \"Thief Gold\"\n\"installdir\"  \"Thief Gold\"\n}");
        File.WriteAllText(t["a.url"], $"[InternetShortcut]\r\nURL={url}\r\n");
        Assert.Equal(isFound ? exe : null, Shortcut.TargetOf(t["a.url"], () => [t["steamapps"]]).Target);
    }

    [Fact]
    public void ACommentBehindAValueOfOpenAlSoftIsNoPartOfIt()
    {
        using var t = new TempDir();
        File.WriteAllText(t["alsoft.ini"], "[general]\r\nchannels = stereo # my headset\r\nperiods = 4 # more\r\n");
        var file = new OptionFile(ComponentKind.OpenAlSoft, t["alsoft.ini"]);
        var (channels, periods) = (AlsoftOptions.All.First(o => o.Key == "channels"), AlsoftOptions.All.First(o => o.Key == "periods"));
        Assert.Equal(("stereo", "4"), (file.Get(channels), file.Get(periods)));
        file.Set(channels, "quad");
        file.Set(periods, null);
        Assert.Throws<UserException>(() => file.Set(AlsoftOptions.All.First(o => o.Key == "hrtf-paths"), @"C:\a#b"));
        file.Save();
        Assert.Equal("[general]\r\nchannels=quad # my headset\r\n# more\r\n", File.ReadAllText(t["alsoft.ini"]));
    }

    [Theory]
    [InlineData("[General]\r\nstereo-encoding=hrtf\r\n", "[General]\r\n")]
    [InlineData("stereo-encoding=hrtf\r\n", "")]
    [InlineData("[general]\r\nstereo-encoding = \"hrtf\"\r\n", "[general]\r\n")]
    public void OpenAlSoftsWaysOfWritingAreUnderstood(string text, string without)
    {
        using var t = new TempDir();
        var file = t["alsoft.ini"];
        var stereo = AlsoftOptions.All.First(o => o.Key == "stereo-encoding");
        string? After(string? value)
        {
            File.WriteAllText(file, text);
            var f = new OptionFile(ComponentKind.OpenAlSoft, file);
            Assert.Equal("hrtf", f.Get(stereo));
            f.Set(stereo, value);
            f.Save();
            return File.Exists(file) ? File.ReadAllText(file) : "";
        }
        Assert.DoesNotContain("hrtf", After("uhj"));
        Assert.Equal("uhj", new OptionFile(ComponentKind.OpenAlSoft, file).Get(stereo));
        Assert.Equal(without, After(null));
    }

    [Fact]
    public void AnEmptyValueOfOpenAlSoftMeansTheUsualOne()
    {
        using var t = new TempDir();
        File.WriteAllText(t["alsoft.ini"], "[General]\r\nperiods=4\r\nperiods=\r\n[Decoder]\r\nhq-mode=false\r\n");
        var file = new OptionFile(ComponentKind.OpenAlSoft, t["alsoft.ini"]);
        Assert.Equal("3", file.Get(AlsoftOptions.All.First(o => o.Key == "periods")));
        // (the other sections it knows only as they are written)
        Assert.Null(file.Get(AlsoftOptions.All.First(o => o.Key == "hq-mode")));
    }

    [Fact]
    public void AFileThatCannotBeWrittenWholeIsNotThere()
    {
        using var t = new TempDir();
        void Write() => Installer.WriteWhole(t["a.dll"], s => { s.Write("half"u8); throw new IOException(); });
        Assert.Throws<IOException>(Write);
        Assert.Empty(Directory.GetFiles(t.Path));
        File.WriteAllText(t["a.dll"], "old");
        Assert.Throws<IOException>(Write);
        Assert.Equal("old", File.ReadAllText(t["a.dll"]));
    }
}
