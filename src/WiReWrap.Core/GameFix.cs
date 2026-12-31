using System.Globalization;
using System.Security;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace WiReWrap.Core;

/// <summary>One value to write: into a settings file, or into the registry ("HKLM\SOFTWARE\…"). Null takes it out.</summary>
public sealed record FixEdit(FixStyle Style, string Target, string? Section, string Key, string? Value)
{
    [JsonIgnore] public bool IsRegistry => Style is FixStyle.Text or FixStyle.Number;
    /// <summary>The same for all edits of one value.</summary>
    [JsonIgnore] public string Where => $"{Target}|{Section}|{Key}".ToUpperInvariant();
    /// <summary>What stands there now.</summary>
    [JsonIgnore] public string? Current => IsRegistry ? GameRegistry.Get(Target, Key, Style) : new SettingsFile(Target).Get(Style, Section, Key);

    /// <summary>Whether the value stands there. What cannot be read does not count.</summary>
    [JsonIgnore]
    public bool IsInPlace
    {
        get
        {
            try { return string.Equals(Current, Value, StringComparison.OrdinalIgnoreCase); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException) { return false; }
        }
    }

    internal bool NeedsAdministrator => IsRegistry ? Target.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase) : !Installer.CanWrite(Path.GetDirectoryName(Target)!);

    /// <summary>With administrator's rights only the game's own files and keys are written, whatever the job says.</summary>
    // (the value may be the game's own from before, in letters that are read here as something else: only a new line or an end of the text is never one)
    internal bool IsAllowedFor(string exe) => GameFix.IsPlain(Key) && Value?.AsSpan().ContainsAny('\r', '\n', '\0') != true
        && (IsRegistry ? GameRegistry.IsAllowed(Regex.Replace(Target, @"^(HKLM\\SOFTWARE)\\WOW6432Node\\", @"$1\", RegexOptions.IgnoreCase))
            : GameFix.IsSettingsFile(Target) && new GameFolders(Path.GetDirectoryName(Path.GetFullPath(exe))!, "", "").Holds(Path.GetFullPath(Target)));

    internal void Write()
    {
        if (IsRegistry)
        {
            GameRegistry.Set(Target, Key, Style, Value);
            return;
        }
        var file = new SettingsFile(Target);
        file.Set(Style, Section, Key, Value);
        file.Save();
    }
}

/// <summary>Values that games keep in the registry.</summary>
public static partial class GameRegistry
{
    /// <summary>Not for games: Windows itself, what starts with it, and programs that everybody has.</summary>
    private static readonly HashSet<string> NotForGames = new(["Microsoft", "Classes", "Policies", "Wow6432Node", "WowAA32Node", "Clients", "RegisteredApplications", "Khronos", "ODBC", "OpenSSH", "Google", "Mozilla", "Chromium"], StringComparer.OrdinalIgnoreCase);

    public static bool IsAllowed(string place) => Place().Match(place) is { Success: true } m && m.Groups["p"].Captures is var parts
        && (!NotForGames.Contains(parts[0].Value) || parts.Count > 2 && $@"{parts[0].Value}\{parts[1].Value}".Equals(@"Microsoft\Microsoft Games", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The key that the game really reads: 32-bit programs have a part of their own in HKLM, and what an old game without
    /// administrator's rights has written there, Windows keeps for the user and shows to the game.
    /// </summary>
    internal static string Resolve(string place, Bits bits, string value)
    {
        if (!place.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase)) return place;
        var path = (bits == Bits.X86 ? @"SOFTWARE\WOW6432Node" : "SOFTWARE") + place[@"HKLM\SOFTWARE".Length..];
        var own = @"HKCU\Software\Classes\VirtualStore\MACHINE\" + path;
        using var key = Open(own);
        return key?.GetValue(value) is not null ? own : @"HKLM\" + path;
    }

    internal static bool Exists(string path)
    {
        using var key = Open(path);
        return key is not null;
    }

    /// <summary>The value as text, or null where there is none of this kind.</summary>
    internal static string? Get(string path, string name, FixStyle style)
    {
        using var key = Open(path);
        return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) switch
        {
            int n when style == FixStyle.Number => ((uint)n).ToString(CultureInfo.InvariantCulture),
            string s when style == FixStyle.Text => s,
            _ => null,
        };
    }

    /// <summary>Whether a value of another kind stands under the name.</summary>
    internal static bool IsOther(string path, string name, FixStyle style)
    {
        using var key = Open(path);
        return key?.GetValue(name) is { } v && !(style == FixStyle.Number ? v is int : v is string);
    }

    /// <summary>Text and number values of a key, to choose from.</summary>
    public static IReadOnlyList<(FixStyle Style, string Key, string Value)> Entries(string place, Bits bits)
    {
        if (!IsAllowed(place)) return [];
        using var key = Open(Resolve(place, bits, ""));
        return [.. from name in key?.GetValueNames() ?? []
                   where name.Length > 0
                   let path = Resolve(place, bits, name)
                   from style in new[] { FixStyle.Text, FixStyle.Number }
                   let value = Get(path, name, style)
                   where value is not null
                   select (style, name, value)];
    }

    internal static void Set(string path, string name, FixStyle style, string? value)
    {
        using var key = Open(path, true) ?? throw new IOException(path);
        if (value is null) key.DeleteValue(name, false);
        else if (style == FixStyle.Number) key.SetValue(name, (int)uint.Parse(value, CultureInfo.InvariantCulture), RegistryValueKind.DWord);
        else key.SetValue(name, value, key.GetValue(name) is not null && key.GetValueKind(name) == RegistryValueKind.ExpandString ? RegistryValueKind.ExpandString : RegistryValueKind.String);
    }

    private static RegistryKey? Open(string path, bool writable = false) =>
        (path.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase) ? Registry.LocalMachine : Registry.CurrentUser).OpenSubKey(path[5..], writable);

    [GeneratedRegex(@"^HK(?:CU|LM)\\Software(?:\\(?<p>[^\\\x00-\x1f]{1,120})){1,8}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Place();
}

public enum FixState
{
    /// <summary>The value stands there.</summary>
    Same,
    /// <summary>Another value stands there, or none.</summary>
    Different,
    /// <summary>The file, its section or the key is not there, often because the game was not started yet.</summary>
    Missing,
    /// <summary>It does not seem to belong to this game, or something of another kind stands there.</summary>
    Refused,
    /// <summary>It cannot be read just now, for example because another program holds it.</summary>
    Unreadable,
}

/// <summary>What was found for a fix. The edit is there only where it can be carried out.</summary>
public sealed record FixLook(FixState State, FixEdit? Edit, string? Now);

/// <summary>A value to change in what a game itself keeps: its settings file or its part of the registry.</summary>
/// <param name="Place">"{exe}\game.ini", with {exe}, {documents}, {roaming}, {local} or {public}; or "HKCU\Software\…".</param>
public sealed partial record GameFix(FixStyle Style, string Place, string? Section, string Key, string Value, string Why = "")
{
    [JsonIgnore] public bool IsRegistry => Style is FixStyle.Text or FixStyle.Number;
    [JsonIgnore] public string Name => IsRegistry ? Place : Path.GetFileName(Place);

    /// <summary>Whether this can stand in the list at all.</summary>
    [JsonIgnore]
    public bool IsAllowed => Key.Length is > 0 and <= 200 && Value.Length <= 500 && Key == Key.Trim() && Value == Value.Trim() && IsPlain(Key + Value + Section) && (IsRegistry
        ? GameRegistry.IsAllowed(Place) && (Style == FixStyle.Text || uint.TryParse(Value, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        // (which code page the game uses is not known)
        : FilePlace().IsMatch(Place) && IsSettingsFile(Place) && (Key + Value + Section).All(char.IsAscii) && Key.IndexOfAny(['=', ';', '"', '[']) < 0
          && Style switch
          {
              FixStyle.Ini => !Value.Contains(';') && Section?.Contains(']') != true && Section != "",
              FixStyle.Cvar => !Value.Contains('"') && !Key.Contains(' ') && Section is null,
              FixStyle.Words => Value.Length > 0 && !Value.Contains(';') && !Key.Contains(' ') && Section is null,
              _ => false,
          });

    /// <summary>Paths and addresses mean something on one computer only, or lead to somebody else's.</summary>
    [JsonIgnore] public bool CanPassOn => IsAllowed && !Elsewhere().IsMatch(Value);

    internal static bool IsPlain(string s) => !s.Any(char.IsControl);

    internal static bool IsSettingsFile(string file) => Path.GetExtension(file).ToLowerInvariant() is ".ini" or ".cfg" or ".conf" or ".ltx" or ".txt"
        // (the wrappers' files have pages of their own, and desktop.ini is the Explorer's)
        && !OptionFile.IsName(Path.GetFileName(file)) && !Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);

    /// <summary>The same for all fixes of one value.</summary>
    [JsonIgnore] public string Where => $"{Place}|{Section}|{Key}".ToUpperInvariant();
    public bool IsSamePlace(GameFix other) => Where == other.Where;

    /// <summary>
    /// For a fix from somebody else: outside the game's folder, the place has to bear a word of the game's title.
    /// </summary>
    public bool IsAbout(IEnumerable<string> titles)
    {
        if (Place.StartsWith(@"{exe}\", StringComparison.Ordinal)) return true;
        var parts = Place.Split('\\')[(IsRegistry ? 2 : 1)..];
        var place = Words(string.Join(' ', IsRegistry ? parts : parts[..^1]));
        return titles.Any(t => Words(t).Overlaps(place));

        static HashSet<string> Words(string s) => [.. Word().Matches(s.ToLowerInvariant()).Select(m => m.Value).Where(w => w is not ("the" or "and" or "for" or "game" or "games" or "files" or "windows" or "microsoft" or "software" or "edition" or "der" or "die" or "das"))];
    }

    public FixLook Look(string exe, Bits bits) => Look(GameFolders.Of(exe), bits);

    internal FixLook Look(GameFolders folders, Bits bits)
    {
        try
        {
            if (!IsAllowed) return new(FixState.Refused, null, null);
            string target;
            if (IsRegistry)
            {
                target = GameRegistry.Resolve(Place, bits, Key);
                if (!GameRegistry.Exists(target)) return new(FixState.Missing, null, null);
                if (GameRegistry.IsOther(target, Key, Style)) return new(FixState.Refused, null, null);
            }
            else
            {
                if (folders.Expand(Place) is not { } file || !File.Exists(file)) return new(FixState.Missing, null, null);
                // (out of the program's folder, but not out of the game's)
                if (Place.Contains(@"\..\") && !folders.Holds(Path.GetFullPath(folders.Exe + Place["{exe}".Length..]))) return new(FixState.Refused, null, null);
                target = file;
                if (!new SettingsFile(target).CanHold(Style, Section, Key)) return new(FixState.Missing, null, null);
            }
            var edit = new FixEdit(Style, target, Section, Key, Value);
            var now = edit.Current;
            return new(string.Equals(now, Value, StringComparison.OrdinalIgnoreCase) ? FixState.Same : FixState.Different, edit, now);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
        {
            ErrorLog.Note(e, "Looking at a game's settings");
            return new(FixState.Unreadable, null, null);
        }
    }

    // (outside the game's folder, a file directly in Documents or AppData belongs to nobody)
    [GeneratedRegex(@"^(?:\{exe\}(?:\\\.\.){0,2}|\{(?:roaming|local|documents|public)\}\\(?!\.)[^\\/:*?""<>|\x00-\x1f]*[^\\/:*?""<>|\x00-\x1f. ])(?:\\(?!\.\.?\\)[^\\/:*?""<>|\x00-\x1f]*[^\\/:*?""<>|\x00-\x1f. ])+$")] private static partial Regex FilePlace();
    [GeneratedRegex(@"[A-Za-z]:[\\/]|\\\\|//|\.\.[\\/]|%\w+%")] private static partial Regex Elsewhere();
    [GeneratedRegex(@"[\p{L}\p{N}]{3,}")] private static partial Regex Word();
}

/// <summary>A fix that was carried out, with what stood there before (null: nothing).</summary>
/// <param name="IsLast">It came with the last change to the game.</param>
public sealed record AppliedFix(string Exe, GameFix Fix, FixEdit Edit, string? Before, bool IsLast)
{
    /// <summary>
    /// The others, once these are gone. Where another program of the game has put its value over one of them, what the
    /// game had at first is handed on to it, or nobody would know it any more.
    /// </summary>
    public static IReadOnlyList<AppliedFix> Without(IEnumerable<AppliedFix> all, IReadOnlyList<AppliedFix> gone) => gone.Aggregate(all.Except(gone).ToList(), (rest, g) =>
        [.. rest.Select(f => f.Edit.Where == g.Edit.Where && string.Equals(f.Before, g.Fix.Value, StringComparison.OrdinalIgnoreCase) ? f with { Before = g.Before } : f)]);
}

/// <summary>What the user has written down for a game.</summary>
public sealed record OwnGame(string Note, IReadOnlyList<GameFix> Fixes)
{
    public static readonly OwnGame Empty = new("", []);
}

/// <summary>What is to be remembered from now on, what no longer, and what of the latter was taken back by this change.</summary>
public sealed record FixResult(IReadOnlyList<AppliedFix> Added, IReadOnlyList<AppliedFix> Gone, IReadOnlyList<AppliedFix> TakenBack)
{
    public static readonly FixResult None = new([], [], []);
    public bool IsEmpty => Added.Count + Gone.Count == 0;
}

/// <summary>Carries fixes out and takes others back. What was changed again since then stays as it is.</summary>
public sealed class FixChange
{
    private readonly List<AppliedFix> _added = [];
    private readonly IReadOnlyList<AppliedFix> _off, _wereInPlace;

    public IReadOnlyList<FixEdit> Edits { get; }

    /// <param name="again">Taken back earlier, to be carried out again where the same still stands there as before.</param>
    public FixChange(string exe, Bits bits, IEnumerable<GameFix> on, IReadOnlyList<AppliedFix> off, IReadOnlyList<AppliedFix>? again = null)
    {
        _off = off;
        _wereInPlace = [.. off.Where(a => a.Edit.IsInPlace)];
        var back = _wereInPlace.ToDictionary(a => a.Edit.Where, a => a.Edit with { Value = a.Before });
        foreach (var (fix, earlier) in on.Select(f => (f, (AppliedFix?)null)).Concat((again ?? []).Select(a => (a.Fix, (AppliedFix?)a))))
        {
            if (fix.Look(exe, bits) is not { Edit: { } edit } look) continue;
            var before = back.TryGetValue(edit.Where, out var b) ? b.Value : look.Now;
            if (string.Equals(before, fix.Value, StringComparison.OrdinalIgnoreCase) || earlier is not null && before != earlier.Before) continue;
            back.Remove(edit.Where);
            _added.Add(new(exe, fix, edit, before, true));
        }
        Edits = [.. back.Values, .. _added.Select(a => a.Edit)];
    }

    /// <summary>What came of it: judged by what stands there, even if something went wrong on the way.</summary>
    public FixResult Settle() => new([.. _added.Where(a => a.Edit.IsInPlace)], [.. _off.Where(a => !a.Edit.IsInPlace)], [.. _wereInPlace.Where(a => !a.Edit.IsInPlace)]);
}
