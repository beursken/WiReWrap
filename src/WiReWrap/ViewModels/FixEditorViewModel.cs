using System.IO;
using System.Windows.Input;
using Microsoft.Win32;
using WiReWrap.Core;

namespace WiReWrap.ViewModels;

/// <summary>An entry of the user's own for a game: where, what and why.</summary>
public sealed class FixEditorViewModel : ObservableObject
{
    private readonly string _exe;
    private readonly GameFolders _folders;
    private readonly Bits _bits;
    private IReadOnlyList<(FixStyle Style, string? Section, string Key, string Value)> _entries = [];

    public ICommand Browse { get; }

    public FixEditorViewModel(string exe, Bits bits, GameFix? old)
    {
        (_exe, _folders, _bits) = (exe, GameFolders.Of(exe), bits);
        Browse = new Command(ChooseFile);
        Files = ["", .. FilesOf(Path.GetDirectoryName(exe)!)];
        if (old is not null) (_isRegistry, _place) = (old.IsRegistry, old.Place);
        Read();
        if (old is null) return;
        (_section, _key, _value, _why, _isNumber, _style) = (old.Section ?? "", old.Key, old.Value, old.Why, old.Style == FixStyle.Number, old.Style);
        Check();
    }

    private List<string> FilesOf(string folder)
    {
        try { return [.. Directory.EnumerateFiles(folder).Where(IsChoice).Select(f => _folders.PlaceOf(f)!).Order(StringComparer.OrdinalIgnoreCase).Take(100)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        static bool IsChoice(string f) => new GameFix(FixStyle.Ini, @"{exe}\" + Path.GetFileName(f), null, "a", "").IsAllowed;
    }

    // ---------------------------------------------------------------- where

    private bool _isRegistry;
    public bool IsRegistry { get => _isRegistry; set { if (Set(ref _isRegistry, value)) { _place = ""; Read(); } } }
    public bool IsFile { get => !IsRegistry; set => IsRegistry = !value; }

    /// <summary>Settings files beside the program. Others are chosen in the file window.</summary>
    public IReadOnlyList<string> Files { get; }
    private string _place = "";
    public string Place { get => _place; set { if (value is not null && Set(ref _place, value.Trim())) Read(); } }

    private void ChooseFile()
    {
        var d = new OpenFileDialog { Title = Texts.T("Choose a settings file of the game"), Filter = Texts.T("Settings files|*.ini;*.cfg;*.conf;*.ltx;*.txt"), InitialDirectory = _folders.Exe };
        if (d.ShowDialog() == true) Choose(d.FileName);
    }

    public void Choose(string file) => Place = _folders.PlaceOf(file) ?? file;

    /// <summary>The place as the fix has it: Regedit shows keys with their full names and with the part for 32-bit programs.</summary>
    private string Plain => !IsRegistry ? Place : Place.TrimEnd('\\').Replace(@"Computer\", "", StringComparison.OrdinalIgnoreCase)
        .Replace("HKEY_CURRENT_USER", "HKCU", StringComparison.OrdinalIgnoreCase).Replace("HKEY_LOCAL_MACHINE", "HKLM", StringComparison.OrdinalIgnoreCase)
        .Replace(@"\WOW6432Node\", @"\", StringComparison.OrdinalIgnoreCase);

    private void Read()
    {
        try
        {
            if (IsRegistry) _entries = [.. GameRegistry.Entries(Plain, _bits).Select(e => (e.Style, (string?)null, e.Key, e.Value))];
            else _entries = _folders.Expand(Place) is { } f && File.Exists(f) ? new SettingsFile(f).Entries() : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { _entries = []; }
        (_section, _key, _value) = ("", "", "");
        Problem = Judge(Fix);
        Raise("");
    }

    // ---------------------------------------------------------------- what

    public IReadOnlyList<string> Sections => [.. _entries.Select(e => e.Section ?? "").Distinct()];
    public bool HasSections => IsFile && (Sections.Any(s => s.Length > 0) || Section.Length > 0);
    public IReadOnlyList<string> Keys => [.. _entries.Where(e => (e.Section ?? "").Equals(Section, StringComparison.OrdinalIgnoreCase)).Select(e => e.Key).Distinct()];

    private string _section = "";
    public string Section { get => _section; set { if (value is not null && Set(ref _section, value)) { Raise(nameof(Keys)); Check(); } } }

    private string _key = "";
    public string Key
    {
        get => _key;
        set
        {
            if (value is null || !Set(ref _key, value)) return;
            if (Known is { } k)
            {
                Value = k.Value;
                IsNumber = k.Style == FixStyle.Number;
            }
            Check();
        }
    }

    private (FixStyle Style, string Value)? Known => _entries.Where(e => (e.Section ?? "").Equals(Section, StringComparison.OrdinalIgnoreCase) && e.Key.Equals(Key.Trim(), StringComparison.OrdinalIgnoreCase))
        .Select(e => ((FixStyle, string)?)(e.Style, e.Value)).FirstOrDefault();
    /// <summary>The sections that have the setting, while none is chosen: the first of them would be changed, whichever is meant.</summary>
    private IReadOnlyList<string> Unsettled => Section.Trim().Length > 0 || Known is not null ? []
        : [.. _entries.Where(e => e.Section is not null && e.Key.Equals(Key.Trim(), StringComparison.OrdinalIgnoreCase)).Select(e => $"[{e.Section}]").Distinct(StringComparer.OrdinalIgnoreCase)];
    public string Now => Unsettled.Count > 0 ? "" : Known is { } k ? Texts.F("Now: {0}", k.Value) : Key.Trim().Length > 0 ? Texts.T("Not there yet, is added") : "";

    private string _value = "";
    public string Value { get => _value; set { if (Set(ref _value, value)) Check(); } }

    private bool _isNumber;
    public bool IsNumber { get => _isNumber; set { if (Set(ref _isNumber, value)) Check(); } }

    private string _why = "";
    public string Why { get => _why; set => Set(ref _why, value); }

    // ---------------------------------------------------------------- the entry

    private readonly FixStyle _style;

    public GameFix Fix => new(IsRegistry ? (IsNumber ? FixStyle.Number : FixStyle.Text) : _entries.Count > 0 ? _entries[0].Style : _style is FixStyle.Text or FixStyle.Number ? FixStyle.Ini : _style,
        Plain, IsRegistry || Section.Trim().Length == 0 ? null : Section.Trim(), Key.Trim(), Value.Trim(), Why.ReplaceLineEndings(" ").Trim());

    private void Check()
    {
        Problem = Judge(Fix);
        RaiseAll(nameof(Now), nameof(Problem), nameof(IsReady));
    }

    public bool IsReady => Problem.Length == 0;
    public string Problem { get; private set; } = "";

    /// <summary>What keeps the entry from being saved, or nothing.</summary>
    private string Judge(GameFix fix)
    {
        if (Place.Length == 0) return IsRegistry ? Texts.T("Enter the key of the game, for example HKCU\\Software\\Maker\\Game.") : Texts.T("Choose a file.");
        if (!(fix with { Style = IsRegistry ? FixStyle.Text : FixStyle.Ini, Section = null, Key = "a", Value = "1" }).IsAllowed)
            return IsRegistry ? Texts.T("Only keys of games under HKCU\\Software or HKLM\\SOFTWARE are possible, not those of Windows.")
                : Texts.T("Only settings files (.ini, .cfg, .conf, .ltx, .txt) in the folder of the game or in a subfolder of Documents or AppData are possible.");
        if (fix.Key.Length == 0) return Texts.T("Enter the name of the setting.");
        if (!fix.IsAllowed) return fix.Style == FixStyle.Number ? Texts.T("Enter a whole number.") : Texts.T("This name or value cannot stand in such a file.");
        if (Unsettled is { Count: > 0 } sections) return Texts.F("Choose a section: this name stands in {0}.", string.Join(", ", sections));
        return fix.Look(_exe, _bits).State switch
        {
            FixState.Missing => IsRegistry ? Texts.T("This key is not there.") : Texts.T("This file or section is not there."),
            FixState.Refused => IsRegistry ? Texts.T("This value is of another kind.") : Texts.T("This file does not belong to the game."),
            FixState.Unreadable => Texts.T("This cannot be read at the moment."),
            _ => "",
        };
    }
}
