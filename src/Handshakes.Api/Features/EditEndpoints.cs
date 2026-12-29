using Handshakes.Api.Data;
using Handshakes.Api.Graph;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Features;

/// <summary>A link as seen from one of its two people.</summary>
/// <param name="EvidenceCount">How many items document this link.</param>
public record PersonLink(Guid PersonId, string Name, LinkKind Kind, int EvidenceCount);

/// <summary>One person with all their links, in order of name.</summary>
public record PersonDetails(Guid Id, string Name, string? Description, Guid? PhotoId, IReadOnlyList<PersonLink> Links);

public record FirstLink(Guid PersonId, LinkKind Kind);

/// <param name="FirstLink">Links the new person to someone who is already there.</param>
public record NewPerson(string Name, string? Description, FirstLink? FirstLink = null);

public record PersonChange(string Name, string? Description);

public record LinkChange(LinkKind Kind);

/// <summary>Adding, changing and deleting people and links by hand.</summary>
public static class EditEndpoints
{
    public const int MaxNameLength = 200;
    public const int MaxDescriptionLength = 300;
    public const int MaxBodyBytes = 16 * 1024;

    public static void MapEditing(this IEndpointRouteBuilder app)
    {
        var people = app.MapGroup("/api/people").WithMetadata(new RequestSizeLimitAttribute(MaxBodyBytes));
        people.MapGet("/{id}", GetAsync).WithName("GetPerson");
        people.MapPost("/", AddAsync).WithName("AddPerson");
        people.MapPut("/{id}", ChangeAsync).WithName("ChangePerson");
        people.MapDelete("/{id}", DeleteAsync).WithName("DeletePerson");
        people.MapPut("/{id}/links/{otherId}", SaveLinkAsync).WithName("SaveLink");
        people.MapDelete("/{id}/links/{otherId}", DeleteLinkAsync).WithName("DeleteLink");
    }

    private static async Task<Results<Ok<PersonDetails>, NotFound>> GetAsync(
        string id, HandshakesDb db, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var personId)
            || await db.People.AsNoTracking().SingleOrDefaultAsync(p => p.Id == personId, cancel) is not { } person)
        {
            return TypedResults.NotFound();
        }

        var ends = db.Links.Where(l => l.PersonAId == personId).Select(l => new { Id = l.PersonBId, l.Kind, LinkId = l.Id })
            .Concat(db.Links.Where(l => l.PersonBId == personId).Select(l => new { Id = l.PersonAId, l.Kind, LinkId = l.Id }));
        var links = await ends.Join(db.People, e => e.Id, p => p.Id, (e, p) => new { p.Id, p.Name, p.SearchName, e.Kind, e.LinkId })
            .OrderBy(l => l.SearchName).ThenBy(l => l.Id)
            .Select(l => new PersonLink(l.Id, l.Name, l.Kind, db.Evidence.Count(e => e.LinkId == l.LinkId)))
            .ToListAsync(cancel);
        return TypedResults.Ok(new PersonDetails(
            person.Id, person.Name, person.Description, await PhotoOfAsync(db, personId, cancel), links));
    }

    private static async Task<Results<Created<GraphPerson>, ValidationProblem>> AddAsync(
        NewPerson body, GraphStore store, ContentLimit content, TimeProvider time, CancellationToken cancel)
    {
        var text = PersonText.Read(body.Name, body.Description);
        if (text.Problems.Count > 0)
        {
            return TypedResults.ValidationProblem(text.Problems);
        }

        return await store.ChangeAsync<Results<Created<GraphPerson>, ValidationProblem>>(
            async db =>
            {
                if (body.FirstLink is { } first && !await db.People.AnyAsync(p => p.Id == first.PersonId, cancel))
                {
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["firstLink.personId"] = ["The person to link to is not in the graph any more."],
                    });
                }

                var adding = ContentBudget.BytesOf(text.Name, text.Description, SearchName.From(text.Name));
                if (!await ContentBudget.FitsAsync(db, adding, content, cancel))
                {
                    return ContentFull();
                }

                var now = time.GetUtcNow().UtcDateTime;
                var (source, owner) = await TypedInByOwnerAsync(db, cancel);
                var person = new Person
                {
                    Name = text.Name,
                    Description = text.Description,
                    SourceId = source,
                    AddedById = owner,
                    CreatedAt = now,
                    UpdatedAt = now,
                };
                db.People.Add(person);
                if (body.FirstLink is { } link)
                {
                    db.Links.Add(Link.Between(person.Id, link.PersonId, link.Kind, source, owner, now));
                }

                return TypedResults.Created($"/api/people/{person.Id}", new GraphPerson(person.Id, person.Name, null));
            },
            cancel);
    }

    private static async Task<Results<Ok<GraphPerson>, NotFound, ValidationProblem>> ChangeAsync(
        string id, PersonChange body, GraphStore store, ContentLimit content, TimeProvider time, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var personId))
        {
            return TypedResults.NotFound();
        }

        var text = PersonText.Read(body.Name, body.Description);
        if (text.Problems.Count > 0)
        {
            return TypedResults.ValidationProblem(text.Problems);
        }

        return await store.ChangeAsync<Results<Ok<GraphPerson>, NotFound, ValidationProblem>>(
            async db =>
            {
                if (await db.People.FindAsync([personId], cancel) is not { } person)
                {
                    return TypedResults.NotFound();
                }

                var growth = ContentBudget.BytesOf(text.Name, text.Description, SearchName.From(text.Name))
                    - ContentBudget.BytesOf(person.Name, person.Description, person.SearchName);
                if (!await ContentBudget.FitsAsync(db, growth, content, cancel))
                {
                    return ContentFull();
                }

                person.Name = text.Name;
                person.Description = text.Description;
                if (db.Entry(person).State == EntityState.Modified)
                {
                    person.UpdatedAt = time.GetUtcNow().UtcDateTime;
                }

                return TypedResults.Ok(new GraphPerson(person.Id, person.Name, await PhotoOfAsync(db, personId, cancel)));
            },
            cancel);
    }

    /// <summary>The database also deletes the photo and the links of this person, and the evidence on those links.</summary>
    private static async Task<Results<NoContent, NotFound>> DeleteAsync(
        string id, GraphStore store, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var personId))
        {
            return TypedResults.NotFound();
        }

        return await store.ChangeAsync<Results<NoContent, NotFound>>(
            async db =>
            {
                if (await db.People.FindAsync([personId], cancel) is not { } person)
                {
                    return TypedResults.NotFound();
                }

                db.People.Remove(person);
                return TypedResults.NoContent();
            },
            cancel);
    }

    /// <summary>Adds the link between two people, or changes its kind.</summary>
    private static async Task<Results<NoContent, NotFound, ValidationProblem>> SaveLinkAsync(
        string id, string otherId, LinkChange body, GraphStore store, TimeProvider time, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var one) || !PersonId.TryRead(otherId, out var other))
        {
            return TypedResults.NotFound();
        }

        if (one == other)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(otherId)] = ["A person cannot be linked to themselves."],
            });
        }

        return await store.ChangeAsync<Results<NoContent, NotFound, ValidationProblem>>(
            async db =>
            {
                var now = time.GetUtcNow().UtcDateTime;
                if (await FindLinkAsync(db, one, other, cancel) is { } link)
                {
                    if (link.Kind != body.Kind)
                    {
                        link.Kind = body.Kind;
                        link.UpdatedAt = now;
                    }

                    return TypedResults.NoContent();
                }

                if (await db.People.CountAsync(p => p.Id == one || p.Id == other, cancel) != 2)
                {
                    return TypedResults.NotFound();
                }

                var (source, owner) = await TypedInByOwnerAsync(db, cancel);
                db.Links.Add(Link.Between(one, other, body.Kind, source, owner, now));
                return TypedResults.NoContent();
            },
            cancel);
    }

    private static async Task<Results<NoContent, NotFound>> DeleteLinkAsync(
        string id, string otherId, GraphStore store, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var one) || !PersonId.TryRead(otherId, out var other))
        {
            return TypedResults.NotFound();
        }

        return await store.ChangeAsync<Results<NoContent, NotFound>>(
            async db =>
            {
                if (await FindLinkAsync(db, one, other, cancel) is not { } link)
                {
                    return TypedResults.NotFound();
                }

                db.Links.Remove(link);
                return TypedResults.NoContent();
            },
            cancel);
    }

    /// <summary>The graph has as much text as a backup can hold. See ContentBudget (finding A, attacker review 1).</summary>
    public static ValidationProblem ContentFull(string field = "name") => TypedResults.ValidationProblem(new Dictionary<string, string[]>
    {
        [field] = ["The graph has reached the amount of text it can hold. Remove some people or evidence first, so that backups keep working."],
    });

    private static Task<Guid?> PhotoOfAsync(HandshakesDb db, Guid personId, CancellationToken cancel) =>
        db.Pictures.Where(p => p.PersonId == personId).Select(p => (Guid?)p.Id).SingleOrDefaultAsync(cancel);

    public static Task<Link?> FindLinkAsync(HandshakesDb db, Guid one, Guid other, CancellationToken cancel) =>
        db.Links.SingleOrDefaultAsync(
            l => (l.PersonAId == one && l.PersonBId == other) || (l.PersonAId == other && l.PersonBId == one), cancel);

    public static async Task<(Guid Source, Guid Owner)> TypedInByOwnerAsync(HandshakesDb db, CancellationToken cancel) => (
        await db.Sources.Where(s => s.Kind == SourceKind.Manual).OrderBy(s => s.Id).Select(s => s.Id).FirstAsync(cancel),
        await db.Contributors.OrderBy(c => c.Id).Select(c => c.Id).FirstAsync(cancel));
}
