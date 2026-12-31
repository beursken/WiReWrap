using WiReWrap.Core;

namespace WiReWrap.Tests;

public sealed class TempDir : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("wirewrap-test-").FullName;
    public string this[string name] => System.IO.Path.Combine(Path, name);
    public void Dispose() => Patience.Try(() =>
    {
        foreach (var f in new DirectoryInfo(Path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Where(f => f.IsReadOnly)) f.IsReadOnly = false;
        Directory.Delete(Path, true);
    });

    public string[] Names(string folder) => [.. Directory.GetFiles(this[folder]).Select(f => System.IO.Path.GetFileName(f)!).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The smallest file the PE reader takes for a program of the given kind, with some text at its end.</summary>
    public string Pe(string name, bool x64 = false, string text = "")
    {
        var b = new byte[0x400];
        b[0] = (byte)'M'; b[1] = (byte)'Z'; b[0x3c] = 0x80;
        b[0x80] = (byte)'P'; b[0x81] = (byte)'E';
        BitConverter.TryWriteBytes(b.AsSpan(0x84), (ushort)(x64 ? 0x8664 : 0x14c));
        var opt = x64 ? 240 : 224;
        BitConverter.TryWriteBytes(b.AsSpan(0x94), (ushort)opt);
        BitConverter.TryWriteBytes(b.AsSpan(0x96), (ushort)2);
        BitConverter.TryWriteBytes(b.AsSpan(0x98), (ushort)(x64 ? 0x20b : 0x10b));
        BitConverter.TryWriteBytes(b.AsSpan(0x98 + (x64 ? 108 : 92)), 16);
        var file = this[name];
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, [.. b, .. System.Text.Encoding.ASCII.GetBytes(text)]);
        return file;
    }

    /// <summary>A 32-bit program with one section, in which only its imports are.</summary>
    public static byte[] PeThatAsksFor(params string[] dlls)
    {
        const int Rva = 0x1000, Raw = 0x400;
        var b = new byte[Raw + 0x200];
        void Put(int at, int value) => BitConverter.TryWriteBytes(b.AsSpan(at), value);
        b[0] = (byte)'M'; b[1] = (byte)'Z'; b[0x3c] = 0x80;
        b[0x80] = (byte)'P'; b[0x81] = (byte)'E';
        Put(0x84, 0x1014c); // (x86, one section)
        Put(0x94, 224 | 2 << 16);
        Put(0x98, 0x10b);
        Put(0x98 + 92, 16);
        Put(0x98 + 104, Rva);
        Put(0x98 + 108, 0x200);
        const int Section = 0x98 + 224;
        foreach (var (at, value) in new[] { (8, 0x200), (12, Rva), (16, 0x200), (20, Raw) }) Put(Section + at, value);
        var text = 0x100;
        for (var i = 0; i < dlls.Length; i++)
        {
            Put(Raw + i * 20 + 12, Rva + text);
            text += System.Text.Encoding.ASCII.GetBytes(dlls[i], b.AsSpan(Raw + text)) + 1;
        }
        return b;
    }
}
