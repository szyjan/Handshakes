using System.ComponentModel.DataAnnotations;
using Handshakes.Api.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Features;

public record PersonSummary(Guid Id, string Name, string? Description, int LinkCount);

public record PeoplePage(int Total, IReadOnlyList<PersonSummary> People);

public static class PeopleEndpoints
{
    public static void MapPeople(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/people", ListAsync).WithName("ListPeople").ProducesValidationProblem();

    /// <summary>One page of people, in order of name.</summary>
    private static async Task<Ok<PeoplePage>> ListAsync(
        HandshakesDb db,
        CancellationToken cancel,
        [Range(0, int.MaxValue)] int offset = 0,
        [Range(1, 200)] int limit = 50)
    {
        var total = await db.People.CountAsync(cancel);
        var people = await db.People
            .OrderBy(p => p.SearchName).ThenBy(p => p.Id)
            .Skip(offset).Take(limit)
            .Select(p => new PersonSummary(
                p.Id,
                p.Name,
                p.Description,
                db.Links.Count(l => l.PersonAId == p.Id) + db.Links.Count(l => l.PersonBId == p.Id)))
            .ToListAsync(cancel);
        return TypedResults.Ok(new PeoplePage(total, people));
    }
}
