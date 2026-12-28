using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Tests;

public static class TestEvidence
{
    /// <summary>A file built like a JPEG picture. Its image data is made up, because the app never unpacks a picture.</summary>
    /// <param name="extra">Another part, as a whole, to put in before the size.</param>
    public static byte[] Jpeg(int width = 40, int height = 30, int imageBytes = 200, byte[]? extra = null) =>
    [
        0xFF, 0xD8,
        0xFF, 0xE0, 0, 16, .. "JFIF\0"u8, 1, 1, 0, 0, 1, 0, 1, 0, 0,
        .. extra ?? [],
        0xFF, 0xDB, 0, 4, 1, 2,
        0xFF, 0xC0, 0, 11, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 1, 1, 0x11, 0,
        0xFF, 0xC4, 0, 4, 1, 2,
        0xFF, 0xDA, 0, 8, 1, 1, 0, 0, 63, 0,
        .. Enumerable.Range(0, imageBytes).Select(i => (byte)(i % 255)), 0xFF, 0x00, 0xFF, 0xD0, 7,
        0xFF, 0xD9,
    ];

    public static EvidenceFacts Facts(
        string? text = null, string? eventDate = null, string? url = null, string? title = null, string? quotedPerson = null, string? summary = null) =>
        new(text, quotedPerson, eventDate, url, title, null, summary);

    /// <summary>A photo for the first person, and evidence of every type on the first link.</summary>
    public static async Task AddAsync(HandshakesDb db)
    {
        var link = await db.Links.OrderBy(l => l.Id).FirstAsync();
        Evidence Item(EvidenceType type) => new()
        {
            LinkId = link.Id,
            Type = type,
            SourceId = link.SourceId,
            AddedById = link.AddedById,
            CreatedAt = TestApp.Now,
            UpdatedAt = TestApp.Now,
        };
        var note = Item(EvidenceType.Note);
        (note.Text, note.EventDate) = ("Two lines\nof Łódź", "2015");
        var quote = Item(EvidenceType.Quote);
        (quote.Text, quote.QuotedPerson) = ("We met.", "Somebody");
        var photo = Item(EvidenceType.Photo);
        (photo.Text, photo.EventDate) = ("At a party", "2015-06-14");
        var article = Item(EvidenceType.Article);
        (article.Url, article.Title, article.EventDate) = ("https://example.com/a?b=c", "A title", "2015-06");
        db.Evidence.AddRange(note, quote, photo, article);
        db.Pictures.AddRange(
            new Picture { PersonId = link.PersonAId, Content = Jpeg(), CreatedAt = TestApp.Now },
            new Picture { EvidenceId = photo.Id, Content = Jpeg(imageBytes: 300_000), CreatedAt = TestApp.Now },
            new Picture { EvidenceId = article.Id, Content = Jpeg(), CreatedAt = TestApp.Now });
        await db.SaveChangesAsync();
    }
}
