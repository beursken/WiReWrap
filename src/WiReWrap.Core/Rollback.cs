using System.Security;

namespace WiReWrap.Core;

/// <summary>
/// Remembers files and registry values, and brings them back if something goes wrong on the way: a game is changed as a
/// whole or not at all.
/// </summary>
internal sealed class Rollback
{
    /// <param name="Data">Null for a file whose content is not changed.</param>
    private sealed record Before(byte[]? Data, FileAttributes Attributes, DateTime Written);

    private readonly Dictionary<string, Before?> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _newFolders;
    private readonly HashSet<string> _older;
    private readonly List<FixEdit> _values;

    private Rollback(IEnumerable<string> files, IEnumerable<FixEdit> edits, string? dated)
    {
        var all = edits.ToList();
        _values = [.. all.Where(e => e.IsRegistry).Select(e => e with { Value = e.Current })];
        foreach (var f in files.Concat(all.Where(e => !e.IsRegistry).Select(e => e.Target)))
            if (!_files.ContainsKey(f)) _files.Add(f, File.Exists(f) ? new Before(f == dated ? null : Read(f), File.GetAttributes(f), File.GetLastWriteTimeUtc(f)) : null);
        // (the deepest first)
        _newFolders = [.. _files.Keys.Select(f => Path.GetDirectoryName(f)!).Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(Missing).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(d => d.Length)];
        _older = Older();
    }

    /// <summary>The folder and those above it, as far as they are not there.</summary>
    private static IEnumerable<string> Missing(string folder)
    {
        for (string? d = folder; d is not null && !Directory.Exists(d); d = Path.GetDirectoryName(d)) yield return d;
    }

    /// <param name="files">All that the work may touch. Numbered backups beside them are found by themselves.</param>
    /// <param name="edits">Values that it changes.</param>
    /// <param name="dated">The one of the files of which it changes only the date: a program may be too large to be kept in memory.</param>
    public static void Guard(IEnumerable<string> files, IReadOnlyList<FixEdit> edits, Action work, string? dated = null)
    {
        var before = new Rollback(files, edits, dated);
        try { work(); }
        catch
        {
            before.Undo();
            throw;
        }
    }

    private void Undo()
    {
        var isWhole = true;
        void Try(Action step)
        {
            // (longer than on the way there: what fails here stays changed)
            try { Patience.Try(step, 8); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException)
            {
                isWhole = false;
                ErrorLog.Note(e, "Taking back a change that failed");
            }
        }

        foreach (var v in _values.Where(v => !v.IsInPlace)) Try(v.Write);
        var made = _files.Where(f => f.Value is null).Select(f => f.Key).Concat(Older().Except(_older, StringComparer.OrdinalIgnoreCase)).Where(File.Exists).ToList();
        // (WiReWrap's own list last: where something could not be brought back, it still has to tell what is there)
        foreach (var (file, before) in _files.OrderBy(f => IsManifest(f.Key)))
            if (before is not null && (isWhole || !IsManifest(file))) Try(() => BringBack(file, before, made));
        // (one of these may be the only copy of what could not be brought back)
        if (!isWhole) return;
        foreach (var f in made)
            Try(() =>
            {
                Installer.Unlock(f);
                File.Delete(f);
            });
        foreach (var d in _newFolders)
            if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Try(() => Directory.Delete(d));
    }

    private static void BringBack(string file, Before before, List<string> made)
    {
        if (before.Data is { } data) BringBack(file, data, made);
        if (File.GetLastWriteTimeUtc(file) != before.Written)
        {
            Installer.Unlock(file);
            File.SetLastWriteTimeUtc(file, before.Written);
        }
        if (File.GetAttributes(file) != before.Attributes) File.SetAttributes(file, before.Attributes);
    }

    private static void BringBack(string file, byte[] data, List<string> made)
    {
        var now = File.Exists(file) ? Read(file) : null;
        if (now is null || !now.AsSpan().SequenceEqual(data))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if (now is not null) Installer.Unlock(file);
            // (set aside only: moved back, it keeps its rights and needs no room on the disk)
            if (made.Find(m => new FileInfo(m).Length == data.Length && Read(m).AsSpan().SequenceEqual(data)) is { } aside)
            {
                File.Move(aside, file, true);
                made.Remove(aside);
            }
            else if (now?.Length == data.Length) Installer.Overwrite(file, now, data);
            else
            {
                var temp = file + ".WiReWrap-new";
                try
                {
                    File.WriteAllBytes(temp, data);
                    File.Move(temp, file, true);
                }
                finally { ErrorLog.TryDelete(temp); }
            }
        }
    }

    private static bool IsManifest(string file) => Path.GetFileName(file).Equals(Installer.ManifestName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Backups with a number, see <see cref="Installer"/>.</summary>
    private HashSet<string> Older() => _files.Keys.Where(f => f.EndsWith("-backup", StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.GetDirectoryName(f)))
        .SelectMany(f => Directory.GetFiles(Path.GetDirectoryName(f)!, Path.GetFileName(f) + "-*")).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static byte[] Read(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var b = new byte[s.Length];
        s.ReadExactly(b);
        return b;
    }
}
