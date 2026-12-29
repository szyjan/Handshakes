using Handshakes.Api.Data;
using Handshakes.Api.Graph;
using Handshakes.Api.Preview;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Features;

public record EvidenceItem(Guid Id, EvidenceType Type, EvidenceFacts Facts, Guid? PictureId, DateTime AddedAt);

/// <summary>One link with its evidence. The newest events come first, and items without a date last.</summary>
public record LinkDetails(LinkKind Kind, IReadOnlyList<EvidenceItem> Evidence);

/// <param name="Picture">A JPEG file. Needed for a photo, and possible for an article.</param>
public record NewEvidence(EvidenceType Type, EvidenceFacts Facts, byte[]? Picture);

/// <param name="KeepPicture">Whether the picture stays. Otherwise <paramref name="Picture"/> takes its place, if there is one.</param>
public record EvidenceChange(EvidenceFacts Facts, bool KeepPicture, byte[]? Picture);

public record NewPhoto(byte[] Picture);

public record ArticleAddress(string Url);

/// <summary>Photos of people, and the notes, quotes, photos and articles that document a link.</summary>
public static class EvidenceEndpoints
{
    /// <summary>Inside a request a picture is text (base64), which makes it a third longer.</summary>
    public const int MaxBodyBytes = 4 * 1024 * 1024;

    /// <summary>All pictures together. With the limits of a backup, this keeps every backup small enough to restore.</summary>
    public const long MaxAllPictureBytes = 1024L * 1024 * 1024;

    /// <summary>The limit as the app uses it, so that a test can use a lower one.</summary>
    public record PictureLimit(long Bytes = MaxAllPictureBytes);

    public static void MapEvidence(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        api.MapPut("/people/{id}/photo", SavePhotoAsync).WithName("SavePhoto");
        api.MapDelete("/people/{id}/photo", DeletePhotoAsync).WithName("DeletePhoto");
        api.MapGet("/pictures/{id}", GetPictureAsync).WithName("GetPicture")
            .Produces(StatusCodes.Status200OK, contentType: "image/jpeg").Produces(StatusCodes.Status404NotFound);
        api.MapGet("/people/{id}/links/{otherId}", GetLinkAsync).WithName("GetLink");
        api.MapPost("/people/{id}/links/{otherId}/evidence", AddAsync).WithName("AddEvidence");
        api.MapPut("/evidence/{id}", ChangeAsync).WithName("ChangeEvidence");
        api.MapDelete("/evidence/{id}", DeleteAsync).WithName("DeleteEvidence");
        // Not a GET, because only the app's own page may make the app visit another website.
        api.MapPost("/article-preview", PreviewAsync).WithName("GetArticlePreview");
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> SavePhotoAsync(
        string id, NewPhoto body, GraphStore store, PictureLimit limit, TimeProvider time, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var personId))
        {
            return TypedResults.NotFound();
        }

        if (!PlainJpeg.Is(body.Picture))
        {
            return WrongPicture();
        }

        return await store.ChangeAsync<Results<NoContent, NotFound, ValidationProblem>>(
            async db =>
            {
                if (!await db.People.AnyAsync(p => p.Id == personId, cancel))
                {
                    return TypedResults.NotFound();
                }

                var replaced = db.Pictures.Where(p => p.PersonId == personId);
                if (!await FitsAsync(db, body.Picture, replaced, limit, cancel))
                {
                    return Full(limit);
                }

                await replaced.ExecuteDeleteAsync(cancel);
                db.Pictures.Add(new Picture
                {
                    PersonId = personId,
                    Content = body.Picture,
                    CreatedAt = time.GetUtcNow().UtcDateTime,
                });
                return TypedResults.NoContent();
            },
            cancel);
    }

    private static async Task<Results<NoContent, NotFound>> DeletePhotoAsync(
        string id, GraphStore store, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var personId))
        {
            return TypedResults.NotFound();
        }

        return await store.ChangeAsync<Results<NoContent, NotFound>>(
            async db =>
            {
                if (await db.Pictures.SingleOrDefaultAsync(p => p.PersonId == personId, cancel) is not { } photo)
                {
                    return TypedResults.NotFound();
                }

                db.Pictures.Remove(photo);
                return TypedResults.NoContent();
            },
            cancel);
    }

    private static async Task<IResult> GetPictureAsync(
        string id, HandshakesDb db, HttpResponse response, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var pictureId)
            || await db.Pictures.Where(p => p.Id == pictureId).Select(p => p.Content).SingleOrDefaultAsync(cancel) is not { } content)
        {
            return TypedResults.NotFound();
        }

        // The browser must not keep its own copy of a photo that may be deleted here.
        response.Headers.CacheControl = "no-store";
        return TypedResults.Bytes(content, "image/jpeg");
    }

    private static async Task<Results<Ok<LinkDetails>, NotFound>> GetLinkAsync(
        string id, string otherId, HandshakesDb db, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var one) || !PersonId.TryRead(otherId, out var other)
            || await EditEndpoints.FindLinkAsync(db, one, other, cancel) is not { } link)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(new LinkDetails(link.Kind, await EvidenceOfAsync(db, link.Id, cancel)));
    }

    /// <summary>The evidence of a link. The newest events come first, and items without a date last.</summary>
    public static async Task<IReadOnlyList<EvidenceItem>> EvidenceOfAsync(HandshakesDb db, Guid linkId, CancellationToken cancel)
    {
        var found = await db.Evidence.AsNoTracking().Where(e => e.LinkId == linkId)
            .Select(e => new { Item = e, PictureId = db.Pictures.Where(p => p.EvidenceId == e.Id).Select(p => (Guid?)p.Id).FirstOrDefault() })
            .ToListAsync(cancel);
        return
        [
            .. found.OrderByDescending(e => e.Item.EventDate, StringComparer.Ordinal).ThenByDescending(e => e.Item.CreatedAt)
                .ThenBy(e => e.Item.Id)
                .Select(e => new EvidenceItem(e.Item.Id, e.Item.Type, FactsOf(e.Item), e.PictureId, e.Item.CreatedAt)),
        ];
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> AddAsync(
        string id,
        string otherId,
        NewEvidence body,
        GraphStore store,
        PictureLimit limit,
        ContentLimit content,
        TimeProvider time,
        CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var one) || !PersonId.TryRead(otherId, out var other))
        {
            return TypedResults.NotFound();
        }

        var (facts, problems) = EvidenceRules.Read(body.Type, body.Facts, Today(time));
        if (problems.Count > 0)
        {
            return TypedResults.ValidationProblem(problems);
        }

        if (!PictureFits(body.Type, body.Picture is not null) || body.Picture is not null && !PlainJpeg.Is(body.Picture))
        {
            return WrongPicture();
        }

        return await store.ChangeDetailsAsync<Results<NoContent, NotFound, ValidationProblem>>(
            async db =>
            {
                if (await EditEndpoints.FindLinkAsync(db, one, other, cancel) is not { } link)
                {
                    return TypedResults.NotFound();
                }

                var adding = ContentBudget.BytesOf(
                    facts.Text, facts.QuotedPerson, facts.Url, facts.Title, facts.SiteName, facts.Summary);
                if (!await ContentBudget.FitsAsync(db, adding, content, cancel))
                {
                    return EditEndpoints.ContentFull("text");
                }

                var now = time.GetUtcNow().UtcDateTime;
                var (source, owner) = await EditEndpoints.TypedInByOwnerAsync(db, cancel);
                var item = new Evidence
                {
                    LinkId = link.Id,
                    Type = body.Type,
                    SourceId = source,
                    AddedById = owner,
                    CreatedAt = now,
                    UpdatedAt = now,
                };
                Set(item, facts);
                if (body.Picture is not null)
                {
                    if (!await FitsAsync(db, body.Picture, db.Pictures.Where(p => p.EvidenceId == item.Id), limit, cancel))
                    {
                        return Full(limit);
                    }

                    db.Pictures.Add(new Picture { EvidenceId = item.Id, Content = body.Picture, CreatedAt = now });
                }

                db.Evidence.Add(item);
                return TypedResults.NoContent();
            },
            cancel);
    }

    /// <summary>Changes everything but the type.</summary>
    private static async Task<Results<NoContent, NotFound, ValidationProblem>> ChangeAsync(
        string id, EvidenceChange body, GraphStore store, PictureLimit limit, ContentLimit content, TimeProvider time, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var itemId))
        {
            return TypedResults.NotFound();
        }

        if (body.Picture is not null && (body.KeepPicture || !PlainJpeg.Is(body.Picture)))
        {
            return WrongPicture();
        }

        return await store.ChangeDetailsAsync<Results<NoContent, NotFound, ValidationProblem>>(
            async db =>
            {
                if (await db.Evidence.FindAsync([itemId], cancel) is not { } item)
                {
                    return TypedResults.NotFound();
                }

                var (facts, problems) = EvidenceRules.Read(item.Type, body.Facts, Today(time));
                if (problems.Count > 0)
                {
                    return TypedResults.ValidationProblem(problems);
                }

                var old = FactsOf(item);
                var growth = ContentBudget.BytesOf(facts.Text, facts.QuotedPerson, facts.Url, facts.Title, facts.SiteName, facts.Summary)
                    - ContentBudget.BytesOf(old.Text, old.QuotedPerson, old.Url, old.Title, old.SiteName, old.Summary);
                if (!await ContentBudget.FitsAsync(db, growth, content, cancel))
                {
                    return EditEndpoints.ContentFull("text");
                }

                if (!body.KeepPicture)
                {
                    if (!PictureFits(item.Type, body.Picture is not null))
                    {
                        return WrongPicture();
                    }

                    var replaced = db.Pictures.Where(p => p.EvidenceId == itemId);
                    if (body.Picture is not null && !await FitsAsync(db, body.Picture, replaced, limit, cancel))
                    {
                        return Full(limit);
                    }

                    await replaced.ExecuteDeleteAsync(cancel);
                    if (body.Picture is not null)
                    {
                        db.Pictures.Add(new Picture
                        {
                            EvidenceId = itemId,
                            Content = body.Picture,
                            CreatedAt = time.GetUtcNow().UtcDateTime,
                        });
                    }
                }

                Set(item, facts);
                item.UpdatedAt = time.GetUtcNow().UtcDateTime;
                return TypedResults.NoContent();
            },
            cancel);
    }

    /// <summary>The database also deletes the picture.</summary>
    private static async Task<Results<NoContent, NotFound>> DeleteAsync(string id, GraphStore store, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var itemId))
        {
            return TypedResults.NotFound();
        }

        return await store.ChangeDetailsAsync<Results<NoContent, NotFound>>(
            async db =>
            {
                if (await db.Evidence.FindAsync([itemId], cancel) is not { } item)
                {
                    return TypedResults.NotFound();
                }

                db.Evidence.Remove(item);
                return TypedResults.NoContent();
            },
            cancel);
    }

    /// <summary>Reads what an article says about itself. Nothing is saved, so the owner can change it first.</summary>
    private static async Task<Results<Ok<ArticlePreview>, ValidationProblem>> PreviewAsync(
        ArticleAddress body, ArticlePreviews previews, TimeProvider time, CancellationToken cancel)
    {
        var (facts, problems) = EvidenceRules.Read(EvidenceType.Article, EvidenceFacts.None with { Url = body.Url }, Today(time));
        if (problems.Count > 0)
        {
            return TypedResults.ValidationProblem(problems);
        }

        return await previews.GetAsync(new Uri(facts.Url!), cancel) is { } preview
            ? TypedResults.Ok(preview)
            : TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["url"] = ["No preview could be read from this page. You can still save the article, and fill in the title yourself."],
            });
    }

    public static EvidenceFacts FactsOf(Evidence item) =>
        new(item.Text, item.QuotedPerson, item.EventDate, item.Url, item.Title, item.SiteName, item.Summary);

    private static void Set(Evidence item, EvidenceFacts facts) =>
        (item.Text, item.QuotedPerson, item.EventDate, item.Url, item.Title, item.SiteName, item.Summary) = facts;

    /// <summary>A photo needs a picture, an article may have one, and the others have none.</summary>
    public static bool PictureFits(EvidenceType type, bool hasPicture) => type switch
    {
        EvidenceType.Photo => hasPicture,
        EvidenceType.Article => true,
        _ => !hasPicture,
    };

    private static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    /// <summary>Whether there is room for a picture. Ask this before anything is changed.</summary>
    /// <param name="replaced">The picture that will go away, if there is one.</param>
    private static async Task<bool> FitsAsync(
        HandshakesDb db, byte[] picture, IQueryable<Picture> replaced, PictureLimit limit, CancellationToken cancel) =>
        await db.Pictures.SumAsync(p => (long)p.Content.Length, cancel)
        - await replaced.SumAsync(p => (long)p.Content.Length, cancel)
        + picture.Length <= limit.Bytes;

    private static ValidationProblem WrongPicture() => Problem("This picture cannot be used. It has to be a small JPEG file, as the page makes it.");

    private static ValidationProblem Full(PictureLimit limit) =>
        Problem($"There is no room for more pictures. All pictures together can be {limit.Bytes / 1024 / 1024} MB.");

    private static ValidationProblem Problem(string text) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["picture"] = [text] });
}
