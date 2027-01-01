namespace WiReWrap.Core;

/// <summary>What bothers somebody about a game, in their words. Kept as numbers in the settings: new ones go to the end.</summary>
public enum Problem { None, DoesNotStart, Crashes, WrongPicture, TooFast, Stutters, SmallOrBlurred, NoSound, NoEax, NoController }

/// <summary>One thing to try against a problem. Kept as numbers in the settings: new ones go to the end.</summary>
public enum Remedy
{
    Without, DgVoodoo, DDrawCompat, Dxvk, DxWrapper, DxWnd, D3drm, Real, OpenAlSoft, Dsoal, Xidi, DInputTo8,
    Memory, OneCore, FrameLimit, OlderWindows, NoOptimisations, OwnPixels, ForThisGame,
}

/// <summary>A remedy that is carried out and waits for the user's verdict, with what it takes to go back.</summary>
/// <param name="Before">What was set up before.</param>
/// <param name="After">What was set up with it. If something else is there now, the user has gone another way.</param>
/// <param name="NewFiles">Names of the settings files beside the game that came with it.</param>
public sealed record Trial(Remedy Remedy, Engines Before, Engines After, IReadOnlyList<string> NewFiles);

/// <summary>How far the search for a remedy has come with a game.</summary>
public sealed record Search(Problem Problem, IReadOnlyList<Remedy> Tried, Trial? Trial = null);

/// <summary>What can be tried against a problem, the likeliest first. It is a guess from what the game's files name, not knowledge about the game.</summary>
public static class Remedies
{
    private const Engines Graphics = Wrappers.Drawing | Engines.GlideSplash | Engines.SpecialK | Engines.D3drm;

    /// <param name="Before">What is set up now.</param>
    /// <param name="HasLimit">The frame rate is held down already.</param>
    /// <param name="Suits">Whether nothing speaks against a part for this game on this computer.</param>
    public sealed record Situation(GameAnalysis Game, Engines Before, bool HasLimit, Compatibility Windows, Func<Engines, bool> Suits);

    public static IReadOnlyList<Remedy> For(Problem problem, Situation s) => [.. Order(problem, s.Game).Where(r => CanHelp(problem, r, s))];

    private static Remedy[] Order(Problem problem, GameAnalysis a)
    {
        // (DXVK knows Direct3D 8 and 9 only, and is at its best with the newer one)
        Remedy[] drawing = a.Graphics.HasFlag(Engines.DgDirect3D9) || a.DrawsOtherwise ? [Remedy.ForThisGame, Remedy.Dxvk, Remedy.DgVoodoo, Remedy.DDrawCompat] : [Remedy.ForThisGame, Remedy.DgVoodoo, Remedy.DDrawCompat, Remedy.Dxvk];
        return problem switch
        {
            Problem.DoesNotStart => [Remedy.Without, Remedy.D3drm, .. drawing, Remedy.DxWrapper, Remedy.OneCore, Remedy.OlderWindows],
            Problem.Crashes => [Remedy.Without, Remedy.Memory, Remedy.OneCore, .. drawing],
            Problem.WrongPicture => [Remedy.Without, .. drawing, Remedy.DxWrapper, Remedy.DxWnd, Remedy.NoOptimisations],
            Problem.TooFast => [Remedy.FrameLimit, Remedy.OneCore],
            Problem.Stutters => [Remedy.Without, .. drawing, Remedy.NoOptimisations],
            Problem.SmallOrBlurred => [Remedy.OwnPixels, Remedy.DgVoodoo],
            Problem.NoSound => [Remedy.Without, Remedy.Real, Remedy.OpenAlSoft, Remedy.Dsoal],
            Problem.NoEax => [Remedy.Real, Remedy.OpenAlSoft, Remedy.Dsoal],
            Problem.NoController => [Remedy.Xidi, Remedy.DInputTo8],
            _ => [],
        };
    }

    private static bool CanHelp(Problem problem, Remedy r, Situation s)
    {
        var a = s.Game;
        var part = PartOf(r, a);
        if (r != Remedy.Without && part != Engines.None && ((s.Before & part) != 0 || !s.Suits(part))) return false;
        // (these would take the place of an interface that the game does not draw with)
        if (a.DrawsOtherwise && r is Remedy.DgVoodoo or Remedy.DDrawCompat or Remedy.DxWrapper) return false;
        return r switch
        {
            Remedy.Without => EnginesWith(problem, r, s.Before, a) != s.Before,
            Remedy.D3drm => a.Graphics.HasFlag(Engines.D3drm),
            Remedy.Memory => !a.LargeAddress,
            Remedy.OneCore => !a.OneCore,
            Remedy.OpenAlSoft => a.OpenAl || a.Recommended.HasFlag(Engines.OpenAlSoft),
            Remedy.FrameLimit => !s.HasLimit && (Wrappers.FrameLimitOf(s.Before) is not null
                || (s.Before & Graphics) == 0 && !a.DrawsOtherwise && Wrappers.FrameLimiterFor(a) is not Engines.None and var limiter && s.Suits(limiter)),
            Remedy.OlderWindows => a.Bits == Bits.X86 && s.Windows.Version.Length == 0,
            Remedy.NoOptimisations => !s.Windows.HasNoOptimisations,
            Remedy.OwnPixels => s.Windows.Dpi.Length == 0,
            _ => part != Engines.None,
        };
    }

    /// <summary>The renderer that was written for this game alone. Of several the one that asks least of the graphics card.</summary>
    public static Engines ForThisGame(GameAnalysis a) =>
        a.UnrealPackage is not null ? Engines.UnrealDirect3D9 : a.IsDiabloII ? Engines.D2dx : a.IsKnownGothic ? Engines.AltRenderer : Engines.None;

    private static Engines PartOf(Remedy r, GameAnalysis a) => r switch
    {
        Remedy.ForThisGame => ForThisGame(a),
        Remedy.DgVoodoo => Wrappers.DgVoodooFor(a),
        Remedy.DDrawCompat => Engines.DDrawCompat,
        Remedy.Dxvk => Engines.Dxvk,
        Remedy.DxWrapper => Wrappers.DxWrapperFor(a),
        Remedy.DxWnd => Engines.DxWnd,
        Remedy.D3drm => Engines.D3drm,
        Remedy.Real => Engines.Real,
        Remedy.OpenAlSoft => Engines.OpenAlSoft,
        Remedy.Dsoal => Engines.Dsoal,
        Remedy.Xidi => Engines.Xidi,
        Remedy.DInputTo8 => Engines.DInputTo8,
        Remedy.Memory => Engines.LargeAddress,
        Remedy.OneCore => Engines.OneCore,
        _ => Engines.None,
    };

    /// <summary>What is set up with the remedy, where <paramref name="before"/> is there already.</summary>
    public static Engines EnginesWith(Problem problem, Remedy r, Engines before, GameAnalysis a)
    {
        if (r == Remedy.Without)
            return problem switch
            {
                Problem.NoSound => before & ~Engines.Sound,
                Problem.WrongPicture or Problem.Stutters => before & ~Graphics,
                _ => Engines.None,
            };
        var part = r == Remedy.FrameLimit && Wrappers.FrameLimitOf(before) is null ? Wrappers.FrameLimiterFor(a) : PartOf(r, a);
        if (part == Engines.None) return before;
        // (these two come in parts, of which the others have to go)
        var whole = (part & Engines.DgVoodoo) != 0 ? Engines.DgVoodoo : (part & Engines.DxWrapper) != 0 ? Engines.DxWrapper : part;
        return Wrappers.Adjust(before & ~whole | part, whole, a);
    }

    /// <summary>What it changes in the compatibility settings of Windows, or null.</summary>
    public static Func<Compatibility, Compatibility>? InWindows(Remedy r, bool on) => r switch
    {
        Remedy.OlderWindows => c => c with { Version = on ? "WINXPSP3" : "" },
        Remedy.NoOptimisations => c => c with { HasNoOptimisations = on },
        Remedy.OwnPixels => c => c with { Dpi = on ? "HIGHDPIAWARE" : "" },
        _ => null,
    };
}
