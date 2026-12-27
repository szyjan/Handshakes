using Handshakes.Api.Features;

namespace Handshakes.Api.Tests;

public class PlainJpegTests
{
    [Fact]
    public void A_plain_picture_is_accepted()
    {
        Assert.True(PlainJpeg.Is(TestEvidence.Jpeg()));
        Assert.True(PlainJpeg.Is(TestEvidence.Jpeg(4096, 4096)));
        Assert.True(PlainJpeg.Is(TestEvidence.Jpeg(extra: [0xFF, 0xE2, 0, 16, .. "ICC_PROFILE\0"u8, 1, 1])));
    }

    public static TheoryData<string> Wrong =>
        ["empty", "text", "png", "place of the photo", "comment", "other data", "too wide", "no height", "after the end", "no end", "cut off", "too large", "false length", "zero length", "two sizes"];

    [Theory]
    [MemberData(nameof(Wrong))]
    public void Anything_else_is_refused(string what)
    {
        var good = TestEvidence.Jpeg();
        byte[] file = what switch
        {
            "empty" => [],
            "text" => "<script>"u8.ToArray(),
            "png" => [0x89, .. "PNG\r\n"u8, 0x1A, 10],
            "place of the photo" => TestEvidence.Jpeg(extra: [0xFF, 0xE1, 0, 8, .. "Exif\0\0"u8]),
            "comment" => TestEvidence.Jpeg(extra: [0xFF, 0xFE, 0, 4, 65, 66]),
            "other data" => TestEvidence.Jpeg(extra: [0xFF, 0xEB, 0, 4, 65, 66]),
            "too wide" => TestEvidence.Jpeg(4097),
            "no height" => TestEvidence.Jpeg(height: 0),
            "after the end" => [.. good, 1],
            "no end" => good[..^2],
            "cut off" => good[..30],
            "too large" => TestEvidence.Jpeg(imageBytes: PlainJpeg.MaxBytes),
            "false length" => TestEvidence.Jpeg(extra: [0xFF, 0xDB, 0xFF, 0xFF]),
            "zero length" => TestEvidence.Jpeg(extra: [0xFF, 0xDB, 0, 0]),
            "two sizes" => TestEvidence.Jpeg(extra: [0xFF, 0xC0, 0, 11, 8, 0, 9, 0, 9, 1, 1, 0x11, 0]),
            _ => throw new ArgumentOutOfRangeException(nameof(what)),
        };
        Assert.False(PlainJpeg.Is(file));
    }
}
