using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

/// <summary>What an update or a repair of a game, or a virus scanner, does to what is set up.</summary>
public class GameUpdateTests
{
    private const Engines All = Engines.Real | Engines.RealWinmm | Engines.OpenAlSoft | Engines.DgDirect3D8 | Engines.LargeAddress;

    private static InstallRequest Everything(TempDir t, string exe) => new(exe,
        SourceFile.Of(t.Pe(@"src\dsound.dll", text: "reAL.ini reAL-version:3.2.2")),
        SourceFile.Of(t.Pe(@"src\winmm.dll", text: "reAL_winmm_bind reAL-version:3.2.2")),
        SourceFile.Of(t.Pe(@"src\soft_oal.dll", text: "OpenAL Soft 1.1 ALSOFT 1.25.2\0")))
    {
        Wrappers = [new WrapperFile("D3D8.dll", SourceFile.Of(t.Pe(@"src\D3D8.dll", text: "dg")), Engines.DgDirect3D8, "2.8")],
        Marks = Engines.LargeAddress,
    };

    private static readonly string[] Dlls = ["dsound.dll", "winmm.dll", "OpenAL32.dll", "D3D8.dll"];

    [Fact]
    public void NothingIsLostAsLongAsNothingHappens()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        Installer.Apply(Everything(t, exe));
        var s = Installer.GetState(exe);
        Assert.Equal((All, Engines.None, ""), (s.Engines, s.Lost, s.LostFiles));
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(Engines.None, Installer.GetState(exe).Wanted);
        Assert.Equal(["game.exe"], t.Names("g"));
    }

    [Theory]
    [InlineData("dsound.dll", Engines.Real)]
    [InlineData("winmm.dll", Engines.RealWinmm)]
    [InlineData("OpenAL32.dll", Engines.OpenAlSoft)]
    [InlineData("D3D8.dll", Engines.DgDirect3D8)]
    public void AFileThatIsGoneIsNoticedAndComesBack(string name, Engines engine)
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        var request = Everything(t, exe);
        Installer.Apply(request);
        File.Delete(t[@"g\" + name]);
        var s = Installer.GetState(exe);
        Assert.Equal((engine, name, All), (s.Lost, s.LostFiles, s.Wanted));
        Installer.Apply(request);
        Assert.Equal((All, Engines.None), (Installer.GetState(exe).Engines, Installer.GetState(exe).Lost));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AfterAnUpdateTheNewFilesOfTheGameCount(bool again)
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        foreach (var n in Dlls) File.WriteAllText(t[@"g\" + n], "old");
        var request = Everything(t, exe);
        Installer.Apply(request);
        foreach (var n in Dlls) File.WriteAllText(t[@"g\" + n], "new");
        t.Pe(@"g\game.exe", text: "new program");
        var program = File.ReadAllBytes(exe);
        Assert.Equal(All, Installer.GetState(exe).Lost);

        if (again)
        {
            Installer.Apply(request);
            Assert.Equal((All, Engines.None), (Installer.GetState(exe).Engines, Installer.GetState(exe).Lost));
        }
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.All(Dlls, n => Assert.Equal("new", File.ReadAllText(t[@"g\" + n])));
        Assert.Equal(program, File.ReadAllBytes(exe));
        Assert.Equal(Engines.None, Installer.GetState(exe).Wanted);
        // (the older ones are kept: the new ones may as well be from a mod)
        Assert.Equal("old", File.ReadAllText(t[@"g\dsound.dll.reAL-backup-1"]));
        Assert.Equal("old", File.ReadAllText(t[@"g\D3D8.dll.WiReWrap-backup-1"]));
        // and it can be set up once more
        Installer.Apply(request);
        Assert.Equal(All, Installer.GetState(exe).Engines);
    }

    [Fact]
    public void ARepairThatBringsBackTheSameFilesLeavesNothingBehind()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        foreach (var n in Dlls) File.WriteAllText(t[@"g\" + n], "own");
        var before = t.Names("g");
        Installer.Apply(Everything(t, exe));
        foreach (var n in Dlls) File.WriteAllText(t[@"g\" + n], "own");
        Installer.Apply(new InstallRequest(exe, null, null, null));
        Assert.Equal(before, t.Names("g"));
    }

    [Fact]
    public void AProgramBesideItIsNotToldOfTheOthersMark()
    {
        using var t = new TempDir();
        string exe = t.Pe(@"g\game.exe"), other = t.Pe(@"g\setup.exe");
        Installer.Apply(new InstallRequest(exe, null, null, null) { Marks = Engines.LargeAddress });
        t.Pe(@"g\game.exe", text: "new");
        Assert.Equal(Engines.LargeAddress, Installer.GetState(exe).Lost);
        Assert.Equal(Engines.None, Installer.GetState(other).Lost);
    }

    [Fact]
    public void AFileInUseIsNotTakenForLost()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"g\game.exe");
        Installer.Apply(Everything(t, exe));
        using (new FileStream(t[@"g\dsound.dll"], FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(Engines.None, Installer.GetState(exe).Lost);
    }
}
