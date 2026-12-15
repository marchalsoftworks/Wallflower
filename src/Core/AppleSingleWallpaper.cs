using System.Buffers.Binary;

namespace IIgsWallpaperStudio;

internal static class AppleSingleWallpaper
{
    internal const string NativeName = "desktop.image";

    // AppleSingle v1, Apple II File Type Note $E0/$0001.
    // Entries are big-endian, including the ProDOS metadata.
    internal static byte[] Wrap(ReadOnlySpan<byte> apf)
    {
        const int headerLength = 26;
        const int entryLength = 12;
        const ushort entryCount = 3;
        const int fileInfoLength = 16;
        ReadOnlySpan<byte> name = "desktop.image"u8;
        int nameOffset = headerLength + entryLength * entryCount;
        int fileInfoOffset = nameOffset + name.Length;
        int apfOffset = fileInfoOffset + fileInfoLength;

        var output = new byte[checked(apfOffset + apf.Length)];
        BinaryPrimitives.WriteUInt32BigEndian(output, 0x00051600);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(4), 0x00010000);
        "ProDOS          "u8.CopyTo(output.AsSpan(8));
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(24), entryCount);

        WriteEntry(output.AsSpan(headerLength), 3, nameOffset, name.Length);
        WriteEntry(output.AsSpan(headerLength + entryLength), 7, fileInfoOffset, fileInfoLength);
        WriteEntry(output.AsSpan(headerLength + 2 * entryLength), 1, apfOffset, apf.Length);

        name.CopyTo(output.AsSpan(nameOffset));
        // Zero creation/modification timestamps mean unspecified.
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(fileInfoOffset + 8), 0x00E3);
        BinaryPrimitives.WriteUInt16BigEndian(output.AsSpan(fileInfoOffset + 10), 0x00C0);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(fileInfoOffset + 12), 0x00000002);
        apf.CopyTo(output.AsSpan(apfOffset));
        return output;
    }

    private static void WriteEntry(Span<byte> entry, uint id, int offset, int length)
    {
        BinaryPrimitives.WriteUInt32BigEndian(entry, id);
        BinaryPrimitives.WriteInt32BigEndian(entry[4..], offset);
        BinaryPrimitives.WriteInt32BigEndian(entry[8..], length);
    }
}
