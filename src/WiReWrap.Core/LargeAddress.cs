using System.Buffers.Binary;

namespace WiReWrap.Core;

/// <summary>
/// The mark in a 32-bit program's header by which 64-bit Windows gives it 4 GB of memory instead of 2. Only that bit
/// and the header's checksum are changed, so the file can be brought back to exactly what it was.
/// </summary>
internal static class LargeAddress
{
    private const ushort Mark = 0x20;

    /// <param name="checksum">The checksum to write; null computes it where the file had one.</param>
    /// <returns>The checksum the file had, or null where this is no 32-bit program.</returns>
    public static uint? Set(byte[] file, bool on, uint? checksum = null)
    {
        if (file.Length < 0x40 || file[0] != 'M' || file[1] != 'Z') return null;
        var pe = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(0x3c));
        // signature, machine and the 32-bit kind of optional header
        if (pe < 0 || pe > file.Length - 0x60 || BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(pe)) != 0x4550
            || BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(pe + 4)) != 0x14c || BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(pe + 24)) != 0x10b) return null;
        var flags = file.AsSpan(pe + 22, 2);
        var value = BinaryPrimitives.ReadUInt16LittleEndian(flags);
        BinaryPrimitives.WriteUInt16LittleEndian(flags, (ushort)(on ? value | Mark : value & ~Mark));
        var at = pe + 24 + 64;
        var old = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at));
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), checksum ?? (old == 0 ? 0 : Checksum(file, at)));
        return old;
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
