using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using WiReWrap.Core;

namespace WiReWrap;

/// <summary>
/// WPF's own libraries in the build that carries .NET with it. Left to .NET, they would be unpacked to the folder for
/// temporary files and taken from there unchecked at every later start, along with any other DLL that lies beside them.
/// </summary>
internal static class NativeParts
{
    private const string Prefix = "Native.";
    /// <summary>The others need this one.</summary>
    private const string First = "vcruntime140_cor3.dll";

    public static void Load(AppPaths paths)
    {
        var program = typeof(NativeParts).Assembly;
        var names = program.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).OrderByDescending(n => n.EndsWith(First, StringComparison.OrdinalIgnoreCase));
        foreach (var name in names) Load(Path.Combine(paths.NativeDir, name[Prefix.Length..]), Read(program, name));
    }

    /// <summary>Loads the file only if it is the one that is meant, and writes it anew otherwise.</summary>
    internal static nint Load(string file, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // (held open until it is loaded, so that it cannot be exchanged after it was compared)
        using var held = OpenRight(file, content) ?? Write(file, content);
        return NativeLibrary.Load(file);
    }

    private static FileStream? OpenRight(string file, byte[] content)
    {
        if (!File.Exists(file)) return null;
        var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length == content.Length)
        {
            var there = new byte[content.Length];
            stream.ReadExactly(there);
            if (there.AsSpan().SequenceEqual(content)) return stream;
        }
        stream.Dispose();
        return null;
    }

    private static FileStream Write(string file, byte[] content)
    {
        // (an older version may still be in use: it can be renamed, but not overwritten)
        if (File.Exists(file)) File.Move(file, $"{file}.{Guid.NewGuid():N}.old");
        foreach (var old in Directory.GetFiles(Path.GetDirectoryName(file)!, "*.old")) ErrorLog.TryDelete(old);
        File.WriteAllBytes(file, content);
        return OpenRight(file, content) ?? throw new IOException($"'{file}'");
    }

    private static byte[] Read(Assembly program, string name)
    {
        using var stream = program.GetManifestResourceStream(name)!;
        var content = new byte[stream.Length];
        stream.ReadExactly(content);
        return content;
    }
}
