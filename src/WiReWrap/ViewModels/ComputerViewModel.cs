using System.IO;
using System.Text.Json;
using System.Windows.Input;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

public sealed record Fact(string Label, string Text);
public sealed record FactGroup(string Title, IReadOnlyList<Fact> Facts);

/// <summary>What this computer has, and what of the wrappers works with it.</summary>
public sealed class ComputerViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private int _read;

    public ComputerViewModel(MainViewModel main)
    {
        _main = main;
        Job = new Job(main);
        Refresh = new Command(() => Job.RunAsync(Texts.T("Reading …"), RefreshAsync).Go(), () => Job.IsIdle);
        OpenScreen = new Command(() => main.Open("ms-settings:display"));
        // (only the old window can set up more than two speakers. With its folder: Windows would take one of that name beside this program first)
        OpenSound = new Command(() => main.Open(Path.Combine(Environment.SystemDirectory, "mmsys.cpl")));
    }

    public Job Job { get; }
    public ICommand Refresh { get; }
    public ICommand OpenScreen { get; }
    public ICommand OpenSound { get; }

    /// <summary>Null until it is read: then nothing is held back.</summary>
    public Computer? Info { get; private set; }
    public bool IsRead => Info is not null;
    public bool IsReading => Info is null;

    public async Task RefreshAsync()
    {
        var (id, before) = (++_read, Info);
        var now = await Task.Run(() => Computer.Read(before));
        if (id == _read) Use(now);
    }

    /// <summary>The user may come back from the settings of Windows.</summary>
    internal void LookAgain()
    {
        if (!IsRead || Environment.TickCount64 - _looked < 5000) return;
        _looked = Environment.TickCount64;
        RefreshAsync().Go();
    }
    private long _looked = long.MinValue / 2;

    internal void Use(Computer now)
    {
        if (Info is not null && JsonSerializer.Serialize(Info) == JsonSerializer.Serialize(now)) return;
        Info = now;
        RefreshTexts();
        foreach (var p in _main.OptionPages) p.RefreshComputer();
        _main.Profiles.RefreshComputer();
        foreach (var g in _main.Games.Games)
        {
            g.RefreshOffers();
            g.Recommended.RefreshComputer();
        }
    }

    public void RefreshTexts() => Raise("");

    public IReadOnlyList<FactGroup> Groups
    {
        get
        {
            if (Info is not { } pc) return [];
            static string Or(string? s) => string.IsNullOrWhiteSpace(s) ? Texts.T("unknown") : s;
            static string Gigabytes(long bytes) => Texts.F("{0} GB", Math.Round(bytes / 1024.0 / 1024 / 1024));
            var graphics = new List<Fact>();
            foreach (var c in pc.Cards)
            {
                graphics.Add(new(Texts.T("Graphics card"), c.Memory > 0 ? $"{c.Name}, {Gigabytes(c.Memory)}" : c.Name));
                graphics.Add(new(Texts.T("Driver"), Or(c.Driver)));
            }
            graphics.Add(new("Direct3D", Or(pc.Direct3D?.ToString())));
            graphics.Add(new("Vulkan", pc.Cards.Select(c => c.Vulkan64).Max()?.ToString() ?? Texts.T("not installed")));
            return
            [
                new("Windows",
                [
                    new(Texts.T("Version"), Or(pc.Windows)), new(Texts.T("Processor"), Or(pc.Processor)), new(Texts.T("Threads"), $"{pc.Threads}"), new(Texts.T("Memory"), Gigabytes(pc.Memory)),
                ]),
                new(Texts.T("Graphics"), graphics),
                new(Texts.T("Screens"),
                [
                    .. pc.Screens.Select(s => new Fact(s.Name.Length > 0 ? s.Name : Texts.T("Screen"),
                        $"{s.Width} × {s.Height}, {s.Hertz:0.##} Hz, " + (s.HdrOn ? Texts.T("HDR on") : s.CanHdr ? Texts.T("HDR turned off") : Texts.T("no HDR")))),
                    .. pc.Screens.Count == 0 ? new Fact[] { new(Texts.T("Screen"), Texts.T("unknown")) } : [],
                ]),
                new(Texts.T("Sound and controllers"),
                [
                    new(Texts.T("Output"), pc.Sound is { } s ? s.Name : pc.KnowsSound ? Texts.T("none") : Texts.T("unknown")),
                    .. pc.Sound is { Channels: > 0 } o ? new Fact[] { new(Texts.T("Set up as"), $"{(o.IsHeadphones ? Texts.T("Headphones") : Suitability.SpeakersOf(o.Channels))}{(o.Encoding is { } e ? $" ({e})" : "")}, {o.Rate} Hz") } : [],
                    new(Texts.T("Xbox controllers"), pc.Controllers > 0 ? $"{pc.Controllers}" : Texts.T("none connected")),
                ]),
                new(Texts.T("Parts by Microsoft for older games"),
                    [.. pc.Parts.Select(p => new Fact(OldParts.NameOf(p.Part), (p.X86, p.X64) switch { (true, true) => Texts.T("installed"), (true, false) => Texts.T("only for 32-bit games"), (false, true) => Texts.T("only for 64-bit games"), _ => Texts.T("not installed") }))]),
            ];
        }
    }

    /// <summary>What works here, and what stands in the way of the rest.</summary>
    public IReadOnlyList<CheckLine> Abilities
    {
        get
        {
            if (Info is not { } pc) return [];
            static CheckLine Line(string what, string? obstacle) => obstacle is null ? new(what, IsGood: true) : new($"{what}: {obstacle}", IsWarning: true);
            var silent = pc.Sound is null ? Texts.T("Windows has no output for sound at the moment.") : null;
            var drawing = new GameAnalysis(Bits.X86, true, false, Engines.Real, "") { Graphics = Engines.DgDirect3D9 };
            string? For(Engines e, Bits bits) => Suitability.Of(e, drawing with { Bits = bits }, pc, [])?.Text;
            return
            [
                Line(Texts.T("3D sound and EAX"), pc.KnowsSound ? silent : null),
                Line(Texts.T("Surround sound"), pc.Sound is { Channels: > 0 and <= 2 } s ? Texts.F("Windows plays through “{0}” ({1}). Headphones get directions all the same, through HRTF.", s.Name, Suitability.SpeakersOf(s.Channels)) : silent),
                Line(Texts.T("dgVoodoo 2 for old graphics"), For(Engines.DgDirect3D9, Bits.X86)),
                Line("DXVK", For(Engines.Dxvk, Bits.X86) ?? For(Engines.Dxvk, Bits.X64)),
                Line(Texts.T("HDR through Special K"), Suitability.Of(SpecialKOptions.Hdr, pc)),
                Line("Xidi", VcRuntime.IsInstalled(Bits.X86) && VcRuntime.IsInstalled(Bits.X64) ? null : Texts.T("The Visual C++ runtime by Microsoft is missing. It can be installed under “Updates”.")),
            ];
        }
    }
}
