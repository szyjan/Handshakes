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

/// <summary>The shortest known path from the main person to the target. There are no people on it if no path is known.</summary>
/// <param name="OthersExist">Whether other paths have the same length.</param>
public record PathToTarget(
    GraphPerson Target, IReadOnlyList<GraphPerson> People, IReadOnlyList<GraphLink> Links, bool OthersExist);

/// <summary>The graph around the main person, who is null if there is nobody yet.</summary>
/// <param name="Links">The links of the main person.</param>
/// <param name="Path">Null if there is no target, or if the target is not in the graph.</param>
public record GraphAround(
    GraphPerson? Main,
    IReadOnlyList<Orbit> Orbits,
    IReadOnlyList<GraphLink> Links,
    UnchartedPeople Uncharted,
    PathToTarget? Path);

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
        GraphStore store,
        string? mainPersonId = null,
        string? targetPersonId = null,
        bool handshakesOnly = false,
        bool showUncharted = false)
    {
        var graph = store.Current;
        Guid mainId = default, targetId = default;
        if (mainPersonId is not null && !TryReadId(mainPersonId, out mainId))
        {
            return NotAnId(nameof(mainPersonId));
        }

        if (targetPersonId is not null && !TryReadId(targetPersonId, out targetId))
        {
            return NotAnId(nameof(targetPersonId));
        }

        if ((mainPersonId is null ? graph.DefaultMain : graph.Find(mainId)) is not { } main)
        {
            return mainPersonId is null
                ? TypedResults.Ok(new GraphAround(null, [], [], new UnchartedPeople(0, []), null))
                : TypedResults.NotFound();
        }

        var target = targetPersonId is null ? null : graph.Find(targetId);
        var path = target is null ? null : ShortestPath.Find(main, target.Value, graph, handshakesOnly);
        HashSet<int> alwaysShown = [.. path?.People ?? []];
        if (target is not null)
        {
            alwaysShown.Add(target.Value);
        }

        var orbits = Orbits.Around(main, graph, handshakesOnly);
        var shown = OrbitLimits.Select((limit, i) => Pick(orbits[i + 1], limit, alwaysShown)).ToList();
        var drawn = shown[0].ToHashSet();
        var links = new List<GraphLink>(drawn.Count);
        foreach (var (person, kind) in graph.NeighboursOf(main))
        {
            if (drawn.Contains(person))
            {
                links.Add(ToLink(main, person, kind));
            }
        }

        return TypedResults.Ok(new GraphAround(
            ToPerson(main),
            [.. shown.Select((people, i) => new Orbit(i + 1, orbits[i + 1].Count, [.. people.Select(ToPerson)]))],
            links,
            new UnchartedPeople(
                orbits.Uncharted.Count,
                [.. Pick(orbits.Uncharted, showUncharted ? UnchartedLimit : 0, alwaysShown).Select(ToPerson)]),
            target is null ? null : new PathToTarget(
                ToPerson(target.Value),
                [.. (path?.People ?? []).Select(ToPerson)],
                [.. (path?.Links ?? []).Select((kind, i) => ToLink(path!.People[i], path.People[i + 1], kind))],
                path?.OthersExist ?? false)));

        GraphPerson ToPerson(int person) => new(graph.IdOf(person), graph.NameOf(person));
        GraphLink ToLink(int from, int to, LinkKind kind) => new(graph.IdOf(from), graph.IdOf(to), kind);
    }

    // The length matters too, because TryParseExact ignores spaces and line breaks around the ID.
    private static bool TryReadId(string text, out Guid id)
    {
        id = default;
        return text.Length == 36 && Guid.TryParseExact(text, "D", out id);
    }

    private static ValidationProblem NotAnId(string name) => TypedResults.ValidationProblem(
        new Dictionary<string, string[]> { [name] = ["This is not the ID of a person."] });

    /// <summary>
    /// Picks people evenly over the whole list, and keeps their order. Someone who must be shown takes the place
    /// of the nearest other person, so there are only more people than the limit if all of them must be shown.
    /// </summary>
    public static List<int> Pick(IReadOnlyList<int> people, int limit, IReadOnlySet<int> alwaysShown)
    {
        var count = Math.Min(limit, people.Count);
        var places = Enumerable.Range(0, count).Select(i => (int)((long)i * people.Count / count)).ToList();
        if (alwaysShown.Count > 0 && count < people.Count)
        {
            for (var place = 0; place < people.Count; place++)
            {
                if (!alwaysShown.Contains(people[place]) || places.Contains(place))
                {
                    continue;
                }

                var others = places.Where(p => !alwaysShown.Contains(people[p])).ToList();
                if (others.Count > 0)
                {
                    places.Remove(others.MinBy(p => Math.Abs(p - place)));
                }

                places.Add(place);
            }

            places.Sort();
        }

        return [.. places.Select(p => people[p])];
    }
}
