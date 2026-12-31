using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class StartProgramsTests
{
    /// <summary>One of Steam's files, with entries for launching as (program, systems, branch, type).</summary>
    private static byte[] Steam(params (uint Id, (string Exe, string Os, string Beta, string Type)[] Launch)[] games)
    {
        string[] names = ["appinfo", "config", "launch", "0", "1", "2", "executable", "oslist", "BetaKey", "type", "size"];
        using var values = new MemoryStream();
        using var table = new MemoryStream();
        using BinaryWriter v = new(values), w = new(table);
        void Key(byte kind, string name) { v.Write(kind); v.Write(Array.IndexOf(names, name)); }
        void Words(string name, string text) { if (text.Length > 0) { Key(1, name); v.Write(Encoding.UTF8.GetBytes(text + "\0")); } }
        foreach (var (id, launch) in games)
        {
            var from = (int)values.Position;
            v.Write(new byte[20]);
            Key(0, "appinfo");
            Key(2, "size"); v.Write(7);
            Key(7, "size"); v.Write(7L);
            Key(0, "config");
            Key(0, "launch");
            for (var i = 0; i < launch.Length; i++)
            {
                Key(0, i.ToString());
                Words("executable", launch[i].Exe);
                Words("type", launch[i].Type);
                Key(0, "config");
                Words("oslist", launch[i].Os);
                Words("BetaKey", launch[i].Beta);
                v.Write((byte)8);
                v.Write((byte)8);
            }
            v.Write([8, 8, 8, 8]);
            // (the first one has a longer entry, as some have)
            var rest = table.Position == 0 ? 72 : 64;
            foreach (var n in new[] { (int)id, from, (int)values.Position - from, rest }) w.Write(n);
            w.Write(new byte[rest]);
        }
        var keys = Encoding.UTF8.GetBytes(string.Join('\0', names) + "\0");
        using var file = new MemoryStream();
        using var f = new BinaryWriter(file);
        foreach (var n in new[] { 0x0756442A, 1, 0, 256, games.Length, (int)table.Length, names.Length, keys.Length, (int)values.Length, 0, 0 }) f.Write(n);
        f.Write(table.ToArray());
        f.Write(keys);
        f.Write(values.ToArray());
        return file.ToArray();
    }

    [Fact]
    public void SteamSaysWithWhatItStartsAGame()
    {
        using var t = new TempDir();
        Assert.Empty(StartPrograms.OfSteam(t["none"], new HashSet<uint> { 1 }));
        Directory.CreateDirectory(t[@"appcache\appinfo"]);
        File.WriteAllBytes(t[@"appcache\appinfo\appinfo_00.vdf"], Steam(
            (1, [("LaunchUAW.exe", "", "", "")]),
            (2, [("dev.exe", "windows", "testers", "default"), ("game.app", "macos", "", "default"), (@"bin\game.exe", "windows", "default, review", "default")]),
            (3, [("dx11.exe", "windows", "", "option1"), ("game.exe", "", "", "default")]),
            (4, [("game.sh", "linux", "", "")]), (5, [("other.exe", "", "", "")])));
        // (one that is only half written, and one in a later format)
        File.WriteAllBytes(t[@"appcache\appinfo\appinfo_01.vdf"], Steam((6, [("x.exe", "", "", "")]))[..150]);
        File.WriteAllBytes(t[@"appcache\appinfo\appinfo_02.vdf"], new byte[60]);
        File.WriteAllBytes(t[@"appcache\appinfo\appinfo_03.vdf"], Steam((7, [("last.exe", "windows", "", "")])));
        Assert.Equal([(1u, "LaunchUAW.exe"), (2u, @"bin\game.exe"), (3u, "game.exe"), (7u, "last.exe")],
            StartPrograms.OfSteam(t.Path, new HashSet<uint> { 1, 2, 3, 4, 6, 7 }).OrderBy(p => p.Key).Select(p => (p.Key, p.Value)));
    }

    [Fact]
    public void OtherStoresLeaveItWithTheGame()
    {
        using var t = new TempDir();
        Assert.Null(StartPrograms.OfEa(t.Path));
        Directory.CreateDirectory(t["__Installer"]);
        File.WriteAllText(t[@"__Installer\installerdata.xml"], """
            <DiPManifest><runtime>
            <launcher uid="1"><filePath>[HKEY_LOCAL_MACHINE\SOFTWARE\EA\Game\Install Dir]trial.exe</filePath><trial>1</trial></launcher>
            <launcher uid="2"><filePath>[HKEY_LOCAL_MACHINE\SOFTWARE\EA\Game\Install Dir]bin\game.exe</filePath><trial>0</trial></launcher>
            </runtime></DiPManifest>
            """);
        Assert.Equal(@"bin\game.exe", StartPrograms.OfEa(t.Path));
        File.WriteAllText(t["MicrosoftGame.config"], """<Game><ExecutableList><Executable Name="Halo.exe" Id="Game" /></ExecutableList></Game>""");
        Assert.Equal("Halo.exe", StartPrograms.OfXbox(t.Path));
        File.WriteAllText(t["MicrosoftGame.config"], "<Game>");
        Assert.Null(StartPrograms.OfXbox(t.Path));
        Assert.Null(StartPrograms.OfItch("{}"));
    }

    [Fact]
    public void TheGameIsSetUpAndTheStoresStarterStartsIt()
    {
        using var t = new TempDir();
        var game = t.Pe(@"Quest\quest.exe", text: "dsound.dll" + new string(' ', 200000));
        var starter = t.Pe(@"Quest\QuestLauncher.exe");
        var outside = t.Pe("outside.exe");
        FoundGame Found(string? exe, string source = "Steam") => new GameScanner(GameDatabase.LoadEmbedded()).Resolve(new("Quest", t["Quest"], source, exe))!;
        Assert.Equal((game, starter), (Found(@"\questlauncher.exe").Exe, Found("QuestLauncher.exe").Starter));
        // the game itself, nothing, what is not there, or lies elsewhere
        foreach (var exe in new[] { "QUEST.exe", null, "gone.exe", @"..\outside.exe", outside, "readme.txt" }) Assert.Null(Found(exe).Starter);
        // a second version of the game with a starter of its own
        var second = t.Pe(@"Quest\dx\quest.exe", text: "dsound.dll");
        t.Pe(@"Quest\dx\QuestLauncher.exe");
        Assert.Equal((game, second), (Found("QuestLauncher.exe").Exe, Found(@"dx\QuestLauncher.exe").Exe));
        t.Pe(@"Quest\DOSBOX\dosbox.exe");
        Assert.Null(Found(@"DOSBOX\dosbox.exe").Starter);
    }
}
