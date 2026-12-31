using System.Reflection.PortableExecutable;
using System.Text;

namespace WiReWrap.Core;

public enum Bits { Unknown, X86, X64, Other }

/// <summary>Kinds of programs that 64-bit Windows cannot start.</summary>
public enum BygoneProgram { None, Dos, Windows16 }

/// <summary>What a program file says about itself: its architecture and the DLLs it asks Windows for.</summary>
public sealed record PeFile(Bits Bits, IReadOnlySet<string> Imports)
{
    /// <summary>Whether the program may use more than 2 GB of memory.</summary>
    public bool LargeAddress { get; init; }
    public bool OneCore { get; init; }
    /// <summary>The year in which the program was built, as it says. Some say nothing sensible.</summary>
    public int Year { get; init; }
    /// <summary>The copy protection around the program, known by the sections it adds, or null.</summary>
    public string? Protection { get; init; }

    public static readonly PeFile None = new(Bits.Unknown, new HashSet<string>());

    public static PeFile Read(string path)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var pe = new PEReader(s);
            var h = pe.PEHeaders;
            if (h.PEHeader is null) return None;
            var bits = h.CoffHeader.Machine switch
            {
                // (a .NET program for every processor: Windows runs it with 64 bits)
                Machine.I386 when h.CorHeader is { } net && net.Flags.HasFlag(CorFlags.ILOnly) && !net.Flags.HasFlag(CorFlags.Requires32Bit) => Bits.X64,
                Machine.I386 => Bits.X86,
                Machine.Amd64 => Bits.X64,
                _ => Bits.Other,
            };
            return new PeFile(bits, ReadImports(pe)) { LargeAddress = h.CoffHeader.Characteristics.HasFlag(Characteristics.LargeAddressAware), OneCore = h.CoffHeader.Characteristics.HasFlag(Characteristics.UpSystemOnly), Year = DateTimeOffset.FromUnixTimeSeconds((uint)h.CoffHeader.TimeDateStamp).Year, Protection = ProtectionOf(h.SectionHeaders.Select(x => x.Name)) };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException)
        {
            return None;
        }
    }

    /// <summary>Whether it is a program for MS-DOS or 16-bit Windows. Those have no part that <see cref="Read"/> knows.</summary>
    public static BygoneProgram BygoneKind(string path)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var head = new byte[64];
            if (s.ReadAtLeast(head, 28, false) < 28 || head[0] != 'M' || head[1] != 'Z') return BygoneProgram.None;
            var at = BitConverter.ToInt32(head, 60);
            var mark = new byte[2];
            if (at < 64 || at > s.Length - 2) return BygoneProgram.Dos;
            s.Position = at;
            s.ReadExactly(mark);
            return mark switch { [(byte)'P', (byte)'E'] => BygoneProgram.None, [(byte)'N', (byte)'E'] => BygoneProgram.Windows16, _ => BygoneProgram.Dos };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return BygoneProgram.None; }
    }

    private static string? ProtectionOf(IEnumerable<string> sections) => sections.Select(s => s.ToLowerInvariant() switch
    {
        "stxt371" or "stxt774" => "SafeDisc",
        ".cms_t" or ".cms_d" or ".securom" => "SecuROM",
        ".sforce" or ".sforce3" => "StarForce",
        _ => null,
    }).FirstOrDefault(p => p is not null);

    /// <summary>Whether this stands among the resources, where the manifest is. Only they are read, however large the program is.</summary>
    public static bool HasInResources(string path, ReadOnlySpan<byte> text)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var pe = new PEReader(s);
            if (pe.PEHeaders.PEHeader?.ResourceTableDirectory is not { RelativeVirtualAddress: not 0 } dir) return false;
            return pe.GetSectionData(dir.RelativeVirtualAddress).GetContent().AsSpan().IndexOf(text) >= 0;
        }
        // (a damaged program may name a place that cannot be, and one of more than 2 GB is not taken at all)
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException) { return false; }
    }

    private static HashSet<string> ReadImports(PEReader pe)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dir = pe.PEHeaders.PEHeader!.ImportTableDirectory;
        if (dir.RelativeVirtualAddress == 0) return names;
        try
        {
            var table = pe.GetSectionData(dir.RelativeVirtualAddress).GetReader();
            for (var n = 0; table.RemainingBytes >= 20 && n < 512; n++)
            {
                table.Offset += 12;
                var name = table.ReadInt32();
                table.Offset += 4;
                if (name == 0) break;
                var text = pe.GetSectionData(name).GetReader();
                var sb = new StringBuilder();
                while (text.RemainingBytes > 0 && sb.Length < 260 && text.ReadByte() is var b && b != 0) sb.Append((char)b);
                names.Add(sb.ToString());
            }
        }
        catch (Exception e) when (e is BadImageFormatException or ArgumentOutOfRangeException)
        {
            // a packed or protected program: its imports cannot be read, its text may still tell
        }
        return names;
    }
}
