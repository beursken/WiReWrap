using System.Text;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class GothicTests
{
    private const string Ini = "; own\r\n[DEBUG]\r\nFixBink=1\r\nFixMss=1\r\n; more\r\n";
    private static SourceFile Real(TempDir t) => SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2"));

    private static string Game(TempDir t)
    {
        t.Pe(@"g\vdfs32g.dll");
        return t.Pe(@"g\Gothic2.exe");
    }

    private static Dictionary<string, string> Files(TempDir t) => Directory.GetFiles(t["g"], "*", SearchOption.AllDirectories)
        .ToDictionary(f => Path.GetRelativePath(t["g"], f), f => Convert.ToBase64String(File.ReadAllBytes(f)));

    [Theory, InlineData(null), InlineData(""), InlineData("other.dll\r\n"), InlineData("dsound.dll")]
    public void SystemPackLoadsRealAndAllIsUndone(string? preLoad)
    {
        using var t = new TempDir();
        var exe = Game(t);
        File.WriteAllText(t[@"g\SystemPack.ini"], Ini);
        if (preLoad is not null) File.WriteAllText(t[@"g\pre.load"], preLoad);
        var before = Files(t);
        for (var i = 0; i < 2; i++) Installer.Apply(new InstallRequest(exe, Real(t), null, null));
        Assert.Equal(preLoad is "other.dll\r\n" ? "dsound.dll\r\nother.dll\r\n" : "dsound.dll", File.ReadAllText(t[@"g\pre.load"]));
        Assert.Equal(Ini.Replace("FixMss=1", "FixMss=0"), File.ReadAllText(t[@"g\SystemPack.ini"]));
        Assert.Equal(Engines.Real, Installer.GetState(exe).Engines);
        Assert.False(Directory.Exists(t[@"g\Autorun"]));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(before, Files(t));
    }

    [Fact]
    public void ASystemPackThatIsGoneIsForgotten()
    {
        using var t = new TempDir();
        var exe = Game(t);
        File.WriteAllText(t[@"g\SystemPack.ini"], Ini);
        Installer.Apply(new InstallRequest(exe, Real(t), null, null));
        File.Delete(t[@"g\SystemPack.ini"]);
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(["Gothic2.exe", "vdfs32g.dll"], t.Names("g"));
    }

    [Theory]
    [InlineData("vdfs32g.dll", "", true)]
    [InlineData("vdfs32g.dll", "loads SYSTEMPACK.ini", false)]
    [InlineData("Shw32.dll", "S\0y\0s\0t\0e\0m\0P\0a\0c\0k\0", false)]
    public void WithoutALoaderItOpensItsMusicFirst(string dll, string text, bool expected)
    {
        using var t = new TempDir();
        var exe = Game(t);
        // (left over: a repair of the game has replaced what reads it)
        File.WriteAllText(t[@"g\SystemPack.ini"], Ini);
        t.Pe(@"g\" + dll, text: text);
        Assert.Equal(expected, Gothic.OpensMusicFirst(exe));
        File.WriteAllText(t[@"g\Union.patch"], "");
        Assert.False(Gothic.OpensMusicFirst(exe));
        Assert.False(Gothic.OpensMusicFirst(t.Pe(@"other\game.exe")));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void UnionGetsRealIntoAutorun(bool hasFolder)
    {
        using var t = new TempDir();
        var exe = Game(t);
        File.WriteAllText(t[@"g\SystemPack.ini"], Ini);
        if (hasFolder) t.Pe(@"g\Autorun\dsound.dll", text: "a wrapper of the user's own");
        else File.WriteAllText(t[@"g\Union.patch"], "");
        Assert.Equal(hasFolder, Installer.GetState(exe).ForeignDsound is not null);
        var before = Files(t);
        for (var i = 0; i < 2; i++) Installer.Apply(new InstallRequest(exe, Real(t), null, null));
        Assert.Equal(File.ReadAllBytes(t[@"g\dsound.dll"]), File.ReadAllBytes(t[@"g\Autorun\dsound.dll"]));
        Assert.Equal(Ini, File.ReadAllText(t[@"g\SystemPack.ini"]));
        Assert.False(File.Exists(t[@"g\pre.load"]));
        Assert.Null(Installer.GetState(exe).ForeignDsound);
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(before, Files(t));
        Assert.Equal(hasFolder, Directory.Exists(t[@"g\Autorun"]));
    }

    [Fact]
    public void UnionInstalledLaterTakesOver()
    {
        using var t = new TempDir();
        var exe = Game(t);
        File.WriteAllText(t[@"g\SystemPack.ini"], Ini);
        Installer.Apply(new InstallRequest(exe, Real(t), null, null));
        Directory.CreateDirectory(t[@"g\Autorun"]);
        Installer.Apply(new InstallRequest(exe, Real(t), null, null));
        Assert.True(File.Exists(t[@"g\Autorun\dsound.dll"]));
        Assert.Equal(Ini, File.ReadAllText(t[@"g\SystemPack.ini"]));
        Assert.False(File.Exists(t[@"g\pre.load"]));
    }

    [Fact]
    public void WhatTheUserChangedSinceStays()
    {
        using var t = new TempDir();
        var exe = Game(t);
        Installer.Apply(new InstallRequest(exe, Real(t), null, null));
        File.AppendAllText(t[@"g\pre.load"], "\r\nmine.dll", Encoding.ASCII);
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal("mine.dll", File.ReadAllText(t[@"g\pre.load"]));
    }

    [Fact]
    public void OtherGamesAreLeftAlone()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        Directory.CreateDirectory(t[@"g\Autorun"]);
        Installer.Apply(new InstallRequest(exe, Real(t), null, null));
        Assert.Empty(Directory.GetFiles(t[@"g\Autorun"]));
        Assert.False(File.Exists(t[@"g\pre.load"]));
    }
}
