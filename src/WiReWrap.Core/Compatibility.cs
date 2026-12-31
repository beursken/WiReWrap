using System.Security;
using Microsoft.Win32;

namespace WiReWrap.Core;

/// <summary>
/// The compatibility settings of Windows for one program, as its properties show them. Windows keeps them as words in one
/// line: "~ WINXPSP3 640X480 HIGHDPIAWARE".
/// </summary>
public sealed record Compatibility
{
    private const string Small = "640X480", Optimisations = "DISABLEDXMAXIMIZEDWINDOWEDMODE", Administrator = "RUNASADMIN";
    private const string DpiProgram = "HIGHDPIAWARE", DpiWindows = "DPIUNAWARE", DpiSharp = "GDIDPISCALING";
    private const string FirstForAll = "VISTARTM";

    /// <summary>The versions of Windows that it can pretend to be, the oldest first.</summary>
    private static readonly (string Word, string Name)[] Versions =
    [
        ("WIN95", "Windows 95"), ("WIN98", "Windows 98 / Me"), ("WINXPSP2", "Windows XP SP2"), ("WINXPSP3", "Windows XP SP3"), (FirstForAll, "Windows Vista"),
        ("VISTASP1", "Windows Vista SP1"), ("VISTASP2", "Windows Vista SP2"), ("WIN7RTM", "Windows 7"), ("WIN8RTM", "Windows 8"),
    ];
    private static readonly string[] Palettes = ["256COLOR", "16BITCOLOR"];

    /// <summary>The older Windows to pretend, or "".</summary>
    public string Version { get; init; } = "";
    /// <summary>"256COLOR", "16BITCOLOR" or "".</summary>
    public string Colours { get; init; } = "";
    /// <summary>Who enlarges the program on a screen with small pixels: "" leaves it to the program and Windows.</summary>
    public string Dpi { get; init; } = "";
    public bool IsSmall { get; init; }
    public bool HasNoOptimisations { get; init; }
    public bool IsAdministrator { get; init; }
    /// <summary>What else stands there. It is not shown as a setting, but kept.</summary>
    public string Others { get; init; } = "";

    public static Compatibility Parse(string? line)
    {
        var words = (line ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w is not ("~" or "$" or "^" or "#" or "!")).ToList();
        string Take(IEnumerable<string> known)
        {
            var hits = words.Where(w => known.Contains(w, StringComparer.OrdinalIgnoreCase)).ToList();
            words.RemoveAll(hits.Contains);
            return hits.Count > 0 ? hits[0].ToUpperInvariant() : "";
        }
        var version = Take(Versions.Select(v => v.Word));
        var colours = Take(Palettes);
        var (small, optimisations, admin) = (Take([Small]), Take([Optimisations]), Take([Administrator]));
        var (sharp, windows, program) = (Take([DpiSharp]), Take([DpiWindows]), Take([DpiProgram]));
        return new()
        {
            Version = version, Colours = colours, Dpi = sharp.Length > 0 ? $"{DpiSharp} {DpiWindows}" : windows.Length > 0 ? windows : program,
            IsSmall = small.Length > 0, HasNoOptimisations = optimisations.Length > 0, IsAdministrator = admin.Length > 0, Others = string.Join(' ', words),
        };
    }

    /// <summary>The line for Windows, or null where nothing is set.</summary>
    public string? ToLine()
    {
        var words = new[] { IsAdministrator ? Administrator : "", HasNoOptimisations ? Optimisations : "", Dpi, Version, Colours, IsSmall ? Small : "", Others }.Where(w => w.Length > 0).ToList();
        return words.Count > 0 ? "~ " + string.Join(' ', words) : null;
    }

    /// <summary>These settings, with the earlier value wherever the one that was written here still stands.</summary>
    internal Compatibility Without(Compatibility written, Compatibility earlier) => this with
    {
        Version = Version == written.Version ? earlier.Version : Version,
        Colours = Colours == written.Colours ? earlier.Colours : Colours,
        Dpi = Dpi == written.Dpi ? earlier.Dpi : Dpi,
        IsSmall = IsSmall == written.IsSmall ? earlier.IsSmall : IsSmall,
        HasNoOptimisations = HasNoOptimisations == written.HasNoOptimisations ? earlier.HasNoOptimisations : HasNoOptimisations,
        IsAdministrator = IsAdministrator == written.IsAdministrator ? earlier.IsAdministrator : IsAdministrator,
    };

    /// <summary>With these versions, Windows starts the program with administrator's rights as well.</summary>
    public bool BringsAdministrator => Version is "WIN95" or "WIN98" || Version.StartsWith("WINXP", StringComparison.Ordinal);

    // ---------------------------------------------------------------- what can be chosen

    /// <summary>Windows offers its oldest versions to 32-bit programs only.</summary>
    public static IReadOnlyList<Choice> VersionsFor(Bits bits) =>
        [new("", Texts.T("This Windows")), .. Versions.SkipWhile(v => bits == Bits.X64 && v.Word != FirstForAll).Select(v => new Choice(v.Word, v.Name))];

    public static IReadOnlyList<Choice> AllColours => [new("", Texts.T("As the desktop")), new(Palettes[0], Texts.T("8 bits (256 colours)")), new(Palettes[1], Texts.T("16 bits"))];

    public static IReadOnlyList<Choice> AllDpi =>
    [
        new("", Texts.T("As the program asks")), new(DpiProgram, Texts.T("Application: sharp, but possibly small")),
        new(DpiWindows, Texts.T("System: large, but blurred")), new($"{DpiSharp} {DpiWindows}", Texts.T("System (Enhanced): with sharper text")),
    ];
}

/// <summary>A change to a line of Windows, to take it back with.</summary>
/// <param name="Before">What stood there, word for word, or null.</param>
/// <param name="After">What was written. If something else stands there now, it was changed elsewhere since.</param>
public sealed record CompatibilityChange(string? Before, string? After);

/// <summary>Where Windows keeps them: for the user, which can be changed here, and for all users, which is only read.</summary>
public sealed class CompatibilityStore(string place = CompatibilityStore.Layers)
{
    internal const string Layers = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    public string? Read(string exe) => Read(Registry.CurrentUser, exe);
    public string? ReadForAll(string exe) => Read(Registry.LocalMachine, exe);

    private string? Read(RegistryKey root, string exe)
    {
        try { return ReadOrThrow(root, exe); }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            ErrorLog.Note(e, "Reading the compatibility settings");
            return null;
        }
    }

    private string? ReadOrThrow(RegistryKey root, string exe)
    {
        using var key = root.OpenSubKey(place);
        return key?.GetValue(exe) as string;
    }

    public void Write(string exe, string? line)
    {
        using var key = Registry.CurrentUser.CreateSubKey(place);
        if (line is null) key.DeleteValue(exe, false);
        else key.SetValue(exe, line);
    }

    /// <summary>Changes the settings, from what stands there now.</summary>
    /// <param name="last">The change made here before, if there was one.</param>
    /// <returns>What is to be remembered from now on, or null where all is as it was at first.</returns>
    public CompatibilityChange? Change(string exe, Func<Compatibility, Compatibility> edit, CompatibilityChange? last)
    {
        var now = ReadOrThrow(Registry.CurrentUser, exe);
        var to = edit(Compatibility.Parse(now));
        // (what was changed elsewhere in the meantime is the new beginning)
        var before = last is not null && last.After == now ? last.Before : now;
        if (Compatibility.Parse(before) == to)
        {
            Write(exe, before);
            return null;
        }
        var line = to.ToLine();
        Write(exe, line);
        return new(before, line);
    }

    /// <summary>Puts back what stood there. What somebody else has changed since stays.</summary>
    public void Restore(string exe, CompatibilityChange change)
    {
        var now = ReadOrThrow(Registry.CurrentUser, exe);
        Write(exe, now == change.After ? change.Before : Compatibility.Parse(now).Without(Compatibility.Parse(change.After), Compatibility.Parse(change.Before)).ToLine());
    }
}
