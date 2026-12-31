using System.Buffers.Binary;

namespace WiReWrap.Core;

/// <summary>
/// Marks in a 32-bit program's header: by one, 64-bit Windows gives it 4 GB of memory instead of 2, by the other it
/// runs the program on one processor core. Only these bits and the header's checksum are changed, so the file can be
/// brought back to exactly what it was.
/// </summary>
internal static class ProgramMarks
{
    // IMAGE_FILE_LARGE_ADDRESS_AWARE, IMAGE_FILE_UP_SYSTEM_ONLY
    private static int BitsOf(Engines marks) => (marks.HasFlag(Engines.LargeAddress) ? 0x20 : 0) | (marks.HasFlag(Engines.OneCore) ? 0x4000 : 0);

    /// <param name="checksum">The checksum to write; null computes it where the file had one.</param>
    /// <returns>The checksum the file had, or null where this is no 32-bit program.</returns>
    public static uint? Set(byte[] file, Engines marks, bool on, uint? checksum = null)
    {
        if (HeaderOf(file) is not { } pe) return null;
        var flags = file.AsSpan(pe + 22, 2);
        var value = BinaryPrimitives.ReadUInt16LittleEndian(flags);
        BinaryPrimitives.WriteUInt16LittleEndian(flags, (ushort)(on ? value | BitsOf(marks) : value & ~BitsOf(marks)));
        var at = pe + 24 + 64;
        var old = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), checksum ?? (old == 0 ? 0 : Checksum(file, at)));
        return old;
    }

    /// <summary>The marks a program has.</summary>
    public static Engines Of(byte[] file)
    {
        if (HeaderOf(file) is not { } pe) return Engines.None;
        var value = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(pe + 22));
        return new[] { Engines.LargeAddress, Engines.OneCore }.Where(m => (value & BitsOf(m)) != 0).Aggregate(Engines.None, (all, m) => all | m);
    }

    private static int? HeaderOf(byte[] file)
    {
        if (file.Length < 0x40 || file[0] != 'M' || file[1] != 'Z') return null;
        var pe = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(0x3c));
        // signature, machine and the 32-bit kind of optional header
        return pe < 0 || pe > file.Length - 0x60 || BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(pe)) != 0x4550
            || BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(pe + 4)) != 0x14c || BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(pe + 24)) != 0x10b ? null : pe;
    }

    /// <summary>As Windows computes it: the 16-bit sum of the file without the field itself, plus its length.</summary>
    internal static uint Checksum(byte[] file, int field)
    {
        ulong sum = 0;
        for (var i = 0; i < file.Length; i += 2)
        {
            if (i - field is 0 or 2) continue;
            sum += (uint)(file[i] | (i + 1 < file.Length ? file[i + 1] << 8 : 0));
        }
        while (sum >> 16 != 0) sum = (sum & 0xffff) + (sum >> 16);
        return (uint)sum + (uint)file.Length;
    }
}
