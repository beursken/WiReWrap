using System.Text;

namespace WiReWrap.Core;

/// <summary>An ini file edited line by line: comments, order and unknown keys stay as they are.</summary>
public sealed class IniFile
{
    private readonly List<string> _lines;
    private readonly StringComparison _cmp;
    private readonly Encoding _encoding;
    private readonly bool _alsoft;

    private IniFile(IEnumerable<string> lines, bool ignoreCase, Encoding encoding, bool alsoft)
    {
        _alsoft = alsoft;
        _lines = [.. lines];
        _cmp = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        _encoding = encoding;
    }

    /// <summary>The system's ANSI code page: reAL reads its paths in it.</summary>
    public static Encoding Ansi { get; } = GetAnsi();
    public static Encoding Utf8 { get; } = new UTF8Encoding(false);

    private static Encoding GetAnsi()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(0);
    }

    /// <param name="alsoft">
    /// Whether to read as OpenAL Soft does: “#” also begins a comment behind a value, a value may stand in quotes, and
    /// "general" is written in any case (its own settings program writes "[General]") or left out above the first section.
    /// </param>
    public static IniFile Parse(string text, bool ignoreCase, Encoding? encoding = null, bool alsoft = false) =>
        new(text.Length == 0 ? [] : text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'), ignoreCase, encoding ?? Utf8, alsoft);

    public static IniFile Load(string path, bool ignoreCase, Encoding encoding, bool alsoft = false)
    {
        if (!File.Exists(path)) return Parse("", ignoreCase, encoding, alsoft);
        var bytes = File.ReadAllBytes(path);
        var text = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])
            ? Utf8.GetString(bytes, 3, bytes.Length - 3)
            : encoding.GetString(bytes);
        return Parse(text, ignoreCase, encoding, alsoft);
    }

    /// <summary>
    /// The last value of a key, as both programs take it. Keys above the first section count as
    /// <paramref name="section"/> when <paramref name="headless"/> is set.
    /// </summary>
    public string? Get(string section, string key, bool headless = false)
    {
        string? found = null;
        foreach (var (i, sec) in Walk())
            if (InSection(sec, section, headless) && TryKey(_lines[i], out var k, out var v) && k.Equals(key, _cmp))
                found = v;
        return found;
    }

    /// <summary>Sets a key; null removes it. A comment behind it stays.</summary>
    public void Set(string section, string key, string? value, bool headless = false)
    {
        var hits = Walk().Where(x => InSection(x.Section, section, headless)
                                     && TryKey(_lines[x.Index], out var k, out _) && k.Equals(key, _cmp))
                         .Select(x => x.Index).ToList();
        if (value is null)
        {
            for (var i = hits.Count - 1; i >= 0; i--)
                if (CommentOf(_lines[hits[i]]).TrimStart() is { Length: > 0 } comment) _lines[hits[i]] = comment;
                else _lines.RemoveAt(hits[i]);
            return;
        }
        var line = $"{key}={value}";
        if (hits.Count > 0)
        {
            _lines[hits[^1]] = line + CommentOf(_lines[hits[^1]]);
            return;
        }
        var last = -1;
        foreach (var (i, sec) in Walk(includeHeaders: true))
            if (sec is not null && InSection(sec, section, headless) && _lines[i].Trim().Length > 0) last = i;
        if (last >= 0)
        {
            _lines.Insert(last + 1, line);
            return;
        }
        if (_lines.Count > 0 && _lines[^1].Trim().Length > 0) _lines.Add("");
        _lines.Add($"[{section}]");
        _lines.Add(line);
    }

    public override string ToString() => _lines.Count == 0 ? "" : string.Join("\r\n", _lines) + "\r\n";

    public byte[] ToBytes() => _encoding.GetBytes(ToString());

    private bool InSection(string? actual, string wanted, bool headless) =>
        _alsoft && wanted == "general" ? actual is null || actual.Equals(wanted, StringComparison.OrdinalIgnoreCase)
            : actual is null ? headless : actual.Equals(wanted, _cmp);

    private IEnumerable<(int Index, string? Section)> Walk(bool includeHeaders = false)
    {
        string? section = null;
        for (var i = 0; i < _lines.Count; i++)
        {
            var t = _lines[i].Trim();
            if (t.StartsWith('['))
            {
                var end = t.IndexOf(']');
                section = end < 0 ? t[1..] : t[1..end];
                if (!includeHeaders) continue;
            }
            yield return (i, section);
        }
    }

    /// <summary>The comment behind a value, with the space before it.</summary>
    private string CommentOf(string line) =>
        _alsoft && line.IndexOf('#') is >= 0 and var at ? line[line[..at].TrimEnd().Length..] : "";

    private bool TryKey(string line, out string key, out string value)
    {
        key = value = "";
        var t = line[..^CommentOf(line).Length].Trim();
        if (t.Length == 0 || t[0] is ';' or '#' or '[') return false;
        var eq = t.IndexOf('=');
        if (eq <= 0) return false;
        key = t[..eq].Trim();
        value = t[(eq + 1)..].Trim();
        if (_alsoft && value.Length > 1 && value[0] is '"' or '\'' && value[^1] == value[0]) value = value[1..^1];
        return true;
    }
}
