using System.Text;

namespace WiReWrap.Core;

/// <summary>An ini file edited line by line: comments, order and unknown keys stay as they are.</summary>
public sealed class IniFile
{
    private readonly List<string> _lines;
    private readonly StringComparison _cmp;
    private readonly Encoding _encoding;
    private readonly bool _alsoft;
    private bool _wasUnicode;
    /// <summary>Lines that are not in the encoding of the file, with the bytes they stand there with.</summary>
    private Dictionary<string, byte[]> _odd = [];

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
        // (an editor may have saved it as Unicode, with a mark in front)
        var (saved, mark) = bytes switch
        {
            [0xEF, 0xBB, 0xBF, ..] => (Utf8, 3),
            [0xFF, 0xFE, ..] => (Encoding.Unicode, 2),
            [0xFE, 0xFF, ..] => (Encoding.BigEndianUnicode, 2),
            _ => (encoding, 0),
        };
        var odd = new Dictionary<string, byte[]>();
        var ini = Parse(mark == 0 && encoding.CodePage == Utf8.CodePage ? Decode(bytes, odd) : saved.GetString(bytes, mark, bytes.Length - mark), ignoreCase, encoding, alsoft);
        ini._wasUnicode = mark > 0;
        ini._odd = odd;
        return ini;
    }

    /// <summary>Reads UTF-8. An old editor may have saved single lines, or all of them, in the code page of the system: those keep their bytes.</summary>
    private static string Decode(byte[] bytes, Dictionary<string, byte[]> odd)
    {
        var strict = new UTF8Encoding(false, true);
        try { return strict.GetString(bytes); }
        catch (DecoderFallbackException) { }
        var text = new StringBuilder();
        for (var at = 0; at < bytes.Length;)
        {
            var end = bytes.AsSpan(at).IndexOfAny((byte)'\n', (byte)'\r') is >= 0 and var n ? at + n : bytes.Length;
            var raw = bytes[at..end];
            try { text.Append(strict.GetString(raw)); }
            catch (DecoderFallbackException)
            {
                var line = Ansi.GetString(raw);
                odd[line] = raw;
                text.Append(line);
            }
            if (end < bytes.Length) text.Append((char)bytes[end++]);
            at = end;
        }
        return text.ToString();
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
            if ((sec is not null || section.Length == 0) && InSection(sec, section, headless) && _lines[i].Trim().Length > 0) last = i;
        if (last >= 0)
        {
            _lines.Insert(last + 1, line);
            return;
        }
        // (a file without sections: what follows one belongs to it)
        if (section.Length == 0)
        {
            _lines.Insert(0, line);
            return;
        }
        if (_lines.Count > 0 && _lines[^1].Trim().Length > 0) _lines.Add("");
        _lines.Add($"[{section}]");
        _lines.Add(line);
    }

    public override string ToString() => _lines.Count == 0 ? "" : string.Join("\r\n", _lines) + "\r\n";

    /// <summary>
    /// A file that was Unicode gets its settings in the encoding the program reads. Its comments, which no program reads,
    /// and what that encoding lacks become UTF-8, so that nothing is lost.
    /// </summary>
    public byte[] ToBytes()
    {
        if (_odd.Count > 0) return [.. _lines.SelectMany(l => (byte[])[.. _odd.GetValueOrDefault(l) ?? _encoding.GetBytes(l), .. "\r\n"u8])];
        return _wasUnicode ? [.. _lines.SelectMany(l => (IsComment(l) || !Fits(l) ? Utf8 : _encoding).GetBytes(l + "\r\n"))] : _encoding.GetBytes(ToString());

        bool Fits(string line) => _encoding.GetString(_encoding.GetBytes(line)) == line;
    }

    private static bool IsComment(string line) => line.AsSpan().TrimStart() is [';' or '#', ..];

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
