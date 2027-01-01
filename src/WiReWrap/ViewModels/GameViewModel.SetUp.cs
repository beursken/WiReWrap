using System.IO;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>What is to be set up for the game, and carrying that out.</summary>
public sealed partial class GameViewModel
{
    // ---------------------------------------------------------------- what is to be there

    private Engines _choice;
    public Engines Choice
    {
        get => _choice;
        internal set
        {
            _choice = value;
            if (Limiter is null) ForgetLimit();
            if (UseDxWnd && _canWrite is null) LookAsync().Go();
            RaiseAll(nameof(IsLocked), nameof(UseReal), nameof(UseWinmm), nameof(UseDsoal), nameof(UseOpenAl), nameof(ApplyText), nameof(UseDgVoodoo), nameof(UseDirectDraw), nameof(UseDirect3D8), nameof(UseDirect3D9), nameof(UseGlide), nameof(UseGlideSplash),
                nameof(UseD3drm), nameof(UseDInputTo8), nameof(UseXidi), nameof(UseDxWnd), nameof(UseDxWrapper), nameof(UseDxDirectDraw), nameof(UseDxDDrawCompat), nameof(UseDxDirect3D8), nameof(UseDxDirect3D9), nameof(UseDDrawCompat), nameof(UseGd3d11), nameof(UseAltRenderer), nameof(UseUnreal), nameof(UseUnrealDirect3D9), nameof(UseUnrealDirect3D10), nameof(UseUnrealOpenGl), nameof(UseUnrealOpenGlDrv), nameof(UseD2dx), nameof(UseD2gl), nameof(UsesGlideSwitch), nameof(UseDxvk), nameof(UseSpecialK), nameof(UseXLiveLessNess), nameof(IsLive), nameof(UseLargeAddress), nameof(UseOneCore), nameof(Replaced), nameof(HasReplaced), nameof(Together), nameof(HasTogether), nameof(Foreign), nameof(HasForeign), nameof(CanTryWithout), nameof(TryWithoutText));
            RefreshLimit();
            Recommended.RefreshPlan();
            RefreshOffers();
        }
    }
    public bool UseReal { get => Choice.HasFlag(Engines.Real); set => Take(Engines.Real, value); }
    public bool UseWinmm { get => Choice.HasFlag(Engines.RealWinmm); set => Choice = value ? Wrappers.Adjust(Choice | Engines.Real | Engines.RealWinmm, Engines.Real, Analysis) : Choice & ~Engines.RealWinmm; }
    public bool UseDsoal { get => Choice.HasFlag(Engines.Dsoal); set => Take(Engines.Dsoal, value); }
    public bool UseOpenAl { get => Choice.HasFlag(Engines.OpenAlSoft); set => Choice = value ? Choice | Engines.OpenAlSoft : Choice & ~Engines.OpenAlSoft; }

    // ---------------------------------------------------------------- the other wrappers: only what the user ticks

    private bool Has(Engines e) => (Choice & e) != 0;
    private void Take(Engines e, bool on) => Choice = Wrappers.Adjust(on ? Choice | e : Choice & ~e, e, Analysis);

    public bool UseDgVoodoo { get => Has(Engines.DgVoodoo); set { if (value != UseDgVoodoo) Choice = Wrappers.Adjust(value ? Choice | Wrappers.DgVoodooFor(Analysis) : Choice & ~Engines.DgVoodoo, Engines.DgVoodoo, Analysis); } }
    public bool UseDirectDraw { get => Has(Engines.DgDirectDraw); set => Take(Engines.DgDirectDraw, value); }
    public bool UseDirect3D8 { get => Has(Engines.DgDirect3D8); set => Take(Engines.DgDirect3D8, value); }
    public bool UseDirect3D9 { get => Has(Engines.DgDirect3D9); set => Take(Engines.DgDirect3D9, value); }
    public bool UseGlide { get => Has(Engines.DgGlide); set => Take(Engines.DgGlide, value); }
    public bool UseGlideSplash { get => Has(Engines.GlideSplash); set => Take(Engines.GlideSplash, value); }
    public bool UseD3drm { get => Has(Engines.D3drm); set => Take(Engines.D3drm, value); }
    public bool UseDInputTo8 { get => Has(Engines.DInputTo8); set => Take(Engines.DInputTo8, value); }
    public bool UseXidi { get => Has(Engines.Xidi); set => Take(Engines.Xidi, value); }
    public bool UseDxWnd { get => Has(Engines.DxWnd); set => Take(Engines.DxWnd, value); }
    public bool UseDxWrapper { get => Has(Engines.DxWrapper); set { if (value != UseDxWrapper) Choice = Wrappers.Adjust(value ? Choice | Wrappers.DxWrapperFor(Analysis) : Choice & ~Engines.DxWrapper, Engines.DxWrapper, Analysis); } }
    public bool CanUseOpenAl => Analysis.Bits is Bits.X86 or Bits.X64;
    public bool UseDDrawCompat { get => Has(Engines.DDrawCompat); set => Take(Engines.DDrawCompat, value); }
    public bool UseGd3d11 { get => Has(Engines.Gd3d11); set => Take(Engines.Gd3d11, value); }
    public bool UseAltRenderer { get => Has(Engines.AltRenderer); set => Take(Engines.AltRenderer, value); }
    public bool UseUnreal { get => Has(Engines.ForUnreal); set { if (value != UseUnreal) Choice = Wrappers.Adjust(value ? Choice | Engines.UnrealDirect3D9 : Choice & ~Engines.ForUnreal, Engines.ForUnreal, Analysis); } }
    public bool UseD2dx { get => Has(Engines.D2dx); set => Take(Engines.D2dx, value); }
    public bool UseD2gl { get => Has(Engines.D2gl); set => Take(Engines.D2gl, value); }
    public bool UsesGlideSwitch => Has(Engines.ForDiablo);
    public bool UseDxvk { get => Has(Engines.Dxvk); set => Take(Engines.Dxvk, value); }
    public bool UseSpecialK { get => Has(Engines.SpecialK); set => Take(Engines.SpecialK, value); }
    public bool UseXLiveLessNess { get => Has(Engines.XLiveLessNess); set => Take(Engines.XLiveLessNess, value); }
    // (one of several: a button that goes out says nothing, the one that comes on does)
    public bool UseDxDirectDraw { get => Has(Engines.DxDirectDraw); set { if (value) Take(Engines.DxDirectDraw, true); } }
    public bool UseDxDDrawCompat { get => Has(Engines.DxDDrawCompat); set { if (value) Take(Engines.DxDDrawCompat, true); } }
    public bool UseDxDirect3D8 { get => Has(Engines.DxDirect3D8); set { if (value) Take(Engines.DxDirect3D8, true); } }
    public bool UseDxDirect3D9 { get => Has(Engines.DxDirect3D9); set { if (value) Take(Engines.DxDirect3D9, true); } }
    public bool UseUnrealDirect3D9 { get => Has(Engines.UnrealDirect3D9); set { if (value) Take(Engines.UnrealDirect3D9, true); } }
    public bool UseUnrealDirect3D10 { get => Has(Engines.UnrealDirect3D10); set { if (value) Take(Engines.UnrealDirect3D10, true); } }
    public bool UseUnrealOpenGl { get => Has(Engines.UnrealOpenGl); set { if (value) Take(Engines.UnrealOpenGl, true); } }
    public bool UseUnrealOpenGlDrv { get => Has(Engines.UnrealOpenGlDrv); set { if (value) Take(Engines.UnrealOpenGlDrv, true); } }
    public bool UseLargeAddress { get => Has(Engines.LargeAddress); set => Take(Engines.LargeAddress, value); }
    public bool UseOneCore { get => Has(Engines.OneCore); set => Take(Engines.OneCore, value); }

    // ---------------------------------------------------------------- the frame rate, held down by whichever wrapper is ticked

    public static IReadOnlyList<string> UsualLimits { get; } = ["30", "60", "120"];
    private const string NoLimit = "0", FirstLimit = "60";

    /// <summary>What stands in the files beside the game.</summary>
    private IReadOnlyList<(ComponentKind Kind, string Value)> _limits = [];
    // (what the user has entered and that is not carried out yet)
    private bool? _limitOn;
    private string? _limitText;
    /// <summary>What was ticked only for the limit, and goes with it.</summary>
    private Engines _tickedForLimit;
    private void ForgetLimit() => (_limitOn, _limitText, _tickedForLimit) = (null, null, Engines.None);

    private (ComponentKind Kind, Option Option)? Limiter => Wrappers.FrameLimitOf(Choice);
    private string LimitNow => Limiter is not { } l ? NoLimit
        : Recommended.SettingsFor(Choice).FirstOrDefault(s => s.Option == l.Option)?.Value ?? _limits.FirstOrDefault(x => x.Kind == l.Kind).Value ?? NoLimit;
    private string LimitWanted => IsLimited ? LimitText.Trim() : NoLimit;
    private bool HasNewLimit => Limiter is not null && (_limitOn is not null || _limitText is not null) && LimitWanted != LimitNow;

    public bool CanLimit => Limiter is not null || (Choice & (Engines.DxWnd | Engines.DxWrapper | Engines.ForOneGame)) == 0 && NewLimiter != Engines.None;
    /// <summary>What can be ticked for the limit, if nothing speaks against it.</summary>
    private Engines NewLimiter => !Analysis.DrawsOtherwise && Wrappers.FrameLimiterFor(Analysis) is var e && Single(e).All(p => ObstacleTo(p) is null) ? e : Engines.None;
    public bool IsLimited
    {
        get => _limitOn ?? LimitNow != NoLimit;
        set
        {
            if (value == IsLimited) return;
            _limitOn = value;
            if (value && Limiter is null)
            {
                _tickedForLimit = NewLimiter;
                ShowWrappers = true;
                Choice |= _tickedForLimit;
            }
            else if (!value && _tickedForLimit != Engines.None && (Choice & Engines.DgVoodoo) == _tickedForLimit && !UseSpecialK)
            {
                Take(_tickedForLimit, false);
            }
            else RefreshLimit();
        }
    }
    public string LimitText
    {
        get => _limitText ?? (LimitNow == NoLimit ? FirstLimit : LimitNow);
        set
        {
            if (value is null || value == LimitText) return;
            _limitText = value;
            RefreshLimit();
        }
    }
    // (a value that already stands there may be one that only the wrapper itself knows)
    public bool HasLimitError => IsLimited && LimitWanted != LimitNow && !(int.TryParse(LimitWanted, out var n) && n >= LimitRange.Least && n <= LimitRange.Most);
    private (int Least, int Most) LimitRange => Limiter is { } l ? (Math.Max(1, (int)l.Option.Least), (int)l.Option.Max) : (1, 1000);
    public string LimitHint
    {
        get
        {
            if (UseGd3d11) return Texts.T("GD3D11 does this itself: press F11 in the game.");
            if (UseUnrealOpenGlDrv) return Texts.T("OpenGLDrv only keeps to the rate of the screen: enter “preferences” in the console of the game and look for VerticalSynchronisation under “Rendering”.");
            if (UseUnreal) return Texts.T("The renderer does this itself: enter “preferences” in the console of the game and look for FrameRateLimit under “Rendering”.");
            if (UseD2dx) return Texts.T("D2DX keeps to the frame rate of the screen by itself.");
            if (!CanLimit) return Texts.T("No wrapper can do this for the game as it is ticked here. Set the highest frame rate in the settings of the graphics driver instead.");
            if (HasLimitError) return Texts.F("Please enter a whole number from {0} to {1}.", LimitRange.Least, LimitRange.Most);
            var text = Limiter is { } l && IsLimited ? Texts.F("{0} does this.", ComponentStore.NameOf(l.Kind)) : Texts.T("For games that run too fast, or whose mouse does.");
            return Analysis.OpenGl ? text + " " + Texts.T("It has no effect while the game draws through OpenGL.") : text;
        }
    }

    internal void RefreshLimit()
    {
        RaiseAll(nameof(CanLimit), nameof(IsLimited), nameof(LimitText), nameof(LimitHint));
        RefreshChanges();
        CommandManager.InvalidateRequerySuggested();
    }

    private static List<(ComponentKind, string)> LimitsOf(string exe)
    {
        var found = new List<(ComponentKind, string)>();
        foreach (var e in new[] { Engines.DgVoodoo, Engines.DxWnd, Engines.DxDirect3D9, Engines.DDrawCompat, Engines.Dxvk, Engines.SpecialK })
        {
            var (kind, option) = Wrappers.FrameLimitOf(e)!.Value;
            try { if (File.Exists(OptionFile.PathOf(kind, exe)) && OptionFile.ForGame(kind, exe).Get(option) is { } value) found.Add((kind, value)); }
            // (the list of the wrappers says so)
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
        return found;
    }

    // ---------------------------------------------------------------- what makes sense here

    private (string Exe, IReadOnlyList<string> Found)? _antiCheat;
    private IReadOnlyList<string> AntiCheats => _antiCheat is { } a && a.Exe == Exe ? a.Found : [];

    /// <summary>The whole folder is read for this, so only for the game in view and once.</summary>
    private async Task LookForAntiCheatAsync(string exe)
    {
        if (_antiCheat?.Exe == exe || _main.Games.Selected != this) return;
        var folder = _game.Folder;
        var found = await Task.Run(() => AntiCheat.Find(exe, folder));
        if (exe != Exe) return;
        _antiCheat = (exe, found);
        if (found.Count > 0) RefreshOffers();
    }

    /// <summary>What the page offers for a part, by its name in the view.</summary>
    public OfferList Offers => new(this);

    internal Offer OfferOf(Engines part)
    {
        var obstacle = ObstacleTo(part);
        // (what is ticked or set up can always be taken back)
        var isThere = ((Choice | State.Engines) & part) != 0;
        return new(isThere || !IsHidden(part) || ShowAll, isThere || obstacle is not { IsCertain: true }, obstacle?.Text);
    }

    private Obstacle? ObstacleTo(Engines part) => Suitability.Of(part, Analysis, _main.Computer.Info, AntiCheats, _game.Info);

    /// <summary>What does not suit the game is only in the way. What this computer lacks is shown with the reason: that can change.</summary>
    private bool IsHidden(Engines part) => ((Choice | State.Engines) & part) == 0
        && (part == Engines.LargeAddress && !CanUseLargeAddress || part == Engines.OneCore && !CanUseOneCore
            || Suitability.Of(part, Analysis, part == Engines.RealWinmm ? _main.Computer.Info : null, AntiCheats, _game.Info) is { CanChange: false });

    private static readonly Engines[] OneGameParts = [Engines.Gd3d11, Engines.AltRenderer, Engines.ForUnreal, Engines.D2dx, Engines.D2gl];
    private static readonly Engines[] WrapperParts = [Engines.DgVoodoo, Engines.DxWnd, Engines.DxWrapper, Engines.DDrawCompat, Engines.Dxvk, Engines.SpecialK, Engines.D3drm, Engines.DInputTo8, Engines.Xidi];
    private static readonly Engines[] SubParts = [Engines.DgDirectDraw, Engines.DgDirect3D8, Engines.DgDirect3D9, Engines.DgGlide];
    private int HiddenCount => WrapperParts.Concat(OneGameParts).Concat([Engines.Real, Engines.Dsoal, Engines.OpenAlSoft]).Concat(Is32Bit ? [Engines.LargeAddress, Engines.OneCore] : []).Concat(UseDgVoodoo ? SubParts : []).Concat(UseReal ? [Engines.RealWinmm] : []).Count(IsHidden);

    /// <summary>Somebody has made a renderer for just this game.</summary>
    public bool HasOwnRenderers => CanUseWrappers && !OneGameParts.All(IsHidden);
    public bool HasOneGameOffers => CanUseWrappers && ShowAll || HasOwnRenderers;
    public bool HasWrapperOffers => CanUseWrappers && (ShowAll || !WrapperParts.Where(p => (p & ForControllers) == 0).All(IsHidden));
    private const Engines ForControllers = Engines.DInputTo8 | Engines.Xidi;
    public bool HasControllerOffers => CanUseWrappers && (ShowAll || !IsHidden(Engines.DInputTo8) || !IsHidden(Engines.Xidi));
    public bool HasOtherOffers => IsLive || HasMarkOffers;
    public bool HasMarkOffers => Is32Bit && (ShowAll || !IsHidden(Engines.LargeAddress) || !IsHidden(Engines.OneCore));
    private bool _showAll;
    public bool ShowAll { get => _showAll; set { if (Set(ref _showAll, value)) RefreshOffers(); } }
    public bool CanShowAll => ShowAll || HiddenCount > 0;
    public string ShowAllText => HiddenCount is > 0 and var n ? Texts.F("Also show what does not suit this game ({0})", n) : Texts.T("Also show what does not suit this game");

    /// <summary>Which Gothic this is, and whether the renderers made for it know it.</summary>
    public string GothicText => string.Join(" ", new[]
    {
        Analysis.GothicVersion is { } v ? Texts.F("Recognised: {0}.", v) : Texts.T("The version of the game was not recognised."),
        Analysis.IsKnownGothic ? Texts.T("It is the “report version” that GD3D11 and LegacyAltRenderer need.")
            : LacksReportVersion ? Texts.T("GD3D11 and LegacyAltRenderer need the “report version” of Gothic 1.08k or of Gothic II: Night of the Raven 2.6.") : null,
    }.OfType<string>());
    /// <summary>No program in the folder is one. Otherwise the offers say which one to choose.</summary>
    public bool LacksReportVersion => Analysis is { IsGothic: true, GothicProgram: null };
    public ICommand GetReportVersion => new Command(() => _main.Open(Gothic.ReportVersionPage));

    internal void RefreshOffers()
    {
        RaiseAll(nameof(Offers), nameof(HasOwnRenderers), nameof(HasOneGameOffers), nameof(HasWrapperOffers), nameof(HasControllerOffers), nameof(ShowsLargeAddress), nameof(HasMarkOffers), nameof(HasOtherOffers), nameof(CanShowAll), nameof(ShowAllText));
        Problems.Refresh();
    }

    /// <summary>Copy protection that Windows itself no longer lets run.</summary>
    public bool HasSafeDisc => Analysis.Protection == "SafeDisc";

    /// <summary>What only 32-bit games have: all but OpenAL Soft, DSOAL, DXVK, Special K, Direct3D 9 and Xidi.</summary>
    public bool Is32Bit => Analysis.Bits == Bits.X86;
    public bool CanUseWrappers => Wrappers.Possible(Analysis.Bits) != Engines.None;
    public bool CanUseLargeAddress => Is32Bit && (!Analysis.LargeAddress || State.Engines.HasFlag(Engines.LargeAddress));
    /// <summary>The game came with the mark.</summary>
    public bool HasLargeAddress => Is32Bit && !CanUseLargeAddress;
    public bool ShowsLargeAddress => HasLargeAddress && ShowAll;
    public bool CanUseOneCore => Is32Bit && (!Analysis.OneCore || State.Engines.HasFlag(Engines.OneCore));

    /// <summary>What was recognised of the sound, and what speaks for the choice.</summary>
    public string SoundFacts => Lines(Reason, Recognised((Analysis.DirectSound, "DirectSound"), (Analysis.OpenAl, "OpenAL"),
        (Analysis.Eax > 0, Analysis.Eax == 1 ? "EAX 1" : Texts.F("EAX up to {0}", Analysis.Eax))));

    /// <summary>What the game draws with, and which wrappers have something to do there.</summary>
    public string GraphicsFacts
    {
        get
        {
            var (g, n) = (Analysis.Graphics, Analysis.Newer);
            var drawing = Recognised((g.HasFlag(Engines.DgGlide), "Glide"), (g.HasFlag(Engines.DgDirectDraw), "DirectDraw"), (g.HasFlag(Engines.DgDirect3D8), "Direct3D 8"), (g.HasFlag(Engines.DgDirect3D9), "Direct3D 9"),
                (n.HasFlag(NewDirect3D.Direct3D10), "Direct3D 10"), (n.HasFlag(NewDirect3D.Direct3D11), "Direct3D 11"), (n.HasFlag(NewDirect3D.Direct3D12), "Direct3D 12"), (g.HasFlag(Engines.D3drm), "D3DRM"), (Analysis.OpenGl, "OpenGL"));
            return Lines(drawing.Length > 0 ? drawing : Texts.T("What the game draws with could not be recognised."), Suitable(FittingTo(GameFilter.Graphics) | FittingTo(GameFilter.Other) & Engines.SpecialK));
        }
    }

    public string ControllerFacts => Lines(Recognised((Analysis.Input.HasFlag(InputApis.DirectInput), "DirectInput"), (Analysis.Input.HasFlag(InputApis.DirectInput8), "DirectInput 8"), (Analysis.Input.HasFlag(InputApis.WinMm), "WinMM")),
        Suitable(FittingTo(GameFilter.Other) & ForControllers));
    public bool HasControllerFacts => ControllerFacts.Length > 0;

    private static string Recognised(params (bool Is, string Name)[] names) => names.Any(n => n.Is) ? Texts.F("Recognised in the game: {0}", string.Join(", ", names.Where(n => n.Is).Select(n => n.Name))) : "";
    private static string Suitable(Engines engines) => engines == Engines.None ? "" : Texts.F("Suitable: {0}", string.Join(", ", RecommendationViewModel.NamesOf(engines)));
    private static string Lines(params string[] lines) => string.Join("\n", lines.Where(l => l.Length > 0));

    /// <summary>Files of the game or of a mod that the choice would set aside.</summary>
    public string Replaced
    {
        get
        {
            var hit = Wrappers.Names(Choice & ~Engines.Dsoal, Analysis).Intersect(Names(State.ForeignWrappers), StringComparer.OrdinalIgnoreCase).Except(Names(State.LostFiles), StringComparer.OrdinalIgnoreCase).Except(BehindLoader, StringComparer.OrdinalIgnoreCase).ToList();
            if (hit.Count == 0) return "";
            // (only this way round: the mod gets what is left over by Xidi)
            var xidi = UseXidi ? hit.Where(n => n.StartsWith("dinput", StringComparison.OrdinalIgnoreCase)).ToList() : [];
            var loader = UseDxWrapper ? hit.Intersect(Names(State.Loaders), StringComparer.OrdinalIgnoreCase).ToList() : [];
            var idle = hit.Except(xidi).Except(loader).ToList();
            var texts = new List<string>();
            if (idle.Count > 0) texts.Add(Texts.F("Already in the folder and not from WiReWrap: {0}. It may belong to a mod, which then does not work as long as the wrapper is set up. It is backed up and put back when you restore the original.", string.Join(", ", idle)));
            if (xidi.Count > 0) texts.Add(Texts.F("Already in the folder and not from WiReWrap: {0}. Xidi takes its place and loads it itself, so that a mod can go on working. It is put back when you restore the original.", string.Join(", ", xidi)));
            if (loader.Count > 0) texts.Add(Texts.F("A mod loader (Ultimate ASI Loader) is in the folder as {0}. dxwrapper takes its place and loads the mods (.asi files) itself. The loader is put back when you restore the original.", string.Join(", ", loader)));
            if (State.ReShade && UseDgVoodoo && !UseSpecialK) texts.Add(Texts.T("ReShade works together with dgVoodoo 2 if you install it for “Direct3D 10/11/12” instead: that is what dgVoodoo 2 draws with."));
            return string.Join("\n\n", texts);
        }
    }
    public bool HasReplaced => Replaced.Length > 0;

    private static string[] Names(string names) => names.Split('|', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>What of the choice goes behind a mod loader, so that both work.</summary>
    private List<string> BehindLoader => [.. Wrappers.NamesBehindLoader(Choice, Analysis).Concat(UseReal && !UseWinmm ? ["dsound.dll"] : []).Intersect(Names(State.Loaders), StringComparer.OrdinalIgnoreCase)];
    public string Together => BehindLoader is { Count: > 0 } names ? Texts.F("A mod loader (Ultimate ASI Loader) is in the folder as {0}. It stays: WiReWrap puts its file behind it, so the mods go on working.", string.Join(", ", names)) : "";
    public bool HasTogether => Together.Length > 0;

    private bool _showWrappers;
    public bool ShowWrappers { get => _showWrappers; set => Set(ref _showWrappers, value); }

    /// <summary>Whether something is ticked that is not carried out yet. Until then that is the main button, afterwards the one that starts the game.</summary>
    public bool HasChanges => Fixes.HasChanges || (Choice != State.Engines || Recommended.IsPlanned || HasNewLimit) && (Choice != Engines.None || State.Wanted != Engines.None);
    public bool HasNoChanges => !HasChanges;
    internal void RefreshChanges() => RaiseAll(nameof(HasChanges), nameof(HasNoChanges), nameof(CanShare));

    public string ApplyText => IsInstalled ? Texts.T("Apply changes") : Texts.T("Set up");

    /// <summary>Whether the user has already decided what is set up here. Films and compatibility settings, which are changed at once, say nothing about that.</summary>
    internal bool IsDecided => State.Wanted != Engines.None || Fixes.Applied.Count > 0;
    // (while the user tries the game without any wrapper, none is offered either)
    private Engines Usual => IsDecided || Problems.IsTrying ? State.Wanted : Analysis.Recommended;
    internal static bool NeedsWrappers(Engines e) => (e & ~(Engines.Sound | Engines.Marks | Engines.XLiveLessNess | Engines.ForOneGame | ForControllers)) != 0;

    internal void ResetChoice()
    {
        ForgetLimit();
        Choice = Usual;
        if (NeedsWrappers(Choice)) ShowWrappers = true;
    }

    /// <summary>Asks what has to be asked before this choice is set up.</summary>
    private async Task<bool> MayApplyAsync()
    {
        var choice = Choice;
        if ((choice & Engines.ForUnreal) != 0 && !await Job.RunAsync(JobText(choice), () => RendererSettingsAsync(Exe, choice, Engines.None))) return false;
        if (Choice.HasFlag(Engines.RealWinmm) && !State.Winmm && !_main.Store.HasRealWinmm && !_main.Ask(new(Texts.T("winmm.dll from reAL"),
                Texts.T("Microsoft Defender reported the winmm.dll of reAL 3.2.2 as “Trojan:Win32/Wacatac.H!ml” on 28 December 2026, a judgement made by machine learning. One day later it reported neither that file nor the one of 3.3.0. Both were rebuilt from their source code and are identical except for the time stamp; a review of that source code found nothing harmful. So this was most likely a false alarm.\n\nOnly games that play their sound through waveOut or A3D need this file. WiReWrap changes nothing about your antivirus software: if it blocks the file, the file is not installed.\n\nDownload it anyway?"),
                Texts.T("Download"), Texts.T("Cancel")) { IsWarning = true })) return false;
        var bits = Analysis.Bits;
        if (VcRuntime.LackedBy(Choice, bits) is { } lacking)
        {
            if (!_main.Ask(new(Texts.T("Visual C++ runtime"),
                Texts.F("{0} needs the Visual C++ runtime by Microsoft, which is missing or too old on this computer.\n\nDownload it from Microsoft now? Microsoft’s own setup then opens, shows the terms and asks for administrator rights.", lacking),
                Texts.T("Download"), Texts.T("Cancel")) { IsDoDefault = true })) return false;
            var runtime = _main.Updates.Runtime;
            if (!await Job.RunAsync(runtime.JobText, () => Job.FollowAsync(runtime.Job, runtime.FetchAsync([bits])), canCancel: true)) return false;
        }
        if (UseSpecialK && !HasSpecialK && !await AllowsSpecialKAsync()) return false;
        return !UseXLiveLessNess || HasXLiveLessNess || AllowsXLiveLessNess();
    }

    private async Task ApplyClickedAsync()
    {
        if (!await MayApplyAsync()) return;
        var hadReal = State.Engines.HasFlag(Engines.Real);
        // (what was entered here goes before what is recommended)
        RecommendedSetting? limit = HasNewLimit && Limiter is { } l ? new(l.Kind, l.Option, LimitWanted) : null;
        var wanted = await Recommended.AskAsync(Choice, except: limit?.Option);
        await RunAsync(Choice, Fixes.Plan(), wanted: limit is null ? wanted : [.. wanted, limit]);
        if (CanTurnReDmOn && !hadReal && _main.Ask(new(Texts.T("Turn on reDM?"),
                Texts.T("This game opens its music through DirectMusic first. Windows then loads its own DirectSound, and reAL most likely stays without effect.\n\nWith reDM, reAL plays the music too and is loaded in time. For this, Windows is told to use it as DirectMusic for your user account. Only games with reDM turned on use it.") + MissingInstruments,
                Texts.T("Turn on reDM"), Texts.T("Continue without")) { IsDoDefault = !_losesInstruments, IsWarning = _losesInstruments })) await TurnReDmOnAsync();
    }

    /// <summary>Asks before a game with protection against cheating gets something that may count as such.</summary>
    private async Task<bool> AllowsSpecialKAsync()
    {
        var (exe, folder) = (Exe, _game.Folder);
        IReadOnlyList<string> found = [];
        if (!await Job.RunAsync(Texts.F("Examining {0} …", Path.GetFileName(exe)), async () => found = await Task.Run(() => AntiCheat.Find(exe, folder)))) return false;
        return found.Count == 0 || _main.Ask(new("Special K",
            Texts.F("This game has protection against cheating: {0}. It can take Special K for a cheat and ban you from playing online, even if you only want a better picture.\n\nSet up Special K all the same? Then play only alone or in your own network.", string.Join(", ", found)),
            Texts.T("Set up"), Texts.T("Cancel")) { IsWarning = true });
    }

    /// <summary>Tells beforehand what becomes of the saves, and what the project says about the game.</summary>
    private bool AllowsXLiveLessNess()
    {
        var saves = LiveGames.SavesOf(Title, _game.Folder, _main.Paths);
        var text = Texts.T("XLiveLessNess takes the place of Games for Windows LIVE. If that service has encrypted the saves of the game, they cannot be loaded any more, and saves made with XLiveLessNess cannot be loaded once you restore the original. Achievements, friends and online play through Microsoft’s service are gone as well.") + "\n\n"
            + (saves.Count > 0 ? Texts.F("WiReWrap copies the saves first, from: {0}", string.Join(", ", saves)) : Texts.T("WiReWrap has not found the saves of this game. Please back them up yourself if you want to keep them.")) + "\n\n"
            + LiveGames.StateOf(Title) switch
            {
                LiveState.Works => Texts.T("The project lists this game as working."),
                LiveState.LosesProgress => Texts.T("According to the project, this game does not keep your progress in single-player mode with it."),
                _ => Texts.T("The project does not list this game: it may not start, or only partly work."),
            };
        return _main.Ask(new("XLiveLessNess", text, Texts.T("Set up"), Texts.T("Cancel")) { IsWarning = true });
    }

    // ---------------------------------------------------------------- a game that opens its music before its sound

    private bool _needsReDm;
    /// <summary>Whether reAL is set up, but most likely never loaded.</summary>
    public bool LacksReDm { get => _needsReDm; private set { if (Set(ref _needsReDm, value)) RaiseAll(nameof(CanTurnReDmOn), nameof(LacksReDmText)); } }
    private bool _isAdminGame, _losesInstruments;
    private string MissingInstruments => _losesInstruments ? "\n\n" + Texts.T("But instruments will be missing in the music: this game has compressed ones, which reAL cannot play yet. It is better to install the extension Union or SystemPack and to set reAL up anew, since it is then loaded without reDM.") : "";
    /// <summary>With administrator's rights, Windows passes over what is registered for the user alone.</summary>
    public bool CanTurnReDmOn => LacksReDm && !_isAdminGame;
    public string LacksReDmText => _isAdminGame
        ? Texts.T("reAL most likely stays without effect here: this game opens DirectMusic first, and Windows then loads its own DirectSound. reDM could help, but Windows starts this game with administrator rights and then ignores reDM. In the properties of the program file, turn off “Run this program as an administrator” and the compatibility mode if they are turned on.")
        : Texts.T("reAL most likely stays without effect here: this game opens DirectMusic first, and Windows then loads its own DirectSound. With reDM, reAL plays the music too and is loaded in time.") + MissingInstruments;
    public ICommand TurnReDmOn { get; }

    private bool NeedsReDm(string exe, bool isAdminGame) => Gothic.OpensMusicFirst(exe) && (isAdminGame || !HasReDm(exe));
    private bool HasReDm(string exe) => _main.Real.HasReDmServer && IsReDmOn(exe);
    private bool IsReDmOn(string exe) => RealOptions.ValueFor(RealOptions.ReDm, _main.Paths, exe) is { } on && Option.IsTrue(on);

    private async Task TurnReDmOnAsync()
    {
        var (exe, isNew) = (Exe, false);
        var ok = await Job.RunAsync(Texts.T("Turning on reDM …"), async () =>
        {
            if (!_main.Real.HasReDmServer) await _main.Real.RegisterReDmAsync(Job);
            await _main.WriteAsync(() =>
            {
                var file = OptionFile.ForGame(ComponentKind.Real, exe);
                isNew = !File.Exists(file.Path);
                file.Set(RealOptions.ReDm, "true");
                file.Save();
            });
        });
        if (ok && isNew) SetOwnRealIni(exe);
        _main.Games.Update();
        await LookAsync();
        if (ok) _main.Tell(Texts.F("reDM is turned on for {0}. Choose “Creative EAX 2” as the sound provider in the game.", Title));
    }

    private bool UsesReDm => State.Engines.HasFlag(Engines.Real) && IsReDmOn(Exe);

    /// <summary>After the last game with reDM: Windows would go on loading it for every program that plays music through DirectMusic.</summary>
    private async Task OfferReDmOffAsync()
    {
        var games = _main.Games.Games.ToList();
        if (!_main.Registered.IsReDmHere || await Task.Run(() => games.Any(g => g.UsesReDm))) return;
        if (_main.Ask(new(Texts.T("Turn off reDM for Windows too?"),
                Texts.T("No game that is set up here uses reDM any more, but it is still registered as DirectMusic for your user account. That does no harm: it passes everything on to Windows. Only keep it if a game that is not in the list uses it."),
                Texts.T("Turn off"), Texts.T("Keep")) { IsDoDefault = true })) await Job.RunAsync(Texts.T("Adjusting Windows …"), _main.Real.UnregisterReDmAsync);
    }

    private void SetOwnRealIni(string exe)
    {
        _main.Settings.SetOwn(OptionFile.PathOf(ComponentKind.Real, exe), true);
        _main.SaveSettings();
    }

    /// <summary>Settings files beside the game that would not be there without WiReWrap.</summary>
    internal List<string> OwnFiles() =>
        [.. OptionFile.Kinds.Select(k => OptionFile.PathOf(k, Exe)).Where(f => _main.Settings.IsOwn(f) && File.Exists(f))];

    /// <summary>For the original state: everything is taken back.</summary>
    private FixPlan All => new([], Fixes.Applied) { Videos = Intros.BringingBack, Compatibility = true };

    internal Task RestoreAsync() => RunAsync(Engines.None, All);

    // ---------------------------------------------------------------- one remedy after the other

    public ProblemViewModel Problems { get; }

    internal Remedies.Situation Situation => new(Analysis, State.Wanted, Wrappers.FrameLimitOf(State.Wanted) is { } l && _limits.Any(x => x.Kind == l.Kind && x.Value != l.Option.Default),
        Compatibility.Now, part => Single(part).All(p => ObstacleTo(p) is null));

    private static IEnumerable<Engines> Single(Engines engines) => Enum.GetValues<Engines>().Where(e => uint.IsPow2((uint)e) && engines.HasFlag(e));

    /// <summary>Sets up a remedy and nothing else: what is only ticked would blur what has helped.</summary>
    internal async Task<bool> TryAsync(Engines engines, bool limit)
    {
        Recommended.Drop();
        ForgetLimit();
        Choice = engines;
        IReadOnlyList<RecommendedSetting> wanted = limit && Limiter is { } l ? [new(l.Kind, l.Option, FirstLimit)] : [];
        var ok = await MayApplyAsync() && await RunAsync(engines, FixPlan.None, wanted: wanted, delete: []);
        if (!ok) ResetChoice();
        return ok;
    }

    internal Task<bool> TakeBackAsync(Trial trial)
    {
        List<string> made = [.. OwnFiles().Where(f => trial.NewFiles.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))];
        IReadOnlyList<RecommendedSetting> wanted = trial.Remedy == Remedy.FrameLimit && Wrappers.FrameLimitOf(trial.After) is { } l && !made.Contains(OptionFile.PathOf(l.Kind, Exe), StringComparer.OrdinalIgnoreCase)
            ? [new(l.Kind, l.Option, l.Option.Default)] : [];
        return RunAsync(trial.Before, FixPlan.None, undo: true, wanted, made);
    }

    /// <param name="delete">Settings files to delete. Without it, the user is asked about them.</param>
    /// <returns>Whether it was carried out.</returns>
    private async Task<bool> RunAsync(Engines engines, FixPlan fixes, bool undo = false, IReadOnlyList<RecommendedSetting>? wanted = null, List<string>? delete = null)
    {
        if (Job.IsRunning) return false;
        var asks = delete is null;
        delete ??= engines == Engines.None && (State.Wanted != Engines.None || fixes.On.Count == 0) ? OwnFiles() : [];
        if (asks && delete.Count > 0 && !_main.Ask(new(Title,
                Texts.F("Also delete the settings that WiReWrap has made for this game?\n\n{0}\n\nIf you keep them, they apply again as soon as you set up the game anew.", string.Join("\n", delete.Select(f => "• " + Path.GetFileName(f)))),
                Texts.T("Delete"), Texts.T("Keep")))) delete = [];
        var hadReDm = false;
        var ok = await Job.RunAsync(JobText(engines), async () =>
        {
            hadReDm = !engines.HasFlag(Engines.Real) && await Task.Run(() => UsesReDm);
            await ApplyCoreAsync(engines, fixes, delete, undo, wanted);
        }, canCancel: true);
        _main.Games.Update();
        if (ok && hadReDm) await OfferReDmOffAsync();
        if (ok) _main.Tell(DoneText(engines));
        return ok;
    }

    private string DoneText(Engines engines)
    {
        if (!IsInstalled) return Texts.F("{0}: The original files are back in place.", Title);
        if ((engines & Engines.Sound) == 0) return Texts.F("{0} is set up ({1}).", Title, Status);
        return _eax is { IsOn: true }
            ? Texts.F("{0} is set up ({1}). EAX is turned on in {2}.", Title, Status, Path.GetFileName(_eax.File))
            : Texts.F("{0} is set up ({1}). EAX often still has to be turned on in the audio options of the game.", Title, Status);
    }

    internal string JobText(Engines engines) => engines == Engines.None ? Texts.F("Restoring {0} …", Title) : Texts.F("Setting up {0} …", Title);

    /// <summary>Brings the game's folder to the given state, after what is under way for this game.</summary>
    public Task ApplyAsync(Engines engines, bool delete = false) => Job.RunOrThrowAsync(JobText(engines), () => ApplyCoreAsync(engines, engines == Engines.None ? All : FixPlan.None, delete ? OwnFiles() : []), canCancel: true);

    /// <summary>The file in which a game with the Unreal Engine names its renderer. Without it there is no use in downloading one.</summary>
    private async Task<string?> RendererSettingsAsync(string exe, Engines engines, Engines old)
    {
        if (((engines | old) & Engines.ForUnreal) == 0) return null;
        var file = await Task.Run(() => UnrealEngine.SettingsOf(exe));
        return file is null && (engines & Engines.ForUnreal) != 0
            ? throw new UserException(Texts.F("{0} has not written its settings yet, and the renderer is chosen in them. Start the game once, end it and try again.", Title)) : file;
    }

    /// <summary>Uses the components kept here and fetches what is missing.</summary>
    private async Task ApplyCoreAsync(Engines engines, FixPlan fixes, IReadOnlyList<string> delete, bool undo = false, IReadOnlyList<RecommendedSetting>? wanted = null)
    {
        // (bringing back what was there is always possible)
        if (!undo && (engines != Engines.None || fixes.On.Count > 0)) await CheckCompleteAsync(Exe);
        var (renderer, unreal) = (engines & Engines.ForUnreal, await RendererSettingsAsync(Exe, engines, State.Wanted));
        if (engines.HasFlag(Engines.Real)) await _main.EnsureAsync(ComponentKind.Real, Job);
        if (engines.HasFlag(Engines.OpenAlSoft)) await _main.EnsureAsync(ComponentKind.OpenAlSoft, Job);
        if (engines.HasFlag(Engines.RealWinmm)) await _main.EnsureWinmmAsync(Job.Stop);
        var (store, bits, exe, info, analysis, old) = (_main.Store, Analysis.Bits, Exe, _game.Info, Analysis, State.Wanted);
        engines &= Engines.Sound | Wrappers.Possible(bits);
        var (sound, hadSound) = ((engines & Engines.Sound) != 0, (old & Engines.Sound) != 0);
        VcRuntime.Check(engines, bits);
        foreach (var kind in Wrappers.Needed(engines, analysis)) await _main.EnsureAsync(kind, Job);
        foreach (var extra in Wrappers.NeededExtras(engines, analysis))
        {
            var (progress, stop) = (Job.Reporter, Job.Stop);
            await Task.Run(() => store.EnsureExtraAsync(extra, progress, stop), stop);
        }
        var (title, folder, paths, isLive) = (Title, _game.Folder, _main.Paths, engines.HasFlag(Engines.XLiveLessNess));
        if (isLive && !old.HasFlag(Engines.XLiveLessNess))
        {
            var stop = Job.Stop;
            await Task.Run(() => LiveGames.Backup(title, folder, paths, stop), stop);
            Raise(nameof(HasSavesBackup));
        }
        Job.Stop.ThrowIfCancellationRequested();
        Job.CanCancel = false;
        var before = _main.Settings.EaxBefore.ToDictionary(e => e.Key, e => e.Value);
        (string File, Dictionary<string, string>? Before)? eax = null;
        var hadRenderer = State.Engines & Engines.ForUnreal;
        var rendererBefore = unreal is null ? null : _main.Settings.RendererBefore.GetValueOrDefault(unreal);
        List<string> made = [];
        var (result, isDone) = (FixResult.None, false);
        try
        {
            await _main.WriteAsync(() =>
            {
                if (isLive) LiveGames.PutDefaults(store, paths);
                var files = Wrappers.Settings(exe, old, engines, store, wanted ?? []);
                var back = Wrappers.SettingsToBringBack(exe, engines).ToList();
                var isNew = files.Select(f => f.Path).Where(f => !File.Exists(f)).ToList();
                var change = new FixChange(exe, bits, fixes.On, fixes.Off, fixes.Again);
                var (edits, turned) = (change.Edits, eax);
                if (EaxSwitch.Find(exe, info) is { } s)
                {
                    IReadOnlyList<FixEdit> more = [];
                    if (!sound && before.TryGetValue(s.File, out var values)) (more, turned) = (s.Restoring(values), (s.File, null));
                    // (only when it is set up: later on the user may have turned EAX off on purpose)
                    else if (sound && !hadSound && !s.IsOn)
                    {
                        (more, var now) = s.Turning(true);
                        turned = (s.File, now);
                    }
                    // (what the list or the user wants for the same value goes first)
                    edits = [.. edits, .. more.ExceptBy(edits.Select(e => e.Where), e => e.Where)];
                }
                // (only when it changes: in the game the user may have chosen another one since. Taking it back touches only what is ours)
                if (unreal is not null && (renderer == 0 || renderer != hadRenderer))
                {
                    var choose = UnrealEngine.Restoring(unreal, rendererBefore);
                    if (renderer != 0) (choose, rendererBefore) = UnrealEngine.Choosing(unreal, renderer, rendererBefore);
                    edits = [.. edits.ExceptBy(choose.Select(e => e.Where), e => e.Where), .. choose];
                }
                try
                {
                    // (for the game's own settings alone, its folder may stay locked)
                    if ((engines | old) == Engines.None && delete.Count + back.Count + files.Count == 0) Elevation.Edit(Path.GetDirectoryName(exe)!, edits, fixes.Videos);
                    else Elevation.Install(new InstallRequest(exe,
                        engines.HasFlag(Engines.Real) ? SourceFile.Of(store.RealDsound) : null,
                        engines.HasFlag(Engines.RealWinmm) ? SourceFile.Of(store.RealWinmm) : null,
                        engines.HasFlag(Engines.OpenAlSoft) ? SourceFile.Of(store.OpenAlSoft(bits)) : null)
                    {
                        Wrappers = Wrappers.Files(engines, analysis, store),
                        Marks = engines & Engines.Marks,
                        Tree = Wrappers.Tree(engines, analysis, store),
                    }, files, [.. delete.Concat(back).Select(f => Path.GetFileName(f)).Distinct(StringComparer.OrdinalIgnoreCase)], edits, fixes.Videos, _main.Settings.IsOwn);
                }
                finally { result = change.Settle(); }
                (made, eax) = (isNew, turned);
            });
            if (fixes.Compatibility) await Compatibility.RestoreAsync();
            foreach (var f in delete) _main.Settings.SetOwn(f, false);
            if (undo || engines == Engines.None && fixes.On.Count == 0) _main.Settings.Before.Remove(exe);
            else if (engines != old || !result.IsEmpty) _main.Settings.Before[exe] = old;
            _started = null;
            Failed = null;
            isDone = true;
        }
        finally
        {
            foreach (var f in made) _main.Settings.SetOwn(f, true);
            if (eax is { } e)
            {
                if (e.Before is null) _main.Settings.EaxBefore.Remove(e.File);
                else _main.Settings.EaxBefore[e.File] = e.Before;
            }
            // (a repair, or an attempt that has changed nothing, is not the change to undo)
            if (isDone && engines != old || !result.IsEmpty) Fixes.Remember(result);
            if (isDone && unreal is not null)
            {
                if (renderer == 0) _main.Settings.RendererBefore.Remove(unreal);
                else if (rendererBefore is not null) _main.Settings.RendererBefore[unreal] = rendererBefore;
            }
            _main.SaveSettings();
            // (what the user has ticked stays for another try)
            await RefreshAsync(resetChoice: isDone);
            // (another program in the same folder uses the same files)
            await Task.WhenAll(_main.Games.Games.Where(g => g != this && g.Job.IsIdle && g.Folder.Equals(Folder, StringComparison.OrdinalIgnoreCase)).Select(g => g.RefreshAsync()));
        }
    }
}

/// <summary>How a part is offered for a game.</summary>
/// <param name="Why">What speaks against it.</param>
public sealed record Offer(bool IsShown, bool IsEnabled, string? Why)
{
    public bool HasWhy => Why is not null;
}

/// <summary>Lets the view ask for an offer by the name of its part.</summary>
public sealed class OfferList(GameViewModel game)
{
    public Offer this[string part] => game.OfferOf(Enum.Parse<Engines>(part));
}
