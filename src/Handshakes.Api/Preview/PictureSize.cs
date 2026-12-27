using System.Buffers.Binary;

namespace Handshakes.Api.Preview;

/// <summary>
/// Reads the type and size at the start of a picture, without unpacking it. A small file can unpack to a picture that is too
/// large for the browser. Files that are not a JPEG, PNG or WebP picture have no size here. GIF is left out on
/// purpose: it can state a small size at its start and hold a much larger picture.
/// </summary>
public static class PictureSize
{
    public static (int Width, int Height)? Read(ReadOnlySpan<byte> file)
    {
        if (file.StartsWith<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return file.Length >= 24 && file[12..].StartsWith("IHDR"u8)
                ? Size(BinaryPrimitives.ReadUInt32BigEndian(file[16..]), BinaryPrimitives.ReadUInt32BigEndian(file[20..]))
                : null;
        }

        if (file.Length >= 30 && file.StartsWith("RIFF"u8) && file[8..].StartsWith("WEBP"u8))
        {
            var part = file[12..];
            if (part.StartsWith("VP8X"u8))
            {
                return Size(1 + (uint)(file[24] | file[25] << 8 | file[26] << 16), 1 + (uint)(file[27] | file[28] << 8 | file[29] << 16));
            }

            if (part.StartsWith("VP8L"u8))
            {
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(file[21..]);
                return Size(1 + (bits & 0x3FFF), 1 + (bits >> 14 & 0x3FFF));
            }

            return part.StartsWith("VP8 "u8)
                ? Size((uint)BinaryPrimitives.ReadUInt16LittleEndian(file[26..]) & 0x3FFF, (uint)BinaryPrimitives.ReadUInt16LittleEndian(file[28..]) & 0x3FFF)
                : null;
        }

        return file.StartsWith<byte>([0xFF, 0xD8]) ? ReadJpeg(file[2..]) : null;
    }

    private static (int, int)? ReadJpeg(ReadOnlySpan<byte> rest)
    {
        while (rest.Length >= 9 && rest[0] == 0xFF)
        {
            var kind = rest[1];
            if (kind == 0xFF)
            {
                rest = rest[1..];
                continue;
            }

            // The parts that hold a size. The three left out are tables.
            if (kind is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return Size(BinaryPrimitives.ReadUInt16BigEndian(rest[7..]), BinaryPrimitives.ReadUInt16BigEndian(rest[5..]));
            }

            // Only parts that say how long they are. A browser reads on right after any other kind, so stepping over one here
            // could step over the real size.
            if (kind is not (0xC4 or 0xCC or 0xDB or 0xDD or >= 0xE0 and <= 0xEF or 0xFE))
            {
                return null;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
            if (length < 2 || length + 2 > rest.Length)
            {
                return null;
            }

            rest = rest[(length + 2)..];
        }

        return null;
    }

    private static (int, int)? Size(uint width, uint height) =>
        width is > 0 and <= int.MaxValue && height is > 0 and <= int.MaxValue ? ((int)width, (int)height) : null;
}
