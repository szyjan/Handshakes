using System.Buffers.Binary;

namespace Handshakes.Api.Features;

/// <summary>
/// Checks that a file is a JPEG picture and nothing else. The page makes every picture itself, so anything more, such as
/// the place where a photo was taken, must not be there. A backup can come from anywhere, so its pictures are checked too.
/// </summary>
public static class PlainJpeg
{
    // A backup with a picture above these is refused, so lower numbers would refuse backups that people already have.
    public const int MaxBytes = 2 * 1024 * 1024;
    public const int MaxSide = 4096;

    public static bool Is(ReadOnlySpan<byte> file)
    {
        // A JPEG is a list of parts. Each starts with FF and its kind, and most then say how long they are.
        if (file.Length > MaxBytes || !file.StartsWith<byte>([0xFF, 0xD8]))
        {
            return false;
        }

        var rest = file[2..];
        var hasSize = false;
        var hasImage = false;
        while (rest.Length >= 2 && rest[0] == 0xFF)
        {
            var kind = rest[1];
            rest = rest[2..];
            if (kind == 0xD9)
            {
                // The end of the picture has to be the end of the file.
                return hasImage && rest.IsEmpty;
            }

            if (rest.Length < 2 || BinaryPrimitives.ReadUInt16BigEndian(rest) is var length && (length < 2 || length > rest.Length))
            {
                return false;
            }

            var part = rest[2..length];
            rest = rest[length..];
            switch (kind)
            {
                case 0xE0 when part.Length == 14 && part.StartsWith("JFIF\0"u8): // the usual start, without a small preview picture
                case 0xE2 when part.StartsWith("ICC_PROFILE\0"u8): // what the colours mean
                case 0xEE when part.Length == 12 && part.StartsWith("Adobe"u8): // how the colours are stored
                case 0xDB or 0xC4 or 0xDD: // tables needed to unpack the picture
                    break;
                case 0xC0 or 0xC1 or 0xC2 when !hasSize && part.Length >= 6: // the size, and how the picture is packed
                    var height = BinaryPrimitives.ReadUInt16BigEndian(part[1..]);
                    var width = BinaryPrimitives.ReadUInt16BigEndian(part[3..]);
                    if (height is 0 or > MaxSide || width is 0 or > MaxSide || part.Length != 6 + 3 * part[5])
                    {
                        return false;
                    }

                    hasSize = true;
                    break;
                case 0xDA when hasSize: // the picture itself, up to the next FF that starts a part
                    hasImage = true;
                    var end = 0;
                    while (true)
                    {
                        var next = rest[end..].IndexOf((byte)0xFF);
                        if (next < 0 || end + next + 1 >= rest.Length)
                        {
                            return false;
                        }

                        end += next;
                        if (rest[end + 1] is not (0x00 or (>= 0xD0 and <= 0xD7)))
                        {
                            break;
                        }

                        end += 2;
                    }

                    rest = rest[end..];
                    break;
                default:
                    return false;
            }
        }

        return false;
    }
}
