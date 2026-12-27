using Handshakes.Api.Data;

namespace Handshakes.Api.Graph;

/// <summary>How far everyone is from one main person.</summary>
public class Orbits
{
    /// <summary>The shared orbit for everyone this many links away or more.</summary>
    public const int Distant = 7;

    private readonly List<int>[] _orbits;

    private Orbits(List<int>[] orbits, List<int> uncharted) => (_orbits, Uncharted) = (orbits, uncharted);

    /// <summary>
    /// The people on an orbit, 1 to <see cref="Distant"/>. They are in the order of the people who connect them
    /// to the main person, so those who know the same person sit next to each other.
    /// </summary>
    public IReadOnlyList<int> this[int distance] => _orbits[distance];

    /// <summary>The people without a known path to the main person, in order of ID.</summary>
    public IReadOnlyList<int> Uncharted { get; }

    public static Orbits Around(int main, PeopleGraph graph, bool handshakesOnly)
    {
        var orbits = Enumerable.Range(0, Distant + 1).Select(_ => new List<int>()).ToArray();
        var distances = new int[graph.Count];
        Array.Fill(distances, -1);
        distances[main] = 0;

        // Breadth-first: everyone one link away, then two, and so on. The first time we meet someone is the shortest way.
        var queue = new Queue<int>([main]);
        while (queue.TryDequeue(out var person))
        {
            foreach (var (neighbour, kind) in graph.NeighboursOf(person))
            {
                if (distances[neighbour] >= 0 || (handshakesOnly && kind != LinkKind.Handshake))
                {
                    continue;
                }

                distances[neighbour] = distances[person] + 1;
                orbits[Math.Min(distances[neighbour], Distant)].Add(neighbour);
                queue.Enqueue(neighbour);
            }
        }

        return new Orbits(orbits, [.. Enumerable.Range(0, graph.Count).Where(p => distances[p] < 0)]);
    }
}
