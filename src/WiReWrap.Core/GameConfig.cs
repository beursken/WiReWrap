using System.Text;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>Where games keep their settings. A folder that is not known stays empty.</summary>
public sealed record GameFolders(string Exe, string Roaming, string PublicDocuments, string Documents = "", string Local = "")
{
    public static GameFolders Of(string exe)
    {
        static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
        return new(Path.GetDirectoryName(exe)!, Folder(Environment.SpecialFolder.ApplicationData), Folder(Environment.SpecialFolder.CommonDocuments),
            Folder(Environment.SpecialFolder.MyDocuments), Folder(Environment.SpecialFolder.LocalApplicationData));
    }

    private (string Name, string Folder)[] Known => [("{exe}", Exe), ("{roaming}", Roaming), ("{local}", Local), ("{documents}", Documents), ("{public}", PublicDocuments)];

    /// <summary>The file at such a place, or null where its folder is not known.</summary>
    public string? Expand(string place)
    {
        var (name, folder) = Known.FirstOrDefault(k => place.StartsWith(k.Name + "\\", StringComparison.Ordinal));
        if (string.IsNullOrEmpty(folder)) return null;
        var file = Path.GetFullPath(folder + place[name.Length..]);
        // (what an old game without administrator's rights has written into Program Files, Windows keeps here and shows to the game)
        return Local.Length > 0 && name == "{exe}" && GuardedFolder.Stand(file, Local) is { } own && File.Exists(own) ? own : file;
    }

    /// <summary>The place of a file, in words that hold on other computers as well, or null if it lies elsewhere.</summary>
    public string? PlaceOf(string file)
    {
        file = Path.GetFullPath(file);
        foreach (var (name, folder) in Known.Where(k => k.Folder.Length > 0).OrderByDescending(k => k.Folder.Length))
            if (file.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) return name + file[folder.Length..];
        return Holds(file) ? @"{exe}\" + Path.GetRelativePath(Exe, file) : null;
    }

    /// <summary>Names of folders that hold many games or programs.</summary>
    internal static readonly HashSet<string> Shared = new(["Program Files", "Program Files (x86)", "Programme", "common", "Games", "GOG Games", "Epic Games", "EA Games", "Origin Games", "XboxGames", "Spiele", "Users"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the file belongs to the game: it is in the program's folder or, for programs in System or Bin\Win32, up to two above. Of a drive, only what lies beside the program.</summary>
    internal bool Holds(string file)
    {
        var dir = new DirectoryInfo(Exe);
        if (dir.Parent is null) return dir.FullName.Equals(Path.GetDirectoryName(file), StringComparison.OrdinalIgnoreCase);
        for (var up = 0; up <= 2 && dir is { Parent: not null } && (up == 0 || !GameScanner.IsShared(dir.FullName)); up++, dir = dir.Parent)
            if (file.StartsWith(dir.FullName + "\\", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

public enum FixStyle
{
    /// <summary>Key=Value, in a section or not.</summary>
    Ini,
    /// <summary>seta Key "Value"</summary>
    Cvar,
    /// <summary>Key Value</summary>
    Words,
    /// <summary>A text in the registry.</summary>
    Text,
    /// <summary>A number (DWORD) in the registry.</summary>
    Number,
}

/// <summary>A game's settings file. Everything but the value that is changed stays as it is, to the byte.</summary>
public sealed class SettingsFile
{
    internal const long MaxSize = 4 << 20;

    // Latin-1 gives every byte back as it was, whatever code page the game uses
    private readonly Encoding _encoding = Encoding.Latin1;
    private readonly byte[] _bom = [];
    private readonly string _file;
    private string _text;

    public SettingsFile(string file)
    {
        if (new FileInfo(file).Length > MaxSize || FileMarks.ReadAll(file) is not { } b) throw new IOException(file);
        _file = file;
        if (b is [0xFF, 0xFE, ..]) (_encoding, _bom) = (Encoding.Unicode, [0xFF, 0xFE]);
        else if (b is [0xEF, 0xBB, 0xBF, ..]) _bom = [0xEF, 0xBB, 0xBF];
        _text = _encoding.GetString(b, _bom.Length, b.Length - _bom.Length);
    }

    public string? Get(FixStyle style, string? section, string key) => Find(style, section, key) is { } m ? m.Groups["v"].Value : null;

    /// <summary>Whether the value has a place here. A new line without a section has none in a file that is divided into sections.</summary>
    public bool CanHold(FixStyle style, string? section, string key) =>
        Get(style, section, key) is not null || (section is null ? style != FixStyle.Ini || !Regex.IsMatch(_text, @"^[ \t]*\[", RegexOptions.Multiline) : Head(section).Success);

    /// <summary>Changes the value, adds its line where there is none, or takes the line out (null).</summary>
    public void Set(FixStyle style, string? section, string key, string? value)
    {
        if (Find(style, section, key) is { } m)
        {
            var v = m.Groups["v"];
            if (value is not null)
            {
                _text = string.Concat(_text.AsSpan(0, v.Index), value, _text.AsSpan(v.Index + v.Length));
                return;
            }
            var (from, to) = (m.Index, _text.IndexOf('\n', m.Index) + 1);
            // (the last line has no end of its own: the one before it goes)
            if (to == 0) (from, to) = (from - (from > 1 && _text[from - 2] == '\r' ? 2 : Math.Min(from, 1)), _text.Length);
            _text = _text.Remove(from, to - from);
        }
        else if (value is not null)
        {
            var end = _text.Contains("\r\n") || !_text.Contains('\n') ? "\r\n" : "\n";
            var line = style switch { FixStyle.Ini => $"{key}={value}", FixStyle.Cvar => $"seta {key} \"{value}\"", _ => $"{key} {value}" };
            var at = style != FixStyle.Ini ? _text.Length : section is null ? 0
                : Head(section) is { Success: true } h ? (_text.IndexOf('\n', h.Index) is >= 0 and var n ? n + 1 : _text.Length) : throw new IOException(section);
            _text = _text.Insert(at, at == 0 || _text[at - 1] == '\n' ? line + end : end + line);
        }
    }

    public void Save()
    {
        var info = new FileInfo(_file);
        // (settings copied from a disc often are read-only)
        var locked = info.IsReadOnly;
        if (locked) info.IsReadOnly = false;
        try { File.WriteAllBytes(_file, [.. _bom, .. _encoding.GetBytes(_text)]); }
        finally { if (locked) info.IsReadOnly = true; }
    }

    /// <summary>All entries, to choose from.</summary>
    public IReadOnlyList<(FixStyle Style, string? Section, string Key, string Value)> Entries()
    {
        var list = new List<(FixStyle, string?, string, string)>();
        string? section = null;
        // (what is longer is no setting. A file made for it would keep patterns that go back busy for minutes)
        const RegexOptions Linear = RegexOptions.NonBacktracking;
        foreach (var line in _text.Split('\n').Where(l => l.Length <= 2000))
        {
            if (Regex.Match(line, @"^[ \t]*\[([^\]\r]+)\]", Linear) is { Success: true } h) section = h.Groups[1].Value;
            else if (Regex.Match(line, @"^[ \t]*seta?[ \t]+(\S+)[ \t]+""([^""]*)""", Linear) is { Success: true } c) list.Add((FixStyle.Cvar, null, c.Groups[1].Value, c.Groups[2].Value));
            else if (Regex.Match(line, @"^[ \t]*([^\s=;#/""][^=;""\r]*?)[ \t]*=[ \t]*([^;\r]*?)[ \t]*(;.*)?\r?$", Linear) is { Success: true } i) list.Add((FixStyle.Ini, section, i.Groups[1].Value, i.Groups[2].Value));
            else if (Regex.Match(line, @"^[ \t]*(\w+)[ \t]+([^;\r=""]*[^;\r="" \t])[ \t]*(;.*)?\r?$", Linear) is { Success: true } w) list.Add((FixStyle.Words, null, w.Groups[1].Value, w.Groups[2].Value));
        }
        // (one file is written in one way: anything else in it is chance)
        var style = list.GroupBy(e => e.Item1).MaxBy(g => g.Count())?.Key;
        return [.. list.Where(e => e.Item1 == style)];
    }

    private Match Head(string section) => Regex.Match(_text, $@"^[ \t]*\[{Regex.Escape(section)}\]", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private Match? Find(FixStyle style, string? section, string key)
    {
        var (from, to) = (0, _text.Length);
        if (section is not null)
        {
            var head = Head(section);
            if (!head.Success) return null;
            from = head.Index + head.Length;
            var next = new Regex(@"^[ \t]*\[", RegexOptions.Multiline).Match(_text, from);
            if (next.Success) to = next.Index;
        }
        var k = Regex.Escape(key);
        const string Rest = @"(?<v>[^;\r\n]*?)[ \t]*(?:;[^\r\n]*)?\r?$";
        var m = new Regex(style switch
        {
            FixStyle.Ini => $@"^[ \t]*{k}[ \t]*=[ \t]*{Rest}",
            FixStyle.Cvar => $@"^[ \t]*seta?[ \t]+{k}[ \t]+""(?<v>[^""\r\n]*)""",
            _ => $@"^[ \t]*{k}[ \t]+(?=[^\s;]){Rest}",
        }, RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
        try { return m.Match(_text, from) is { Success: true } hit && hit.Index < to ? hit : null; }
        catch (RegexMatchTimeoutException e) { throw new IOException(_file, e); }
    }
}

/// <summary>A rule of the list: how a game says in its own settings file that it uses EAX.</summary>
/// <param name="Games">Names in the game list, or null for every game with such a file.</param>
/// <param name="Settings">The switch itself, then what goes with it.</param>
public sealed record EaxRule(string[]? Games, string[] Places, FixStyle Style, string? Section, EaxSetting[] Settings);

/// <summary>A null Off stays as it is when EAX is turned off.</summary>
public sealed record EaxSetting(string Key, string On, string? Off);

/// <summary>
/// The switch for EAX in a game's own settings file. Only a line that is already there is changed, and nothing else
/// in the file: a game that writes its settings differently than expected is left alone.
/// </summary>
public sealed class EaxSwitch
{
    private readonly GameFolders _folders;
    private readonly EaxRule _rule;
    public string File { get; }
    public bool IsOn { get; }

    private EaxSwitch(GameFolders folders, EaxRule rule, string file, bool isOn) => (_folders, _rule, File, IsOn) = (folders, rule, file, isOn);

    /// <summary>The switch of a game, or null where none is known or its file is not there (often before the first start).</summary>
    public static EaxSwitch? Find(string exe, GameInfo? info) => Find(GameFolders.Of(exe), Path.GetFileNameWithoutExtension(exe), info);

    internal static EaxSwitch? Find(GameFolders folders, string exeName, GameInfo? info)
    {
        foreach (var rule in Recommendation.EaxRules.Where(r => r.Games is null || r.Games.Contains(info?.Name)))
            foreach (var place in rule.Places)
            {
                if (folders.Expand(place) is not { } full || Path.GetDirectoryName(full) is not { } dir) continue;
                // (what the game sees in place of a file of its own goes first)
                var dirs = new[] { place.StartsWith("{exe}", StringComparison.Ordinal) && folders.Local.Length > 0 ? GuardedFolder.Stand(dir, folders.Local) : null, dir }.OfType<string>().Where(Directory.Exists).ToList();
                try
                {
                    var files = dirs.SelectMany(d => Directory.EnumerateFiles(d, Path.GetFileName(full))).DistinctBy(f => Path.GetFileName(f).ToUpperInvariant())
                        // Default.ini, DefUser.ini and the like are templates
                        .Where(f => !Path.GetFileName(f).StartsWith("Def", StringComparison.OrdinalIgnoreCase) && new FileInfo(f).Length <= SettingsFile.MaxSize)
                        .OrderByDescending(f => Path.GetFileNameWithoutExtension(f).Equals(exeName, StringComparison.OrdinalIgnoreCase));
                    foreach (var f in files)
                        if (State(rule, new SettingsFile(f)) is { } on) return new EaxSwitch(folders, rule, f, on);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Looking for the EAX switch"); }
            }
        return null;
    }

    private static bool? State(EaxRule rule, SettingsFile file)
    {
        var values = rule.Settings.Select(s => (Setting: s, Value: file.Get(rule.Style, rule.Section, s.Key))).ToList();
        // the switch itself must be there; what goes with it counts only where it is
        if (values[0].Value is null) return null;
        return values.All(v => v.Value is null || (v.Setting.Off is { } off ? !v.Value.Equals(off, StringComparison.OrdinalIgnoreCase) : v.Value.Equals(v.Setting.On, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>What has to be changed for it, with the values that stand there now, for <see cref="Restoring"/>.</summary>
    public (IReadOnlyList<FixEdit> Edits, Dictionary<string, string> Before) Turning(bool on)
    {
        var file = new SettingsFile(File);
        var before = new Dictionary<string, string>();
        var edits = new List<FixEdit>();
        foreach (var s in _rule.Settings)
        {
            if (file.Get(_rule.Style, _rule.Section, s.Key) is not { } now || (on ? s.On : s.Off) is not { } value) continue;
            // (EAX=2 is on already)
            if (on && s.Off is not null && !now.Equals(s.Off, StringComparison.OrdinalIgnoreCase)) continue;
            before[s.Key] = now;
            edits.Add(Edit(s.Key, value));
        }
        return (edits, before);
    }

    /// <summary>What puts back the values from before, except where they were changed again since.</summary>
    public IReadOnlyList<FixEdit> Restoring(IReadOnlyDictionary<string, string> before)
    {
        var file = new SettingsFile(File);
        return [.. _rule.Settings.Where(s => before.ContainsKey(s.Key) && string.Equals(file.Get(_rule.Style, _rule.Section, s.Key), s.On, StringComparison.OrdinalIgnoreCase)).Select(s => Edit(s.Key, before[s.Key]))];
    }

    /// <summary>Changes the file by itself.</summary>
    public void Turn(bool on) => Elevation.Edit(_folders.Exe, Turning(on).Edits);

    private FixEdit Edit(string key, string value) => new(_rule.Style, File, _rule.Section, key, value);
}
