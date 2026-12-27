using Handshakes.Api.Data;
using Handshakes.Api.Graph;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Handshakes.Api.Features;

public record GraphPerson(Guid Id, string Name);

/// <summary>A link to draw.</summary>
public record GraphLink(Guid From, Guid To, LinkKind Kind);

/// <summary>Some or all of the people at one distance. The last orbit also holds everyone further away.</summary>
public record Orbit(int Distance, int Total, IReadOnlyList<GraphPerson> People);

public record UnchartedPeople(int Total, IReadOnlyList<GraphPerson> People);

/// <summary>The graph around the main person, who is null if there is nobody yet.</summary>
public record GraphAround(
    GraphPerson? Main, IReadOnlyList<Orbit> Orbits, IReadOnlyList<GraphLink> Links, UnchartedPeople Uncharted);

public static class GraphEndpoints
{
    /// <summary>
    /// How many people are drawn on each orbit, starting with orbit 1. Inner orbits are shorter, so fewer people fit.
    /// </summary>
    public static readonly IReadOnlyList<int> OrbitLimits = [100, 150, 200, 250, 300, 300, 300];

    public const int UnchartedLimit = 100;

    public static void MapGraph(this IEndpointRouteBuilder app) => app.MapGet("/api/graph", Get).WithName("GetGraph");

    /// <summary>The people around one main person. Without a main person, the app chooses one.</summary>
    private static Results<Ok<GraphAround>, NotFound, ValidationProblem> Get(
        GraphStore store, string? mainPersonId = null, bool handshakesOnly = false, bool showUncharted = false)
    {
        var graph = store.Current;
        int? main;
        if (mainPersonId is null)
        {
            main = graph.DefaultMain;
            if (main is null)
            {
                return TypedResults.Ok(new GraphAround(null, [], [], new UnchartedPeople(0, [])));
            }
        }
        // The length matters too, because TryParseExact ignores spaces and line breaks around the ID.
        else if (mainPersonId.Length != 36 || !Guid.TryParseExact(mainPersonId, "D", out var id))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["mainPersonId"] = ["This is not the ID of a person."],
            });
        }
        else
        {
            main = graph.Find(id);
            if (main is null)
            {
                return TypedResults.NotFound();
            }
        }

        var orbits = Orbits.Around(main.Value, graph, handshakesOnly);
        var shown = OrbitLimits.Select((limit, i) => Spread(orbits[i + 1], limit)).ToList();
        var drawn = shown[0].ToHashSet();
        var links = new List<GraphLink>(drawn.Count);
        foreach (var (person, kind) in graph.NeighboursOf(main.Value))
        {
            if (drawn.Contains(person))
            {
                links.Add(new GraphLink(graph.IdOf(main.Value), graph.IdOf(person), kind));
            }
        }

        return TypedResults.Ok(new GraphAround(
            ToPerson(main.Value),
            [.. shown.Select((people, i) => new Orbit(i + 1, orbits[i + 1].Count, [.. people.Select(ToPerson)]))],
            links,
            new UnchartedPeople(
                orbits.Uncharted.Count,
                showUncharted ? [.. Spread(orbits.Uncharted, UnchartedLimit).Select(ToPerson)] : [])));

        GraphPerson ToPerson(int person) => new(graph.IdOf(person), graph.NameOf(person));
    }

    /// <summary>Picks at most this many people, evenly over the whole list, and keeps their order.</summary>
    private static List<int> Spread(IReadOnlyList<int> people, int limit)
    {
        var count = Math.Min(limit, people.Count);
        return [.. Enumerable.Range(0, count).Select(i => people[(int)((long)i * people.Count / count)])];
    }
}
