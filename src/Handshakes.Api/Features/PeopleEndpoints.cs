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

    /// <summary>
    /// One page of people, in order of name. With a name, only people whose name has every word of it somewhere,
    /// starting with those whose name begins with it. Upper case and accents do not matter.
    /// </summary>
    private static async Task<Results<Ok<PeoplePage>, ValidationProblem>> ListAsync(
        HandshakesDb db,
        CancellationToken cancel,
        [MaxLength(100)] string? name = null,
        [Range(0, int.MaxValue)] int offset = 0,
        [Range(1, 200)] int limit = 50)
    {
        IQueryable<Person> found = db.People;
        var ordered = found.OrderBy(p => p.SearchName);
        if (name is not null)
        {
            string[] words;
            try
            {
                words = SearchName.From(name).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            }
            catch (ArgumentException)
            {
                // Some values are not characters, such as half of an emoji.
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    [nameof(name)] = ["This text has characters that cannot be searched for."],
                });
            }

            if (words.Length == 0)
            {
                return TypedResults.Ok(new PeoplePage(0, []));
            }

            foreach (var word in words)
            {
                found = found.Where(p => p.SearchName.Contains(word));
            }

            var start = string.Join(' ', words);
            ordered = found.OrderByDescending(p => p.SearchName.StartsWith(start)).ThenBy(p => p.SearchName);
        }

        var total = await found.CountAsync(cancel);
        var people = await ordered.ThenBy(p => p.Id)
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
