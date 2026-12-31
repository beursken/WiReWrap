using Microsoft.Win32;
using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class WindowsPartsTests
{
    // ---------------------------------------------------------------- compatibility settings

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("HIGHDPIAWARE", "~ HIGHDPIAWARE")]
    [InlineData("~ WINXPSP3 640x480 256COLOR", "~ WINXPSP3 256COLOR 640X480")]
    [InlineData("~ GDIDPISCALING DPIUNAWARE", "~ GDIDPISCALING DPIUNAWARE")]
    [InlineData("$ IgnoreFreeLibrary<ddraw.dll> RUNASADMIN DISABLEDXMAXIMIZEDWINDOWEDMODE", "~ RUNASADMIN DISABLEDXMAXIMIZEDWINDOWEDMODE IgnoreFreeLibrary<ddraw.dll>")]
    [InlineData("DWM8And16BitMitigation HighDpiAware  DisableNXShowUI", "~ HIGHDPIAWARE DWM8And16BitMitigation DisableNXShowUI")]
    public void ReadsTheLineOfWindowsAndLosesNoWord(string? line, string? expected)
    {
        var c = Compatibility.Parse(line);
        Assert.Equal(expected, c.ToLine());
        Assert.Equal(c, Compatibility.Parse(c.ToLine()));
    }

    [Fact]
    public void KnowsWhatEachWordMeans()
    {
        Assert.Equal(new Compatibility { Version = "WIN98", Colours = "16BITCOLOR", Dpi = "DPIUNAWARE", IsSmall = true, HasNoOptimisations = true, IsAdministrator = true, Others = "Other" },
            Compatibility.Parse("~ RUNASADMIN DISABLEDXMAXIMIZEDWINDOWEDMODE DPIUNAWARE WIN98 16BITCOLOR 640X480 Other"));
        Assert.Contains(Compatibility.VersionsFor(Bits.X86), v => v.Value == "WINXPSP3");
        Assert.DoesNotContain(Compatibility.VersionsFor(Bits.X64), v => v.Value == "WINXPSP3");
        Assert.Contains(Compatibility.VersionsFor(Bits.X64), v => v.Value == "WIN7RTM");
    }

    [Fact]
    public void AChangeCanBeTakenBackWordForWord()
    {
        var place = @"Software\WiReWrapTest-" + Guid.NewGuid();
        const string Exe = @"C:\Games\Old\game.exe", First = "WINXPSP3  Other";
        try
        {
            var store = new CompatibilityStore(place);
            store.Write(Exe, First);
            var change = store.Change(Exe, c => c with { IsSmall = true }, null)!;
            Assert.Equal((First, "~ WINXPSP3 640X480 Other"), (change.Before, store.Read(Exe)));
            // (a second change keeps the first beginning)
            change = store.Change(Exe, _ => new(), change)!;
            Assert.Equal((First, null, null), (change.Before, change.After, store.Read(Exe)));
            // (back at the beginning, there is nothing left to take back)
            Assert.Null(store.Change(Exe, _ => Compatibility.Parse(First), change));
            Assert.Equal(First, store.Read(Exe));

            change = store.Change(Exe, _ => new() { Version = "WIN98" }, null)!;
            store.Restore(Exe, change);
            Assert.Equal(First, store.Read(Exe));

            // (what somebody else has changed since stays)
            change = store.Change(Exe, c => c with { Version = "WIN98" }, null)!;
            store.Write(Exe, "~ WIN98 256COLOR Other");
            store.Restore(Exe, change);
            Assert.Equal("~ WINXPSP3 256COLOR Other", store.Read(Exe));
            store.Write(Exe, First);
            change = store.Change(Exe, _ => new() { Version = "WIN98" }, null)!;
            store.Write(Exe, "~ WIN7RTM");
            store.Restore(Exe, change);
            Assert.Equal("~ WIN7RTM", store.Read(Exe));
            Assert.Equal("~ WIN7RTM", store.Change(Exe, _ => new(), change)!.Before);
            Assert.Null(store.ReadForAll(Exe));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(place, false); }
    }

    // ---------------------------------------------------------------- older parts

    [Theory]
    [InlineData("d3dx9_30.dll", OldPart.DirectX)]
    [InlineData("D3DX9_43.dll", OldPart.DirectX)]
    [InlineData("XINPUT1_3.dll", OldPart.DirectX)]
    [InlineData("X3DAudio1_7.dll", OldPart.DirectX)]
    [InlineData("xinput1_4.dll", null)]
    [InlineData("D3DCOMPILER_47.dll", null)]
    [InlineData("MSVCR80.dll", OldPart.Cpp2005)]
    [InlineData("mfc90u.dll", OldPart.Cpp2008)]
    [InlineData("msvcp100.dll", OldPart.Cpp2010)]
    [InlineData("msvcr110.dll", OldPart.Cpp2012)]
    [InlineData("msvcp120.dll", OldPart.Cpp2013)]
    [InlineData("VCRUNTIME140.dll", OldPart.CppNow)]
    [InlineData("msvcrt.dll", null)]
    [InlineData("msvcr71.dll", null)]
    [InlineData("DPLAYX.dll", OldPart.DirectPlay)]
    public void KnowsWhichPartADllBelongsTo(string dll, OldPart? expected) => Assert.Equal(expected, OldParts.PartOf(dll));

    [Fact]
    public void TellsOnlyWhatIsNowhere()
    {
        using var t = new TempDir();
        var windows = new OldParts.Places(t["system"], t["side"]);
        Directory.CreateDirectory(t["system"]);
        Directory.CreateDirectory(t["side"]);
        Directory.CreateDirectory(t["game"]);
        var exe = t[@"game\game.exe"];
        File.WriteAllBytes(exe, TempDir.PeThatAsksFor("d3dx9_30.dll", "MSVCR80.dll", "MFC80.DLL", "kernel32.dll", "dplayx.dll"));
        // (a DLL beside it asks for more, one of the wrappers does not count)
        File.WriteAllBytes(t[@"game\engine.dll"], TempDir.PeThatAsksFor("msvcp100.dll", "d3dx9_31.dll"));
        File.WriteAllBytes(t[@"game\dsound.dll"], TempDir.PeThatAsksFor("msvcr120.dll"));
        IReadOnlyList<OldPart> Missing(bool isOff = true) => OldParts.Missing(exe, Bits.X86, windows, () => isOff);

        Assert.Equal([OldPart.DirectX, OldPart.Cpp2005, OldPart.Cpp2010, OldPart.DirectPlay], Missing());
        Assert.DoesNotContain(OldPart.DirectPlay, Missing(isOff: false));

        File.WriteAllText(t[@"system\d3dx9_30.dll"], "");
        Assert.Contains(OldPart.DirectX, Missing());
        File.WriteAllText(t[@"game\d3dx9_31.dll"], "");
        Assert.DoesNotContain(OldPart.DirectX, Missing());

        Directory.CreateDirectory(t[@"side\x86_microsoft.vc80.crt_1fc8b3b9a1e18e3b_8.0.50727.9680_none"]);
        Assert.Contains(OldPart.Cpp2005, Missing());
        Directory.CreateDirectory(t[@"game\Microsoft.VC80.MFC"]);
        Assert.Equal([OldPart.Cpp2010, OldPart.DirectPlay], Missing());

        Assert.Empty(OldParts.Missing(exe, Bits.Unknown, windows, () => true));
        Assert.Empty(OldParts.Missing(t[@"nowhere\game.exe"], Bits.X86, windows, () => true));
    }

    [Fact]
    public void OpenMpOf2008IsAPartOfItsOwn()
    {
        using var t = new TempDir();
        Directory.CreateDirectory(t[@"side\x86_microsoft.vc90.crt_1fc8b3b9a1e18e3b_9.0.30729.9680_none"]);
        File.WriteAllBytes(t["game.exe"], TempDir.PeThatAsksFor("msvcr90.dll", "vcomp90.dll"));
        IReadOnlyList<OldPart> Missing() => OldParts.Missing(t["game.exe"], Bits.X86, new(t["system"], t["side"]), () => false);
        Assert.Equal([OldPart.Cpp2008], Missing());
        Directory.CreateDirectory(t[@"side\x86_microsoft.vc90.openmp_1fc8b3b9a1e18e3b_9.0.30729.9680_none"]);
        Assert.Empty(Missing());
    }

    [Fact]
    public void AnInstalledPartMakesAnotherComputer()
    {
        static string Of(bool isThere) => System.Text.Json.JsonSerializer.Serialize(new Computer { Parts = [new(OldPart.Cpp2010, isThere, false)] });
        Assert.NotEqual(Of(true), Of(false));
    }

    [Fact]
    public void AskingForDirectPlayTellsNothingToTheGameThatNeedsNone()
    {
        using var t = new TempDir();
        var exe = t.Pe(@"game\game.exe");
        Assert.Empty(OldParts.Missing(exe, Bits.X86, new(t.Path, t.Path), () => throw new InvalidOperationException()));
    }

    [Fact]
    public void EveryPartComesFromMicrosoft()
    {
        foreach (var part in Enum.GetValues<OldPart>())
            foreach (var bits in new[] { Bits.X86, Bits.X64 })
            {
                if (part == OldPart.DirectPlay) Assert.Null(OldParts.Url(part, bits));
                else Assert.Contains(new Uri(OldParts.Url(part, bits)!).Host, new[] { "download.microsoft.com", "aka.ms" });
                Assert.NotEmpty(OldParts.NameOf(part));
            }
    }

    // ---------------------------------------------------------------- what Windows denies

    [Theory]
    [InlineData("NE", BygoneProgram.Windows16)]
    [InlineData("PE", BygoneProgram.None)]
    [InlineData("LE", BygoneProgram.Dos)]
    public void KnowsProgramsThatNoLongerStart(string mark, BygoneProgram expected)
    {
        using var t = new TempDir();
        var b = new byte[200];
        (b[0], b[1], b[60], b[128], b[129]) = ((byte)'M', (byte)'Z', 128, (byte)mark[0], (byte)mark[1]);
        File.WriteAllBytes(t["a.exe"], b);
        Assert.Equal(expected, PeFile.BygoneKind(t["a.exe"]));
        File.WriteAllBytes(t["b.exe"], [(byte)'M', (byte)'Z', .. new byte[40]]);
        Assert.Equal(BygoneProgram.Dos, PeFile.BygoneKind(t["b.exe"]));
        File.WriteAllText(t["c.exe"], "text that is long enough to be a program");
        Assert.Equal(BygoneProgram.None, PeFile.BygoneKind(t["c.exe"]));
        Assert.Equal(BygoneProgram.None, PeFile.BygoneKind(t["none.exe"]));
    }

    [Fact]
    public void KnowsWhatLiesUnderProgramFiles()
    {
        Assert.True(GuardedFolder.IsBelow(@"c:\program files (x86)\Game\a.exe", [@"C:\Program Files", @"C:\Program Files (x86)"]));
        Assert.False(GuardedFolder.IsBelow(@"C:\Program Files Old\Game\a.exe", [@"C:\Program Files", ""]));
        using var t = new TempDir();
        Assert.Equal(Path.Combine(t["data"], "known", "LocalApplicationData", @"VirtualStore\Program Files\Game"), GuardedFolder.Stand(@"C:\Program Files\Game", new AppPaths(t["data"], t["roaming"])));
        // (on a network share, this would lead to a folder of the same name on this computer)
        Assert.Null(GuardedFolder.Stand(@"\\nas\games\Old\game.ini", @"C:\Local"));
        Assert.False(GuardedFolder.Holds(t.Pe("game.exe"), Bits.X86));
    }
}
