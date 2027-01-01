using System.Runtime.InteropServices;
using System.Text;
using WiReWrap.Core;
using WiReWrap.ViewModels;
using Xunit;

namespace WiReWrap.Tests;

public class SuitabilityTests
{
    [Fact]
    public void GamesAreSortedByWhatWrappersCanDoForThem()
    {
        var listed = new GameInfo { Name = "x" };
        string For(GameAnalysis a, GameInfo? info = null, Engines advised = Engines.None) =>
            string.Join(" ", new[] { GameFilter.Eax, GameFilter.Sound, GameFilter.Graphics, GameFilter.Other }.Where(f => Suitability.IsFor(f, a, info, advised)));
        GameAnalysis old = new(Bits.X86, true, false, Engines.Real, ""), modern = new(Bits.X64, true, false, Engines.None, "") { Newer = NewDirect3D.Direct3D11 };
        Assert.Equal("Eax Sound Graphics Other", For(old with { Graphics = Engines.DgDirectDraw, Input = InputApis.DirectInput }, listed));
        Assert.Equal("Sound", For(old with { Graphics = Engines.DgDirect3D9, Input = InputApis.DirectInput8 }));
        // the interface is only supposed: that counts for a game of the lists
        Assert.Equal("", For(old with { DirectSound = false }));
        Assert.Equal("Eax Sound", For(old with { DirectSound = false }, listed));
        // OpenGL and newer Direct3D use the old names in passing
        Assert.Equal("Sound", For(old with { Graphics = Engines.DgDirectDraw, OpenGl = true }));
        Assert.Equal("Sound Graphics", For(old with { OpenGl = true }, advised: Engines.DgDirectDraw));
        Assert.Equal("Other", For(modern with { Graphics = Engines.DgDirectDraw }));
        Assert.Equal("Other", For(modern with { Bits = Bits.X86, Newer = 0, Live = true }));
        Assert.Equal("", For(old with { Recommended = Engines.None, Emulator = "DOSBox", Graphics = Engines.DgDirectDraw, Input = InputApis.DirectInput }));
    }

    [Fact]
    public void TheWrappersThatSuitAreNamed()
    {
        GameAnalysis old = new(Bits.X86, true, false, Engines.Real, ""), modern = new(Bits.X64, true, false, Engines.None, "") { Newer = NewDirect3D.Direct3D11, Live = true };
        Engines Other(GameAnalysis a) => Suitability.Fitting(GameFilter.Other, a, Engines.None);
        Assert.Equal((Engines.DInputTo8 | Engines.Xidi, Engines.Xidi), (Other(old with { Input = InputApis.DirectInput }), Other(old with { Input = InputApis.WinMm })));
        Assert.Equal((Engines.SpecialK, Engines.SpecialK | Engines.XLiveLessNess), (Other(modern), Other(modern with { Bits = Bits.X86 })));
        Assert.Equal(Engines.DgDirectDraw | Engines.DDrawCompat, Suitability.Fitting(GameFilter.Graphics, old with { Graphics = Engines.DgDirectDraw }, Engines.None));
    }

    internal static readonly Computer Modern = new()
    {
        Cards = [new("A card", "1.0", 8L << 30, new(1, 4, 300), new(1, 4, 300))], Direct3D = new(12, 1),
        Screens = [new("A screen", 1920, 1080, 60, true, true)], KnowsSound = true, Sound = new("Speakers", 8, 48000, false), Controllers = 1,
    };

    private static GameAnalysis Game(Engines graphics, Bits bits = Bits.X86, NewDirect3D newer = 0, bool openGl = false) =>
        new(bits, true, false, Engines.Real, "") { Graphics = graphics, Newer = newer, OpenGl = openGl };

    private static bool? IsCertain(Engines part, GameAnalysis a, Computer? pc = null, params string[] antiCheat) => Suitability.Of(part, a, pc, antiCheat)?.IsCertain;

    [Fact]
    public void WhatIsNotKnownStopsNothing()
    {
        foreach (var part in new[] { Engines.Real, Engines.Dsoal, Engines.OpenAlSoft, Engines.DgVoodoo, Engines.DgGlide, Engines.DxWnd, Engines.DxWrapper, Engines.Dxvk, Engines.SpecialK, Engines.D3drm, Engines.DInputTo8, Engines.Xidi, Engines.LargeAddress, Engines.OneCore })
        {
            var unknown = new GameAnalysis(Bits.X86, false, false, Engines.Real, "");
            Assert.Null(Suitability.Of(part, unknown, null, []));
            Assert.Null(Suitability.Of(part, unknown, new Computer(), []));
        }
    }

    [Fact]
    public void AGameWithEarlyEaxNeedsNeitherOpenAlNorA3dInSurround()
    {
        var unreal = new GameAnalysis(Bits.X86, false, false, Engines.Real, "");
        var info = new GameInfo { Name = "Unreal", Eax = [1] };
        Computer Pc(int channels, bool headphones = false) => new() { Sound = new("x", channels, 48000, headphones) };
        bool Is(Engines part, GameInfo? i, Computer? pc, GameAnalysis? a = null) => Suitability.Of(part, a ?? unreal, pc, [], i) is null;
        Assert.False(Is(Engines.OpenAlSoft, info, null));
        Assert.True(Is(Engines.OpenAlSoft, info, null, unreal with { OpenAl = true }));
        Assert.True(Is(Engines.OpenAlSoft, new() { Name = "x", Eax = [5] }, null));
        Assert.False(Is(Engines.RealWinmm, info, Pc(6)));
        Assert.True(Is(Engines.RealWinmm, info, Pc(2)));
        Assert.True(Is(Engines.RealWinmm, info, Pc(8, headphones: true)));
        Assert.True(Is(Engines.RealWinmm, null, Pc(6)));
        Assert.True(Is(Engines.RealWinmm, info, Pc(6), unreal with { Recommended = Engines.Real | Engines.RealWinmm }));
    }

    [Fact]
    public void TheComputerHasToBeAbleToDoIt()
    {
        var a = Game(Engines.DgDirect3D9);
        Assert.Null(IsCertain(Engines.Dxvk, a, Modern));
        Assert.True(IsCertain(Engines.Dxvk, a, Modern with { Cards = [new("Old", "1", 0, new(1, 4), new(1, 3, 200))] }));
        Assert.Null(IsCertain(Engines.Dxvk, a with { Bits = Bits.X64 }, Modern with { Cards = [new("Old", "1", 0, new(1, 4), null)] }));
        Assert.True(IsCertain(Engines.Dxvk, a, Modern with { Cards = [new("Old", "1", 0, new(1, 4), null)] }));
        foreach (var part in new[] { Engines.DgVoodoo, Engines.DgDirect3D9, Engines.SpecialK })
            Assert.True(IsCertain(part, a, Modern with { Direct3D = new(9, 3) }));
    }

    [Fact]
    public void TheGameHasToUseIt()
    {
        var old = Game(Engines.DgDirectDraw);
        Assert.False(IsCertain(Engines.Dxvk, old));
        Assert.False(IsCertain(Engines.DgGlide, old));
        Assert.Null(IsCertain(Engines.DgVoodoo, old));
        var modern = Game(0, newer: NewDirect3D.Direct3D11);
        foreach (var part in new[] { Engines.DgVoodoo, Engines.DxWnd, Engines.DxWrapper, Engines.D3drm, Engines.OneCore }) Assert.False(IsCertain(part, modern));
        Assert.Null(IsCertain(Engines.SpecialK, modern));
        Assert.True(IsCertain(Engines.SpecialK, Game(0, openGl: true)));
        Assert.True(IsCertain(Engines.Real, Game(0, Bits.X64)));
        Assert.True(IsCertain(Engines.LargeAddress, Game(0, Bits.X64)));
        Assert.True(IsCertain(Engines.DxWnd, Game(0, Bits.X64)));
        Assert.False(IsCertain(Engines.OpenAlSoft, old));
        Assert.True(IsCertain(Engines.Real, Game(0, Bits.Unknown)));
    }

    [Fact]
    public void ProtectionAndEmulatorsAreReasons()
    {
        var a = Game(Engines.DgDirect3D9);
        Assert.False(IsCertain(Engines.LargeAddress, a, null, "PunkBuster"));
        Assert.Null(IsCertain(Engines.DgVoodoo, a, null, "PunkBuster"));
        Assert.False(IsCertain(Engines.LargeAddress, a with { Protection = "SecuROM" }));
        Assert.False(IsCertain(Engines.Real, a with { Emulator = "DOSBox" }));
    }

    [Fact]
    public void AnEmulatorAndACopyProtectionAreRecognised()
    {
        using var t = new TempDir();
        var emulator = GameAnalyzer.Analyze(t.Pe(@"DOSBOX\dosbox.exe"), null);
        Assert.Equal(("DOSBox", Engines.None), (emulator.Emulator, emulator.Recommended));
        foreach (var (section, name) in new[] { ("stxt371", "SafeDisc"), (".cms_t", "SecuROM"), (".sforce3", "StarForce"), (".text", null) })
        {
            var b = TempDir.PeThatAsksFor("ddraw.dll");
            b.AsSpan(0x98 + 224, 8).Clear();
            Encoding.ASCII.GetBytes(section).CopyTo(b, 0x98 + 224);
            File.WriteAllBytes(t["game.exe"], b);
            Assert.Equal(name, PeFile.Read(t["game.exe"]).Protection);
        }
        File.WriteAllText(t["x3.xem"], "");
        Assert.Equal(["XIGNCODE3"], AntiCheat.Find(t["game.exe"], t.Path));
    }

    [Fact]
    public void SettingsFollowTheScreenAndTheSpeakers()
    {
        var hdr = SpecialKOptions.Hdr;
        string? Hdr(params Screen[] s) => Suitability.Of(hdr, Modern with { Screens = s });
        Screen plain = new("", 1, 1, 60, false, false), off = plain with { CanHdr = true }, on = off with { HdrOn = true };
        Assert.Null(Hdr(plain, on));
        Assert.Null(Hdr());
        Assert.NotNull(Hdr(plain));
        Assert.NotEqual(Hdr(plain), Hdr(plain, off));

        var stereo = Modern with { Sound = new("Speakers", 2, 48000, false) };
        foreach (var (kind, key) in new[] { (ComponentKind.Real, "speakers"), (ComponentKind.OpenAlSoft, "channels") })
        {
            var o = OptionFile.OptionsOf(kind).Single(o => o.Key == key);
            Assert.All(o.Choices, c => Assert.True(Suitability.IsPossible(kind, o, c.Value, Modern) || c.Value == "surround714", c.Value));
            Assert.All(o.Choices, c => Assert.True(Suitability.IsPossible(kind, o, c.Value, null)));
            Assert.Equal(new[] { "quad", "5.1", "7.1", "surround51", "surround61", "surround71", "surround714", "3d71" }.Intersect(o.Choices.Select(c => c.Value)).Order(),
                o.Choices.Select(c => c.Value).Where(v => !Suitability.IsPossible(kind, o, v, stereo)).Order());
            Assert.NotNull(Suitability.WhyFewer(kind, o, stereo));
        }
    }

    /// <summary>The keys of what does nothing with these values.</summary>
    private static string[] Idle(ComponentKind kind, Engines parts, Computer? pc, params (string Key, string Value)[] set)
    {
        var r = new Relevance(kind, o => set.FirstOrDefault(s => s.Key == (o.Bit == 0 ? o.Key : $"{o.Key}:{o.Bit:x}")).Value ?? o.Default, pc, parts);
        return [.. OptionFile.OptionsOf(kind).Where(o => r.WhyIdle(o) is not null).Select(o => o.Key)];
    }

    [Fact]
    public void WhatDoesNothingWithTheChosenSpeakersIsLeftOut()
    {
        string[] forHeadphones = ["stereo-mode", "stereo-encoding", "hrtf-mode", "default-hrtf", "hrtf-paths", "cf_level"], forSurround = ["hq-mode", "front-stablizer", "surround51"];
        var six = Idle(ComponentKind.OpenAlSoft, 0, null, ("channels", "surround51"));
        Assert.Empty(forHeadphones.Except(six));
        Assert.Empty(forSurround.Intersect(six));
        Assert.Contains("surround71", six);
        // ("Automatic" is what Windows has set up, and nothing is left out while that is not known)
        Assert.Equal(six, Idle(ComponentKind.OpenAlSoft, 0, Modern with { Sound = new("Speakers", 6, 48000, false) }));
        var two = Idle(ComponentKind.OpenAlSoft, 0, Modern with { Sound = new("Speakers", 2, 48000, false) });
        Assert.Empty(forHeadphones.Intersect(two));
        Assert.Empty(forSurround.Except(two));
        Assert.Empty(forHeadphones.Concat(forSurround).Intersect(Idle(ComponentKind.OpenAlSoft, 0, null)));
        Assert.Contains("hrtf-mode", Idle(ComponentKind.OpenAlSoft, 0, null, ("channels", "stereo"), ("stereo-encoding", "basic")));

        Assert.Contains("hrtf", Idle(ComponentKind.Real, 0, null, ("speakers", "5.1")));
        Assert.DoesNotContain("hrtf", Idle(ComponentKind.Real, 0, null, ("speakers", "headphones")));
        // (the file for the speakers says how far away they are)
        Assert.DoesNotContain("speaker-dist", Idle(ComponentKind.OpenAlSoft, 0, null, ("channels", "surround51"), ("nfc", "true")));
        Assert.Contains("speaker-dist", Idle(ComponentKind.OpenAlSoft, 0, null, ("channels", "surround51"), ("nfc", "true"), ("surround51", "my.ambdec")));
    }

    [Fact]
    public void WhatNeedsAnotherSettingIsLeftOutWithoutIt()
    {
        Assert.Contains("logeax", Idle(ComponentKind.Real, 0, null));
        Assert.DoesNotContain("logeax", Idle(ComponentKind.Real, 0, null, ("log", "1")));
        Assert.Contains("FullScreenMode", Idle(ComponentKind.DgVoodoo, Engines.DgDirect3D8, null));
        Assert.DoesNotContain("FullScreenMode", Idle(ComponentKind.DgVoodoo, Engines.DgDirect3D8, null, ("AppControlledScreenMode", "false")));
        Assert.DoesNotContain("FullScreenMode", Idle(ComponentKind.DgVoodoo, Engines.DgGlide, null));
        Assert.Contains("3DfxWatermark", Idle(ComponentKind.DgVoodoo, Engines.DgDirect3D8, null));
        Assert.DoesNotContain("sizx0", Idle(ComponentKind.DxWnd, 0, null));
        Assert.Contains("sizx0", Idle(ComponentKind.DxWnd, 0, null, ("coord0", "3")));
        Assert.DoesNotContain("sizx0", Idle(ComponentKind.DxWnd, 0, null, ("coord0", "3"), ("flagg0:10", "true")));
        Assert.Contains("DdrawRemoveScanlines", Idle(ComponentKind.DxWrapper, Engines.DxDirect3D8, null));
        Assert.DoesNotContain("LimitPerFrameFPS", Idle(ComponentKind.DxWrapper, Engines.DxDirect3D8, null));
        // (every setting named there exists)
        foreach (var kind in OptionFile.Kinds)
            Assert.True(Idle(kind, Wrappers.EnginesOf(kind), Modern).Length < OptionFile.OptionsOf(kind).Count);
    }

    [Fact]
    public void ThisComputerCanBeRead()
    {
        // (a computer that builds has neither screen nor sound for certain)
        var pc = Computer.Read();
        Assert.StartsWith("Windows", pc.Windows);
        Assert.True(pc is { Threads: > 0, Memory: > 0 });
        Assert.Equal(pc.Processor, Computer.Read(pc).Processor);
    }

    [Fact]
    public void SurroundInADigitalLineCountsAsWhatProgramsCanPlay()
    {
        // (as Windows gives them for DTS Interactive: the line has two channels, the programs have six)
        var line = Convert.FromHexString("FEFF020080BB000000EE02000400100016001000030000000800000000001000800000AA00389B71");
        var mix = Convert.FromHexString("FEFF060080BB00000094110018002000160020000F0600000300000000001000800000AA00389B71");
        var dts = Computer.Describe("S/PDIF", false, line, mix);
        Assert.Equal((6, 48000, "DTS"), (dts.Channels, dts.Rate, dts.Encoding));
        Assert.Equal([true, true, true, true, false], Profile.All.Select(p => Suitability.Of(p, Modern with { Sound = dts }) is null));
        Assert.Equal(2, Computer.Describe("S/PDIF", false, line, []).Channels);
        Assert.Equal((6, null), (Computer.Describe("", false, mix, mix).Channels, Computer.Describe("", false, mix, mix).Encoding));
        Assert.Equal(0, Computer.Describe("", false, [], []).Channels);
        Assert.Empty(Computer.Copy(0, 40));
    }

    [Fact]
    public void TheVersionOfVulkanStandsInItsDescription()
    {
        using var t = new TempDir();
        File.WriteAllText(t["a.json"], """{ "file_format_version": "1.0.1", "ICD": { "library_path": "a.dll", "api_version": "1.4.303" } }""");
        File.WriteAllText(t["b.json"], "[]");
        Assert.Equal(new Version(1, 4, 303), Computer.VulkanIn(t["a.json"]));
        Assert.Null(Computer.VulkanIn(t["b.json"]));
        Assert.Null(Computer.VulkanIn(t["none.json"]));
    }

    // ---------------------------------------------------------------- further stores

    [Fact]
    public void GamesOfTheXboxAppAreFoundAndStarted()
    {
        using var t = new TempDir();
        File.WriteAllBytes(t[".GamingRoot"], [.. "RGBX"u8, 1, 0, 0, 0, .. Encoding.Unicode.GetBytes("XboxGames\0")]);
        var exe = t.Pe(@"XboxGames\A Game\Content\bin\game.exe");
        var found = Assert.Single(XboxGames.Find([t.Path]));
        Assert.Equal(("A Game", t[@"XboxGames\A Game\Content"], "Xbox"), (found.Title, found.Folder, found.Source));
        Assert.Null(GameScanner.StoreStart(exe));
        File.WriteAllText(t[@"XboxGames\A Game\Content\appxmanifest.xml"], """
            <Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10">
              <Identity Name="A.Game" Publisher="CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US" Version="1.0.0.0" />
              <Applications><Application Id="Game" Executable="GameLaunchHelper.exe" /></Applications>
            </Package>
            """);
        Assert.Equal(("Xbox", @"shell:AppsFolder\A.Game_8wekyb3d8bbwe!Game"), GameScanner.StoreStart(exe));

        // (a manifest that wants to lead elsewhere)
        foreach (var bad in new[] { """<!DOCTYPE Package [<!ENTITY n "A.Game">]><Package><Identity Name="&n;" Publisher="CN=A" /><Application Id="Game" /></Package>""",
                     """<Package><Identity Name="..\A" Publisher="CN=A" /><Application Id="Game" /></Package>""", """<Package><Identity Name="A.Game" Publisher="CN=A" /><Application Id="Game &amp; more" /></Package>""" })
        {
            File.WriteAllText(t[@"XboxGames\A Game\Content\appxmanifest.xml"], bad);
            Assert.Null(GameScanner.StoreStart(exe));
        }

        File.WriteAllText(t[".GamingRoot"], "RGBX");
        Assert.Empty(XboxGames.Find([t.Path]));
    }

    [Fact]
    public void GamesOfItchAreRead()
    {
        using var t = new TempDir();
        Assert.Empty(ItchLibrary.Read(t["none.db"]));
        Assert.Equal(0, sqlite3_open(t["butler.db"], out var db));
        Assert.Equal(0, sqlite3_exec(db, """
            CREATE TABLE caves (id TEXT, game_id INTEGER, install_location_id TEXT, install_folder_name TEXT, custom_install_folder TEXT, verdict TEXT);
            CREATE TABLE install_locations (id TEXT, path TEXT);
            CREATE TABLE games (id INTEGER, title TEXT, classification TEXT);
            INSERT INTO install_locations VALUES ('l', 'D:\itch');
            INSERT INTO games VALUES (1, 'Größe', 'game'), (2, 'Music', 'soundtrack'), (3, 'Own', 'game');
            INSERT INTO caves VALUES ('a', 1, 'l', 'groesse', '', '{"candidates":[{"path":"run.sh","flavor":"linux"},{"path":"bin/g.exe","flavor":"windows"}]}'), ('b', 2, 'l', 'music', '', ''), ('c', 3, NULL, NULL, 'E:\Own', NULL), ('d', 4, NULL, NULL, NULL, NULL);
            """, 0, 0, 0));
        Assert.Equal(0, sqlite3_close(db));
        Assert.Equal([("Größe", @"D:\itch\groesse", "bin/g.exe"), ("Own", @"E:\Own", null)], ItchLibrary.Read(t["butler.db"]).Select(c => (c.Title, c.Folder, c.Exe)));
        File.WriteAllText(t["bad.db"], new string('x', 5000));
        Assert.Throws<IOException>(() => ItchLibrary.Read(t["bad.db"]));
    }

    [DllImport("winsqlite3.dll")] private static extern int sqlite3_open([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out nint db);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_exec(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, nint call, nint value, nint error);
    [DllImport("winsqlite3.dll")] private static extern int sqlite3_close(nint db);
}
