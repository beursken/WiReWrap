using System.Text;
using Microsoft.Win32;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class GameFixTests
{
    [Fact]
    public void AGameMayLieDirectlyOnADrive()
    {
        var folders = new GameFolders(@"D:\", "", "");
        Assert.Equal((@"{exe}\game.ini", null), (folders.PlaceOf(@"D:\game.ini"), folders.PlaceOf(@"D:\Other\game.ini")));
        Assert.Equal(@"D:\game.ini", folders.Expand(@"{exe}\game.ini"));
        Assert.True(new FixEdit(FixStyle.Ini, @"D:\game.ini", null, "a", "1").IsAllowedFor(@"D:\game.exe"));
        Assert.False(new FixEdit(FixStyle.Ini, @"D:\Other\game.ini", null, "a", "1").IsAllowedFor(@"D:\game.exe"));
    }

    private static GameFix Ini(string? section, string key, string value, string place = @"{exe}\game.ini") => new(FixStyle.Ini, place, section, key, value);

    private static string Set(string text, FixStyle style, string? section, string key, string? value, bool utf16 = false)
    {
        using var t = new TempDir();
        var e = utf16 ? Encoding.Unicode : Encoding.Latin1;
        byte[] bom = utf16 ? [0xFF, 0xFE] : [];
        File.WriteAllBytes(t["a.ini"], [.. bom, .. e.GetBytes(text)]);
        var f = new SettingsFile(t["a.ini"]);
        f.Set(style, section, key, value);
        f.Save();
        return e.GetString(File.ReadAllBytes(t["a.ini"])[bom.Length..]);
    }

    [Theory]
    [InlineData("[A]\r\nx=1\r\n[B]\r\nx=2 ; two\r\n", FixStyle.Ini, "B", "x", "a b", "[A]\r\nx=1\r\n[B]\r\nx=a b ; two\r\n")]
    [InlineData("[A]\r\nx = 1 2 3\r\n", FixStyle.Ini, "a", "X", "4", "[A]\r\nx = 4\r\n")]
    [InlineData("[A]\r\nx=\r\ny=1", FixStyle.Ini, "A", "x", "4", "[A]\r\nx=4\r\ny=1")]
    [InlineData("[A]\nx=1\n[B]\ny=1", FixStyle.Ini, "B", "x", "4", "[A]\nx=1\n[B]\nx=4\ny=1")]
    [InlineData("[A]", FixStyle.Ini, "A", "x", "4", "[A]\r\nx=4")]
    [InlineData("a=1\n", FixStyle.Ini, null, "x", "4", "x=4\na=1\n")]
    [InlineData("seta a \"1\"", FixStyle.Cvar, null, "b", "2", "seta a \"1\"\r\nseta b \"2\"")]
    [InlineData("a 1\n", FixStyle.Words, null, "b", "2", "a 1\nb 2\n")]
    [InlineData("size 800 600\nsized 1\n", FixStyle.Words, null, "size", "1024 768", "size 1024 768\nsized 1\n")]
    public void ChangesOneValueAndCanTakeItsLineOut(string before, FixStyle style, string? section, string key, string value, string after)
    {
        Assert.Equal(after, Set(before, style, section, key, value));
        Assert.Equal(after, Set(before, style, section, key, value, utf16: true));
        if (after.Split('\n').Length > before.Split('\n').Length) Assert.Equal(before, Set(after, style, section, key, null));
    }

    [Fact]
    public void ListsWhatAFileSays()
    {
        using var t = new TempDir();
        File.WriteAllText(t["a.ini"], "; note = 1\r\n[A B]\r\nKey one = some value ; why\r\n[C]\r\nx=\r\n");
        Assert.Equal([(FixStyle.Ini, "A B", "Key one", "some value"), (FixStyle.Ini, "C", "x", "")], new SettingsFile(t["a.ini"]).Entries());
        File.WriteAllText(t["b.cfg"], "// made by the game\nseta r_mode \"3\"\nset a \"b c\"\n");
        Assert.Equal([(FixStyle.Cvar, null, "r_mode", "3"), (FixStyle.Cvar, null, "a", "b c")], new SettingsFile(t["b.cfg"]).Entries());
        File.WriteAllText(t["c.ltx"], "snd_efx off\nvid_mode 800x600\n");
        Assert.Equal([(FixStyle.Words, null, "snd_efx", "off"), (FixStyle.Words, null, "vid_mode", "800x600")], new SettingsFile(t["c.ltx"]).Entries());
        // (made to keep a pattern busy: this took a minute)
        File.WriteAllText(t["d.ini"], "[A]\r\nb=1\r\na=" + new string(' ', 1900) + "x\rx\r\n");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal([(FixStyle.Ini, "A", "b", "1")], new SettingsFile(t["d.ini"]).Entries());
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData(@"{exe}\game.ini", true)]
    [InlineData(@"{exe}\..\..\Data\a b.cfg", true)]
    [InlineData(@"{documents}\My Game\user.ltx", true)]
    [InlineData(@"{documents}\user.ini", false)]
    [InlineData(@"{exe}\..\..\..\x.ini", false)]
    [InlineData(@"{exe}\a\..\..\x.ini", false)]
    [InlineData(@"{roaming}\..\x\y.ini", false)]
    [InlineData(@"{exe}\x.ini\", false)]
    [InlineData(@"{exe}\x.ini.", false)]
    [InlineData(@"{exe}\x.ini:y.ini", false)]
    [InlineData(@"{exe}\*.ini", false)]
    [InlineData(@"{exe}\game.exe", false)]
    [InlineData(@"{exe}\start.bat", false)]
    [InlineData(@"{exe}\reAL.ini", false)]
    [InlineData(@"{exe}\Desktop.ini", false)]
    [InlineData(@"C:\Windows\win.ini", false)]
    [InlineData(@"\\server\x\a.ini", false)]
    [InlineData("", false)]
    public void KnowsThePlacesOfFiles(string place, bool ok) => Assert.Equal(ok, Ini(null, "a", "1", place).IsAllowed);

    [Theory]
    [InlineData(@"HKCU\Software\Maker\Game", true)]
    [InlineData(@"HKLM\SOFTWARE\EA Games\Need for Speed Underground 2", true)]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Microsoft Games\Halo", true)]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Microsoft Games\", false)]
    [InlineData(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", false)]
    [InlineData(@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", false)]
    [InlineData(@"HKCU\Software\Classes\exefile\shell\open\command", false)]
    [InlineData(@"HKCU\Software\Policies\X", false)]
    [InlineData(@"HKCU\Software\Policies\Microsoft\Microsoft Games\X", false)]
    [InlineData(@"HKLM\SOFTWARE\WowAA32Node\Microsoft\X", false)]
    [InlineData(@"HKCU\Software", false)]
    [InlineData(@"HKCU\Environment", false)]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet\Services\x", false)]
    [InlineData(@"HKCR\exefile", false)]
    public void KnowsThePlacesInTheRegistry(string place, bool ok) => Assert.Equal(ok, new GameFix(FixStyle.Text, place, null, "a", "1").IsAllowed);

    [Theory]
    [InlineData(FixStyle.Ini, "a", "1\r\n[X]", false)]
    [InlineData(FixStyle.Ini, "a=b", "1", false)]
    [InlineData(FixStyle.Ini, "a", "1;2", false)]
    [InlineData(FixStyle.Ini, "a", "", true)]
    [InlineData(FixStyle.Cvar, "a", "1\"; quit \"", false)]
    [InlineData(FixStyle.Words, "a", "", false)]
    [InlineData(FixStyle.Words, "a", "1 2", true)]
    [InlineData((FixStyle)9, "a", "1", false)]
    public void KnowsWhatCanStandInAFile(FixStyle style, string key, string value, bool ok) => Assert.Equal(ok, new GameFix(style, @"{exe}\a.ini", null, key, value).IsAllowed);

    [Theory]
    [InlineData(@"C:\x"), InlineData(@"\\server\x"), InlineData("http://x"), InlineData(@"..\x"), InlineData("%temp%")]
    public void PathsAndAddressesAreNotPassedOn(string value)
    {
        var f = Ini(null, "a", value);
        Assert.Equal((true, false), (f.IsAllowed, f.CanPassOn));
        Assert.Empty(Recommendation.Parse(Recommendation.Of("x", @"C:\g\g.exe", Engines.None, [f], "", "").ToBytes()).Fixes);
    }

    [Fact]
    public void AStrangersFixHasToBeAboutTheGame()
    {
        string[] titles = ["Need for Speed: Underground 2"];
        Assert.True(Ini(null, "a", "1").IsAbout(titles));
        Assert.True(new GameFix(FixStyle.Text, @"HKLM\SOFTWARE\EA Games\Need for Speed Underground 2", null, "a", "1").IsAbout(titles));
        Assert.True(Ini(null, "a", "1", @"{documents}\NFS Underground\a.ini").IsAbout(titles));
        Assert.False(new GameFix(FixStyle.Text, @"HKCU\Software\Some Browser\Settings", null, "a", "1").IsAbout(titles));
        Assert.False(Ini(null, "a", "1", @"{roaming}\Browser\underground.ini").IsAbout(titles));
    }

    [Fact]
    public void CarriesOutTakesBackAndLeavesAloneWhatWasChangedSince()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"Game\System\game.exe");
        var file = t[@"Game\System\game.ini"];
        const string Before = "[A]\r\nx=1\r\ny=2\r\n";
        File.WriteAllText(file, Before);
        new FileInfo(file).IsReadOnly = true;
        FixResult Do(IEnumerable<GameFix> on, IReadOnlyList<AppliedFix> off, params AppliedFix[] again)
        {
            var c = new FixChange(exe, Bits.X86, on, off, again);
            Elevation.Edit(Path.GetDirectoryName(exe)!, c.Edits);
            return c.Settle();
        }

        // (y stands there already, B is no section of the file, z.ini is not there)
        var first = Do([Ini("A", "x", "5"), Ini("A", "new", "n"), Ini("A", "y", "2"), Ini("B", "x", "1"), Ini("A", "x", "1", @"{exe}\z.ini")], []).Added;
        Assert.Equal([("x", "1"), ("new", null)], first.Select(a => (a.Fix.Key, a.Before)));
        Assert.Equal("[A]\r\nnew=n\r\nx=5\r\ny=2\r\n", File.ReadAllText(file));
        Assert.True(new FileInfo(file).IsReadOnly);

        // another value takes the place: the first one is remembered
        var second = Do([Ini("A", "x", "6")], [first[0]]);
        Assert.Equal((first[0], "1"), (Assert.Single(second.Gone), Assert.Single(second.Added).Before));

        // undone: the value from before that change, not the game's first one
        var undone = Do([], second.Added, [.. second.TakenBack]);
        Assert.Equal(first[0], Assert.Single(undone.Added));
        Assert.Contains("x=5", File.ReadAllText(file));

        // both back
        var back = Do([], first).TakenBack;
        Assert.Equal(first, back);
        Assert.Equal(Before, File.ReadAllText(file));

        // and again, but not where something else stands by now
        new FileInfo(file).IsReadOnly = false;
        File.WriteAllText(file, Before.Replace("x=1", "x=9"));
        Assert.Equal("new", Assert.Single(Do([], [], [.. back]).Added).Fix.Key);
        File.WriteAllText(file, Before);

        var third = Do([Ini("A", "x", "7")], []).Added;
        File.WriteAllText(file, File.ReadAllText(file).Replace("x=7", "x=8"));
        Assert.Empty(Do([], third).TakenBack);
        Assert.Contains("x=8", File.ReadAllText(file));
    }

    [Theory]
    [InlineData("Über"), InlineData("Игрок"), InlineData("a\tb")]
    public void AnAdministratorMayPutBackWhatStoodThere(string value)
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe");
        var before = Encoding.UTF8.GetBytes($"[A]\r\nname={value}\r\n");
        File.WriteAllBytes(t["game.ini"], before);
        var on = new FixChange(exe, Bits.X86, [Ini("A", "name", "x")], []);
        Elevation.Edit(t.Path, on.Edits);
        var off = new FixChange(exe, Bits.X86, [], on.Settle().Added);
        Elevation.CheckPlaces(new ElevatedJob(null) { Edits = off.Edits, Exe = exe });
        Elevation.Edit(t.Path, off.Edits);
        Assert.Equal(before, File.ReadAllBytes(t["game.ini"]));
        Assert.False((off.Edits[0] with { Value = "a\r\nb=1" }).IsAllowedFor(exe));
    }

    [Fact]
    public void AnswersWhereNothingCanBeDone()
    {
        using var t = new TempDir();
        var folders = new GameFolders(t[@"Games\Game"], "", "");
        Directory.CreateDirectory(folders.Exe);
        File.WriteAllText(t["other.ini"], "a=1\r\n");
        File.WriteAllText(t[@"Games\Game\game.ini"], "[A]\r\na=1\r\n");
        // (the file is there, but above the folder with all the games)
        Assert.Equal(FixState.Refused, Ini(null, "a", "2", @"{exe}\..\..\other.ini").Look(folders, Bits.X86).State);
        Assert.Equal(FixState.Missing, Ini(null, "a", "2", @"{documents}\Game\a.ini").Look(folders, Bits.X86).State);
        // a line without its section would end up in none
        Assert.Equal(FixState.Missing, Ini(null, "new", "2").Look(folders, Bits.X86).State);
        Assert.Equal(FixState.Different, Ini(null, "a", "2").Look(folders, Bits.X86).State);
        Assert.Equal(FixState.Same, Ini("A", "a", "1").Look(folders, Bits.X86).State);
        using (new FileStream(t[@"Games\Game\game.ini"], FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.Equal(FixState.Unreadable, Ini("A", "a", "1").Look(folders, Bits.X86).State);
    }

    [Fact]
    public void ChangesTheRegistryAndPutsItBack()
    {
        var name = "WiReWrap-Test-" + Guid.NewGuid().ToString("N");
        var place = @"HKCU\Software\" + name;
        using var t = new TempDir();
        var exe = t.Pe("game.exe");
        try
        {
            GameFix text = new(FixStyle.Text, place, null, "Language", "German"), number = new(FixStyle.Number, place, null, "Width", "4294967295"), added = new(FixStyle.Number, place, null, "New", "1");
            Assert.Equal(FixState.Missing, text.Look(exe, Bits.X86).State);
            using var k = Registry.CurrentUser.CreateSubKey(@"Software\" + name);
            k.SetValue("Language", "English");
            k.SetValue("Width", 640);
            Assert.Equal([("Language", "English"), ("Width", "640")], GameRegistry.Entries(place, Bits.X86).Select(e => (e.Key, e.Value)).Order());
            Assert.Equal(FixState.Refused, (number with { Key = "Language" }).Look(exe, Bits.X86).State);

            var on = new FixChange(exe, Bits.X86, [text, number, added], []);
            Elevation.Edit(t.Path, on.Edits);
            Assert.Equal(("German", -1, 1), (k.GetValue("Language"), k.GetValue("Width"), k.GetValue("New")));
            var off = new FixChange(exe, Bits.X86, [], on.Settle().Added);
            Elevation.Edit(t.Path, off.Edits);
            Assert.Equal(3, off.Settle().Gone.Count);
            Assert.Equal(("English", 640, null), (k.GetValue("Language"), k.GetValue("Width"), k.GetValue("New")));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(@"Software\" + name, false); }
    }

    [Fact]
    public void FindsTheKeyThatA32BitGameReads()
    {
        Assert.Equal(@"HKLM\SOFTWARE\WOW6432Node\Maker\Game", GameRegistry.Resolve(@"HKLM\SOFTWARE\Maker\Game", Bits.X86, "a"));
        Assert.Equal(@"HKLM\SOFTWARE\Maker\Game", GameRegistry.Resolve(@"HKLM\SOFTWARE\Maker\Game", Bits.X64, "a"));
        Assert.Equal(@"HKCU\Software\Maker\Game", GameRegistry.Resolve(@"HKCU\Software\Maker\Game", Bits.X86, "a"));
    }

    [Fact]
    public void WithAdministratorsRightsOnlyTheGamesOwnIsWritten()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"Games\Game\Bin\game.exe");
        ElevatedJob Job(FixEdit e, string? game) => new(null) { Edits = [e], Exe = game };
        FixEdit File(string path) => new(FixStyle.Ini, path, null, "a", "1");
        FixEdit Key(string path) => new(FixStyle.Text, path, null, "a", "1");
        Elevation.CheckPlaces(Job(File(t[@"Games\Game\x.ini"]), exe));
        Elevation.CheckPlaces(Job(Key(@"HKLM\SOFTWARE\WOW6432Node\Maker\Game"), exe));
        foreach (var bad in new[]
        {
            File(t[@"Games\x.ini"]), File(t[@"Games\Game\x.exe"]), File(t[@"Games\Game\..\..\x.ini"]), File(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "win.ini")),
            Key(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run"), Key(@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"), Key(@"HKLM\SYSTEM\x\y"),
            Key(@"HKLM\SOFTWARE\Maker\Game") with { Value = "1\n2" },
        }) Assert.Throws<UserException>(() => Elevation.CheckPlaces(Job(bad, exe)));
        Assert.Throws<UserException>(() => Elevation.CheckPlaces(Job(Key(@"HKLM\SOFTWARE\Maker\Game"), null)));
    }

    [Fact]
    public void AreRememberedWithTheSettings()
    {
        using var t = new TempDir();
        var paths = new AppPaths(t["data"], t["roaming"]);
        var fix = Ini("A", "x", "1") with { Why = "why" };
        var s = new AppSettings();
        s.Fixes = [new(@"C:\g\g.exe", fix, new(FixStyle.Ini, @"C:\g\game.ini", "A", "x", "1"), null, true)];
        s.Own["g"] = new OwnGame("a note\nof two lines", [fix]);
        s.Save(paths);
        var read = AppSettings.Load(paths);
        Assert.Equal(s.Fixes, read.Fixes);
        Assert.Equal((s.Own["g"].Note, fix), (read.Own["g"].Note, Assert.Single(read.Own["g"].Fixes)));
    }
}
