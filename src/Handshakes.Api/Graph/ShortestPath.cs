using Handshakes.Api.Data;

namespace Handshakes.Api.Graph;

/// <summary>The shortest known path between two people, with both of them on it.</summary>
/// <param name="OthersExist">Whether other paths have the same length.</param>
public record ShortestPath(IReadOnlyList<int> People, IReadOnlyList<LinkKind> Links, bool OthersExist)
{
    /// <summary>
    /// Finds the path, or null if none is known. Of several equally short paths, this is the one with the most handshakes,
    /// and then the one with the lowest IDs, compared in order from the first person.
    /// </summary>
    public static ShortestPath? Find(int from, int to, PeopleGraph graph, bool handshakesOnly)
    {
        // Search outwards from the end, so that everyone knows the best way to it. Then follow the best way from the start.
        var distance = new int[graph.Count];
        var handshakes = new int[graph.Count];
        var severalWays = new bool[graph.Count];
        Array.Fill(distance, -1);
        distance[to] = 0;

        var queue = new Queue<int>([to]);
        while (queue.TryDequeue(out var person))
        {
            if (person == from)
            {
                // Everyone closer to the end has been handled by now, so all equally short paths have been counted.
                return Follow(from, to, graph, handshakesOnly, distance, handshakes, severalWays[from]);
            }

            foreach (var (neighbour, kind) in graph.NeighboursOf(person))
            {
                if (handshakesOnly && kind != LinkKind.Handshake)
                {
                    continue;
                }

                var viaPerson = handshakes[person] + Handshake(kind);
                if (distance[neighbour] < 0)
                {
                    distance[neighbour] = distance[person] + 1;
                    handshakes[neighbour] = viaPerson;
                    severalWays[neighbour] = severalWays[person];
                    queue.Enqueue(neighbour);
                }
                else if (distance[neighbour] == distance[person] + 1)
                {
                    handshakes[neighbour] = Math.Max(handshakes[neighbour], viaPerson);
                    severalWays[neighbour] = true;
                }
            }
        }

        return null;
    }

    private static ShortestPath Follow(
        int from, int to, PeopleGraph graph, bool handshakesOnly, int[] distance, int[] handshakes, bool othersExist)
    {
        List<int> people = [from];
        List<LinkKind> links = [];
        while (people[^1] != to)
        {
            var person = people[^1];

            // Neighbours are in order of ID, so the first one on a best way has the lowest.
            foreach (var (neighbour, kind) in graph.NeighboursOf(person))
            {
                if (distance[neighbour] == distance[person] - 1
                    && handshakes[neighbour] + Handshake(kind) == handshakes[person]
                    && !(handshakesOnly && kind != LinkKind.Handshake))
                {
                    people.Add(neighbour);
                    links.Add(kind);
                    break;
                }
            }
        }

        return new ShortestPath(people, links, othersExist);
    }

    private static int Handshake(LinkKind kind) => kind == LinkKind.Handshake ? 1 : 0;
}
