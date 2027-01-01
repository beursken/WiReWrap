using System.IO;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class LastRunTests
{
    private static object?[] Event(string program, string module) =>
        ["game.exe", "1.0", "0", Path.GetFileName(module), "1.0", "0", "c0000005", "00001234", "1", "0", program, module, "id", "", ""];

    [Theory]
    [InlineData(@"C:\Games\One\game.exe", true)]
    [InlineData(@"C:\Games\One\bin\other.exe", true)]
    [InlineData(@"C:\Games\One more\game.exe", false)]
    public void ACrashBelongsToTheGameInItsFolder(string program, bool isIt)
    {
        var crash = Crash.Of(Event(program, program), DateTime.Now, @"C:\Games\One");
        Assert.Equal(isIt, crash is not null);
        if (isIt) Assert.Equal((true, false, "c0000005"), (crash!.IsInProgram, crash.IsInDriver, crash.Code));
    }

    [Fact]
    public void AnEventOfAnotherShapeIsNoCrash()
    {
        Assert.Null(Crash.Of(["game.exe", "1.0"], DateTime.Now, @"C:\Games"));
        Assert.Null(Crash.Of(Event(@"C:\Games\g.exe", ""), DateTime.Now, @"C:\Games"));
    }

    [Fact]
    public void ReadsTheCrashesOfWindows()
    {
        using var t = new TempDir();
        // (that there is none here says that the query is understood)
        Assert.Null(Crash.Last(t.Path, DateTime.Now.AddDays(-1)));
    }

    [Fact]
    public void AFileIsKnownAsThatOfItsWrapper()
    {
        using var t = new TempDir();
        string exe = t.Pe(@"g\game.exe"), other = t.Pe(@"g\own.dll");
        Installer.Apply(new InstallRequest(exe, null, null, null) { Wrappers = [new WrapperFile("d3d9.dll", SourceFile.Of(t.Pe(@"src\d3d9.dll", text: "dxvk")), Engines.Dxvk, "3.2.1")] });
        Assert.Equal(Engines.Dxvk, Installer.EngineOf(exe, t[@"g\D3D9.dll"]));
        Assert.Equal(Engines.None, Installer.EngineOf(exe, other));
        Assert.Equal(Engines.None, Installer.EngineOf(exe, t[@"src\d3d9.dll"]));
        Assert.Equal(ComponentKind.Dxvk, Wrappers.KindOf(Engines.Dxvk));
    }

    [Theory]
    [InlineData("info:  Game: game.exe\nwarn:  Something failed\nerr:   Failed to map", false)]
    [InlineData("info:  Game: game.exe\nerr:   DXVK: No adapters found. Please check your device filter settings", true)]
    [InlineData("err:   Failed to load vulkan-1 library.", true)]
    public void TheLogOfDxvkTellsWhetherItFoundAGraphicsCard(string log, bool lacks)
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe");
        File.WriteAllText(t["game_d3d9.log"], log);
        var (kind, check) = Assert.Single(WrapperCheck.All(exe, Engines.Dxvk | Engines.DgVoodoo | Engines.Xidi, GameLogs.Find(new AppPaths(t["data"], t["home"]), exe, t["desk"])));
        Assert.Equal((ComponentKind.Dxvk, lacks), (kind, check!.LacksVulkan));
    }

    [Fact]
    public void OnlyALogThatIsWrittenByItselfIsWaitedFor()
    {
        using var t = new TempDir();
        var exe = t.Pe("game.exe");
        Assert.Equal([(ComponentKind.Dxvk, null), (ComponentKind.DDrawCompat, null)], WrapperCheck.All(exe, Engines.Dxvk | Engines.DDrawCompat | Engines.DxWnd, []));
        var own = OptionFile.ForGame(ComponentKind.DDrawCompat, exe);
        own.Set(DDrawCompatOptions.LogLevel, "none");
        own.Save();
        Assert.Empty(WrapperCheck.All(exe, Engines.DDrawCompat, []));
    }
}
