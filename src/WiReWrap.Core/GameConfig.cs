using System.Text;
using System.Text.RegularExpressions;

namespace WiReWrap.Core;

/// <summary>Where games keep their settings.</summary>
public sealed record GameFolders(string Exe, string Roaming, string PublicDocuments)
{
    public static GameFolders Of(string exe) => new(Path.GetDirectoryName(exe)!,
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments));

    internal string Expand(string place) => Path.GetFullPath(place.Replace("{exe}", Exe).Replace("{roaming}", Roaming).Replace("{public}", PublicDocuments));
}

/// <summary>
/// The switch for EAX in a game's own settings file. Only a line that is already there is changed, and nothing else
/// in the file: a game that writes its settings differently than expected is left alone.
/// </summary>
public sealed partial class EaxSwitch
{
    private enum Style { Ini, Cvar, Words }

    /// <summary>A null Off stays as it is when EAX is turned off.</summary>
    private sealed record Setting(string Key, string On, string? Off);

    /// <param name="Games">Names in the game list, or null for every game with such a file.</param>
    private sealed record Rule(string[]? Games, string[] Places, Style Style, string? Section, params Setting[] Settings);

    private static readonly Rule[] Rules =
    [
        // Unreal Engine 2 and 1
        new(null, [@"{exe}\*.ini"], Style.Ini, "ALAudio.ALAudioSubsystem", new Setting("UseEAX", "True", "False"), new Setting("Use3DSound", "True", null)),
        new(null, [@"{exe}\*.ini"], Style.Ini, "Galaxy.GalaxyAudioSubsystem", new Setting("Use3dHardware", "True", "False"), new Setting("UseReverb", "True", null)),
        // id Tech 4: Doom 3, Quake 4, Prey
        new(null, [@"{exe}\base\*.cfg", @"{exe}\d3xp\*.cfg", @"{exe}\q4base\*.cfg"], Style.Cvar, null, new Setting("s_useEAXReverb", "1", "0"), new Setting("s_useOpenAL", "1", null)),
        new(["Star Wars Jedi Knight II: Jedi Outcast", "Star Wars Jedi Knight: Jedi Academy"], [@"{exe}\base\*.cfg"], Style.Cvar, null, new Setting("s_UseOpenAL", "1", "0")),
        new(["Star Wars: Knights of the Old Republic", "Star Wars: Knights of the Old Republic 2"], [@"{exe}\swkotor.ini", @"{exe}\swkotor2.ini"], Style.Ini, "Sound Options", new Setting("EAX", "3", "0")),
        new(["Battle for Middle-earth 2: The Rise of the Witch-king"], [@"{roaming}\My Rise of the Witch-king Files\Options.ini"], Style.Ini, null, new Setting("UseEAX3", "yes", "no")),
        new(["Battle for Middle Earth 2"], [@"{roaming}\My Battle for Middle-earth II Files\Options.ini", @"{roaming}\My Battle for Middle-earth(tm) II Files\Options.ini"], Style.Ini, null, new Setting("UseEAX3", "yes", "no")),
        new(["Battle for Middle-earth"], [@"{roaming}\My Battle for Middle-earth Files\Options.ini"], Style.Ini, null, new Setting("UseEAX3", "yes", "no")),
        new(["Spider-Man 2: The Game"], [@"{exe}\Webhead.ini"], Style.Ini, null, new Setting("UseEAX", "True", "False")),
        new(["The Matrix: Path of Neo"], [@"{exe}\MatrixConfig.ini"], Style.Ini, null, new Setting("EAX_ENABLED", "1", "0")),
        new(["S.T.A.L.K.E.R.: Shadow of Chernobyl"], [@"{public}\STALKER-SHOC\user.ltx", @"{exe}\..\_appdata_\user.ltx"], Style.Words, null, new Setting("snd_efx", "on", "off")),
        new(["S.T.A.L.K.E.R.: Clear Sky"], [@"{public}\STALKER-STCS\user.ltx", @"{exe}\..\_appdata_\user.ltx"], Style.Words, null, new Setting("snd_efx", "on", "off")),
        new(["S.T.A.L.K.E.R.: Call of Pripyat"], [@"{public}\S.T.A.L.K.E.R. - Call of Pripyat\user.ltx", @"{exe}\..\_appdata_\user.ltx"], Style.Words, null, new Setting("snd_efx", "on", "off")),
    ];

    private readonly Rule _rule;
    public string File { get; }
    public bool IsOn { get; }

    private EaxSwitch(Rule rule, string file, bool isOn) => (_rule, File, IsOn) = (rule, file, isOn);

    /// <summary>The switch of a game, or null where none is known or its file is not there (often before the first start).</summary>
    public static EaxSwitch? Find(string exe, GameInfo? info) => Find(GameFolders.Of(exe), Path.GetFileNameWithoutExtension(exe), info);

    internal static EaxSwitch? Find(GameFolders folders, string exeName, GameInfo? info)
    {
        foreach (var rule in Rules.Where(r => r.Games is null || r.Games.Contains(info?.Name)))
            foreach (var place in rule.Places)
            {
                var full = folders.Expand(place);
                var dir = Path.GetDirectoryName(full)!;
                if (!Directory.Exists(dir)) continue;
                try
                {
                    var files = Directory.EnumerateFiles(dir, Path.GetFileName(full))
                        // Default.ini, DefUser.ini and the like are templates
                        .Where(f => !Path.GetFileName(f).StartsWith("Def", StringComparison.OrdinalIgnoreCase) && new FileInfo(f).Length < 4 << 20)
                        .OrderByDescending(f => Path.GetFileNameWithoutExtension(f).Equals(exeName, StringComparison.OrdinalIgnoreCase));
                    foreach (var f in files)
                        if (State(rule, Read(f).Text) is { } on) return new EaxSwitch(rule, f, on);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorLog.Note(e, "Looking for the EAX switch"); }
            }
        return null;
    }

    private static bool? State(Rule rule, string text)
    {
        var values = rule.Settings.Select(s => (Setting: s, Value: Locate(text, rule, s.Key)?.Value)).ToList();
        // the switch itself must be there; what goes with it counts only where it is
        if (values[0].Value is null) return null;
        return values.All(v => v.Value is null || (v.Setting.Off is { } off ? !v.Value.Equals(off, StringComparison.OrdinalIgnoreCase) : v.Value.Equals(v.Setting.On, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Changes the file and returns the values it had, for <see cref="Restore"/>.</summary>
    public Dictionary<string, string> Turn(bool on)
    {
        var text = Read(File).Text;
        var before = new Dictionary<string, string>();
        var after = new Dictionary<string, string>();
        foreach (var s in _rule.Settings)
        {
            if (Locate(text, _rule, s.Key) is not { } at || (on ? s.On : s.Off) is not { } value) continue;
            // (EAX=2 is on already)
            if (on && s.Off is not null && !at.Value.Equals(s.Off, StringComparison.OrdinalIgnoreCase)) continue;
            before[s.Key] = at.Value;
            after[s.Key] = value;
        }
        if (after.Count > 0) Elevation.EditConfig(new ConfigEdit(File, after));
        return before;
    }

    /// <summary>Puts back what <see cref="Turn"/> has changed, except where it was changed again since.</summary>
    public void Restore(IReadOnlyDictionary<string, string> before)
    {
        var text = Read(File).Text;
        var values = _rule.Settings.Where(s => before.ContainsKey(s.Key) && Locate(text, _rule, s.Key)?.Value == s.On).ToDictionary(s => s.Key, s => before[s.Key]);
        if (values.Count > 0) Elevation.EditConfig(new ConfigEdit(File, values));
    }

    /// <summary>Writes the values. This also runs with administrator's rights, so it takes only what the rules know.</summary>
    internal static void Write(ConfigEdit edit)
    {
        var name = Path.GetFileName(edit.File);
        var (text, encoding, bom) = Read(edit.File);
        var rule = Rules.FirstOrDefault(r => r.Places.Any(p => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(Path.GetFileName(p), name))
                                             && edit.Values.Keys.All(k => r.Settings.Any(s => s.Key == k)) && State(r, text) is not null);
        if (rule is null || edit.Values.Values.Any(v => !PlainValue().IsMatch(v))) throw new UserException(Texts.T("Unexpected file."));
        foreach (var (key, value) in edit.Values)
            if (Locate(text, rule, key) is { } at) text = string.Concat(text.AsSpan(0, at.Index), value, text.AsSpan(at.Index + at.Value.Length));
        System.IO.File.WriteAllBytes(edit.File, [.. bom, .. encoding.GetBytes(text)]);
    }

    private static (int Index, string Value)? Locate(string text, Rule rule, string key)
    {
        var (from, to) = (0, text.Length);
        if (rule.Section is not null)
        {
            var head = Regex.Match(text, $@"^[ \t]*\[{Regex.Escape(rule.Section)}\]", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            if (!head.Success) return null;
            from = head.Index + head.Length;
            var next = Regex.Match(text[from..], @"^[ \t]*\[", RegexOptions.Multiline);
            if (next.Success) to = from + next.Index;
        }
        var k = Regex.Escape(key);
        var pattern = rule.Style switch
        {
            Style.Ini => $@"^[ \t]*{k}[ \t]*=[ \t]*(?<v>[^\s;]*)",
            Style.Cvar => $@"^[ \t]*seta?[ \t]+{k}[ \t]+""(?<v>[^""\r\n]*)""",
            _ => $@"^[ \t]*{k}[ \t]+(?<v>\S+)",
        };
        var m = Regex.Match(text[from..to], pattern, RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return m.Success ? (from + m.Groups["v"].Index, m.Groups["v"].Value) : null;
    }

    // Latin-1 gives every byte back as it was, whatever code page the game uses
    private static (string Text, Encoding Encoding, byte[] Bom) Read(string file)
    {
        var b = FileMarks.ReadAll(file) ?? throw new IOException(file);
        return b is [0xFF, 0xFE, ..] ? (Encoding.Unicode.GetString(b, 2, b.Length - 2), Encoding.Unicode, [0xFF, 0xFE]) : (Encoding.Latin1.GetString(b), Encoding.Latin1, []);
    }

    [GeneratedRegex(@"^\w{0,8}$")] private static partial Regex PlainValue();
}
