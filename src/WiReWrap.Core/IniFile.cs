using System.Text;

namespace WiReWrap.Core;

/// <summary>An ini file edited line by line: comments, order and unknown keys stay as they are.</summary>
public sealed class IniFile
{
    private readonly List<string> _lines;
    private readonly StringComparison _cmp;
    private readonly Encoding _encoding;
    private readonly char? _comment;

    private IniFile(IEnumerable<string> lines, bool ignoreCase, Encoding encoding, char? comment)
    {
        _comment = comment;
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

    /// <param name="comment">What begins a comment behind a value as well, where the program that reads the file has such comments.</param>
    public static IniFile Parse(string text, bool ignoreCase, Encoding? encoding = null, char? comment = null) =>
        new(text.Length == 0 ? [] : text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n'), ignoreCase, encoding ?? Utf8, comment);

    public static IniFile Load(string path, bool ignoreCase, Encoding encoding, char? comment = null)
    {
        if (!File.Exists(path)) return Parse("", ignoreCase, encoding, comment);
        var bytes = File.ReadAllBytes(path);
        var text = bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])
            ? Utf8.GetString(bytes, 3, bytes.Length - 3)
            : encoding.GetString(bytes);
        return Parse(text, ignoreCase, encoding, comment);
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
            if (sec is not null && sec.Equals(section, _cmp) && _lines[i].Trim().Length > 0) last = i;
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
        actual is null ? headless : actual.Equals(wanted, _cmp);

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
        _comment is { } c && line.IndexOf(c) is >= 0 and var at ? line[line[..at].TrimEnd().Length..] : "";

    private bool TryKey(string line, out string key, out string value)
    {
        key = value = "";
        var t = line[..^CommentOf(line).Length].Trim();
        if (t.Length == 0 || t[0] is ';' or '#' or '[') return false;
        var eq = t.IndexOf('=');
        if (eq <= 0) return false;
        key = t[..eq].Trim();
        value = t[(eq + 1)..].Trim();
        return true;
    }
}
