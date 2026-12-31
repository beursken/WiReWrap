using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

/// <summary>What other programs, old editors and unusual folders leave behind.</summary>
public class EdgeCaseTests
{
    private static InstallRequest Request(string exe, params WrapperFile[] files) => new(exe, null, null, null) { Wrappers = files };
    private static WrapperFile Wrapper(TempDir t) => new("dinput.dll", SourceFile.Of(t.Pe("dinput.dll")), Engines.DInputTo8, "1");

    [Fact]
    public void LinesInAnotherEncodingKeepTheirBytes()
    {
        using var t = new TempDir();
        byte[] before = [.. "# "u8, 0xE4, .. "\r\n[general]\r\n# \u00fc\r\nchannels = stereo\r\n"u8];
        File.WriteAllBytes(t["a.ini"], before);
        var ini = IniFile.Load(t["a.ini"], false, IniFile.Utf8, alsoft: true);
        Assert.Equal(before, ini.ToBytes());
        ini.Set("general", "channels", "quad");
        var after = ini.ToBytes();
        Assert.Equal(before[..5], after[..5]);
        Assert.Contains("# \u00fc\r\nchannels", Encoding.UTF8.GetString(after));
        Assert.Contains("quad", Encoding.UTF8.GetString(after));
    }

    [Theory]
    [InlineData("""{"dinput.dll":{"Engine":16,"Sha256":"a","Version":"1"},"dinput.dll":null}""")]
    [InlineData("""{"dinput.dll":null}""")]
    [InlineData("""{"..\\outside.dll":{"Engine":16,"Sha256":"a","Version":"1"}}""")]
    [InlineData("""{"":{"Engine":16,"Sha256":"a","Version":"1"}}""")]
    [InlineData("[]")]
    public void NotesThatCannotBeTrustedAreReportedAndChangeNothing(string notes)
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        File.WriteAllText(t["outside.dll"], "stays");
        File.WriteAllText(t[@"g\WiReWrap.json"], notes);
        Assert.True(Installer.GetState(exe).IsUnreadable);
        Assert.Throws<UserException>(() => Installer.Apply(Request(exe)));
        Assert.Equal("stays", File.ReadAllText(t["outside.dll"]));
    }

    [Fact]
    public void AReadOnlyFileComesBackReadOnly()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        File.WriteAllText(t[@"g\dinput.dll"], "own");
        File.SetAttributes(t[@"g\dinput.dll"], FileAttributes.ReadOnly);
        Installer.Apply(Request(exe, Wrapper(t)));
        Assert.False(Installer.GetState(exe).IsUnreadable);
        Installer.Apply(Request(exe));
        Assert.Equal("own", File.ReadAllText(t[@"g\dinput.dll"]));
        Assert.True(new FileInfo(t[@"g\dinput.dll"]).IsReadOnly);
    }

    [Fact]
    public void SettingsOfTheUsersOwnComeBack()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var file = t[@"g\dgVoodoo.conf"];
        File.WriteAllText(file, "[General]\r\nOutputAPI = mine\r\n");
        var before = File.ReadAllBytes(file);
        var settings = new OptionFile(ComponentKind.DgVoodoo, file);
        settings.Set(OptionFile.OptionsOf(ComponentKind.DgVoodoo).First(o => o.Type == OptionType.Bool), "true");
        settings.Set(OptionFile.OptionsOf(ComponentKind.DgVoodoo).Last(o => o.Type == OptionType.Bool), "false");
        Elevation.Install(Request(exe, Wrapper(t)), [settings], isOwn: _ => false);
        Assert.NotEqual(before, File.ReadAllBytes(file));
        Elevation.Install(Request(exe), delete: ["dgVoodoo.conf"]);
        Assert.Equal(before, File.ReadAllBytes(file));
        Assert.Equal(["dgVoodoo.conf", "game.exe"], t.Names("g"));
    }

    [Fact]
    public void AdministratorsRightsAreForPlainPathsOnly()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        Elevation.CheckPlaces(new ElevatedJob(Request(exe)));
        foreach (var other in new[] { @"\\?\" + exe, @"\\localhost\c$\g\game.exe", exe + ":stream", @"C:\Windows\System32\cmd.exe" })
            Assert.Throws<UserException>(() => Elevation.CheckPlaces(new ElevatedJob(Request(other))));
    }

    [Fact]
    public void ALaterPartOfASeriesIsAnotherGame()
    {
        Assert.Equal(LiveState.Works, LiveGames.StateOf("Kane & Lynch: Dead Men"));
        Assert.Equal(LiveState.Unlisted, LiveGames.StateOf("Kane & Lynch 2: Dog Days"));
    }

    [Fact]
    public void HalfASignInANameIsNoTrouble() => Assert.Null(GameDatabase.LoadEmbedded().Match("no such game \uD83D"));

    [Fact]
    public void AValueThatIsNotKnownHidesNothing()
    {
        string[] Idle(string channels)
        {
            var r = new Relevance(ComponentKind.OpenAlSoft, o => o.Key == "channels" ? channels : o.Default, null, Engines.None);
            return [.. OptionFile.OptionsOf(ComponentKind.OpenAlSoft).Where(o => r.WhyIdle(o) is not null).Select(o => o.Key)];
        }
        Assert.Equal(Idle(""), Idle("surround999"));
        Assert.Equal(Idle("surround51"), Idle("SURROUND51"));
        Assert.NotEqual(Idle(""), Idle("surround51"));
    }
}

