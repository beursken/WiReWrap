using WiReWrap.Core;
using Xunit;

namespace WiReWrap.Tests;

public class RemedyTests
{
    private static readonly GameAnalysis Old = new(Bits.X86, true, false, Engines.Real, "") { Graphics = Engines.DgDirectDraw, Input = InputApis.DirectInput };

    private static IReadOnlyList<Remedy> For(Problem p, GameAnalysis a, Engines before = Engines.None, bool hasLimit = false, Compatibility? windows = null, string[]? antiCheat = null) =>
        Remedies.For(p, new(a, before, hasLimit, windows ?? new(), part => Enum.GetValues<Engines>().Where(e => uint.IsPow2((uint)e) && part.HasFlag(e)).All(e => Suitability.Of(e, a, null, antiCheat ?? []) is null)));

    [Fact]
    public void TheRendererMadeForTheGameComesFirst()
    {
        var unreal = Old with { IsUnreal = true, UnrealPackage = "DeusEx" };
        Assert.Equal(Remedy.ForThisGame, For(Problem.WrongPicture, unreal)[0]);
        Assert.Equal(Engines.Real | Engines.UnrealDirect3D9, Remedies.EnginesWith(Problem.WrongPicture, Remedy.ForThisGame, Engines.Real | Engines.DgDirectDraw, unreal));
        Assert.Equal(Engines.D2dx, Remedies.ForThisGame(Old with { IsDiabloII = true }));
        Assert.DoesNotContain(Remedy.ForThisGame, For(Problem.WrongPicture, Old));
        Assert.True(Suitability.Fitting(GameFilter.Graphics, unreal, Engines.None).HasFlag(Engines.UnrealDirect3D9));
        // (a configuration from another version of the game)
        var loaded = new Recommendation("Deus Ex", Engines.UnrealOpenGl | Engines.D2dx | Engines.Gd3d11 | Engines.Xidi, [], [], "", "", "");
        Assert.Equal(Engines.UnrealOpenGl | Engines.Xidi, loaded.EnginesFor(unreal, Engines.None));
        Assert.Equal(Engines.Xidi, loaded.EnginesFor(unreal with { UnrealPackage = null }, Engines.None));
    }

    [Fact]
    public void WhatCannotHelpIsNotSuggested()
    {
        Assert.Equal([Remedy.DgVoodoo, Remedy.DDrawCompat, Remedy.DxWrapper, Remedy.DxWnd, Remedy.NoOptimisations], For(Problem.WrongPicture, Old));
        Assert.Equal([Remedy.Dxvk, Remedy.DgVoodoo], For(Problem.WrongPicture, Old with { Graphics = Engines.DgDirect3D9 }).Take(2));
        Assert.Equal([Remedy.FrameLimit, Remedy.OneCore], For(Problem.TooFast, Old));
        Assert.Equal([Remedy.OneCore], For(Problem.TooFast, Old, Engines.DgDirectDraw, hasLimit: true));
        Assert.DoesNotContain(Remedy.Memory, For(Problem.Crashes, Old with { LargeAddress = true }));
        Assert.DoesNotContain(Remedy.Memory, For(Problem.Crashes, Old, antiCheat: ["x"]));
        Assert.DoesNotContain(Remedy.OpenAlSoft, For(Problem.NoSound, Old));
        Assert.DoesNotContain(Remedy.OlderWindows, For(Problem.DoesNotStart, Old, windows: new() { Version = "WIN98" }));
        // what is set up already, also in part
        Assert.DoesNotContain(Remedy.DgVoodoo, For(Problem.WrongPicture, Old with { Graphics = Engines.DgDirectDraw | Engines.DgGlide }, Engines.DgDirectDraw));
        // too late for DirectDraw, which it only asks about the graphics card
        Assert.Equal([Remedy.Dxvk, Remedy.DxWnd, Remedy.NoOptimisations], For(Problem.WrongPicture, Old with { Year = 2006 }));
        Assert.Equal([Remedy.OneCore], For(Problem.TooFast, Old with { Year = 2006 }));
        var modern = new GameAnalysis(Bits.X64, false, false, Engines.None, "") { Newer = NewDirect3D.Direct3D11 };
        Assert.Equal([Remedy.NoOptimisations], For(Problem.WrongPicture, modern));
        Assert.Empty(For(Problem.TooFast, modern));
        Assert.Empty(For(Problem.None, Old));
    }

    [Fact]
    public void WhatIsSetUpIsSuspectedFirst()
    {
        const Engines both = Engines.Real | Engines.DgDirectDraw;
        Assert.Equal(Remedy.Without, For(Problem.DoesNotStart, Old, both)[0]);
        Assert.Equal(Engines.None, Remedies.EnginesWith(Problem.DoesNotStart, Remedy.Without, both, Old));
        Assert.Equal(Engines.Real, Remedies.EnginesWith(Problem.WrongPicture, Remedy.Without, both, Old));
        Assert.Equal(Engines.DgDirectDraw, Remedies.EnginesWith(Problem.NoSound, Remedy.Without, both, Old));
        Assert.DoesNotContain(Remedy.Without, For(Problem.WrongPicture, Old, Engines.Real));
    }

    [Fact]
    public void ARemedyKeepsWhatIsSetUpBesideIt()
    {
        const Engines both = Engines.Real | Engines.DgDirectDraw;
        Assert.Equal(Engines.Real | Engines.DDrawCompat, Remedies.EnginesWith(Problem.WrongPicture, Remedy.DDrawCompat, both, Old));
        Assert.Equal(both, Remedies.EnginesWith(Problem.TooFast, Remedy.FrameLimit, both, Old));
        Assert.Equal(both, Remedies.EnginesWith(Problem.TooFast, Remedy.FrameLimit, Engines.Real, Old));
        Assert.Equal(Engines.Dsoal | Engines.DgDirectDraw, Remedies.EnginesWith(Problem.NoEax, Remedy.Dsoal, both, Old));
    }

    /// <summary>Every remedy that is suggested changes something, whatever is set up.</summary>
    [Fact]
    public void NoSuggestionIsEmpty()
    {
        foreach (var p in Enum.GetValues<Problem>())
            foreach (var graphics in new[] { Engines.None, Engines.DgDirectDraw, Engines.DgDirect3D8, Engines.DgDirect3D9, Engines.DgGlide, Engines.D3drm | Engines.DgDirectDraw })
                foreach (var before in new[] { Engines.None, Engines.Real, Engines.DgDirectDraw, Engines.DgVoodoo | Engines.SpecialK, Engines.Dxvk, Engines.DxWnd, Engines.DxDirectDraw, Engines.Xidi, Engines.Dsoal })
                    foreach (var r in For(p, Old with { Graphics = graphics }, before))
                        Assert.True(r == Remedy.FrameLimit || Remedies.InWindows(r, true) is not null || Remedies.EnginesWith(p, r, before, Old with { Graphics = graphics }) != before, $"{p} {r} {graphics} {before}");
    }
}
