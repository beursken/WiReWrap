using System.Reflection.PortableExecutable;
using System.Text;

namespace WiReWrap.Core;

public enum Bits { Unknown, X86, X64, Other }

/// <summary>What a program file says about itself: its architecture and the DLLs it asks Windows for.</summary>
public sealed record PeFile(Bits Bits, IReadOnlySet<string> Imports)
{
    /// <summary>Whether the program may use more than 2 GB of memory.</summary>
    public bool LargeAddress { get; init; }
    public bool OneCore { get; init; }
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
                Machine.I386 => Bits.X86,
                Machine.Amd64 => Bits.X64,
                _ => Bits.Other,
            };
            return new PeFile(bits, ReadImports(pe)) { LargeAddress = h.CoffHeader.Characteristics.HasFlag(Characteristics.LargeAddressAware), OneCore = h.CoffHeader.Characteristics.HasFlag(Characteristics.UpSystemOnly), Protection = ProtectionOf(h.SectionHeaders.Select(x => x.Name)) };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException)
        {
            return None;
        }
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
            while (table.RemainingBytes >= 20 && names.Count < 512)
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
