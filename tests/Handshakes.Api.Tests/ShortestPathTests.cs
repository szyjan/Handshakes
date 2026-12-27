using Handshakes.Api.Features;
using Handshakes.Api.Graph;

namespace Handshakes.Api.Tests;

/// <summary>Paths in small graphs made by hand, written as in <see cref="OrbitsTests"/>: "1-2" is a handshake, "1~2" means they met.</summary>
public class ShortestPathTests
{
    private static ShortestPath? Find(int from, int to, int people, string links, bool handshakesOnly = false) =>
        ShortestPath.Find(from, to, OrbitsTests.Graph(people, links), handshakesOnly);

    [Theory]
    [InlineData("0-1 1-2 2-3 0~3", new[] { 0, 3 }, false)] // shorter wins over more handshakes
    [InlineData("0-1 1~3 0-2 2-3", new[] { 0, 2, 3 }, true)] // then most handshakes
    [InlineData("0-2 2-3 0-1 1-3", new[] { 0, 1, 3 }, true)] // then the lowest ID
    [InlineData("0~1 1-3 0-2 2~3", new[] { 0, 1, 3 }, true)] // the same number of handshakes in another order
    public void Chooses_between_paths_by_the_agreed_rule(string links, int[] expected, bool othersExist)
    {
        var path = Find(0, 3, 4, links)!;
        Assert.Equal(expected, path.People);
        Assert.Equal(expected.Length - 1, path.Links.Count);
        Assert.Equal(othersExist, path.OthersExist);
    }

    [Fact]
    public void Lowest_ids_are_compared_from_the_first_person()
    {
        // 0-1-4-5 and 0-2-3-5 are equally good. The first step decides, seen from either end.
        const string links = "0-1 1-4 4-5 0-2 2-3 3-5";
        Assert.Equal([0, 1, 4, 5], Find(0, 5, 6, links)!.People);
        Assert.Equal([5, 3, 2, 0], Find(5, 0, 6, links)!.People);
    }

    [Fact]
    public void Two_ways_far_from_the_start_also_count_as_other_paths()
    {
        Assert.True(Find(0, 4, 5, "0-1 1-2 1-3 2-4 3-4")!.OthersExist);
        Assert.True(Find(4, 0, 5, "0-1 1-2 1-3 2-4 3-4")!.OthersExist);
    }

    [Fact]
    public void Handshakes_only_takes_the_longer_way_or_finds_none()
    {
        Assert.Equal([0, 1, 2], Find(0, 2, 3, "0-1 1-2 0~2", handshakesOnly: true)!.People);
        Assert.Null(Find(0, 2, 3, "0-1 1~2", handshakesOnly: true));
        Assert.Null(Find(0, 2, 3, "0-1"));
    }

    [Fact]
    public void Is_as_long_as_the_orbits_say_and_follows_real_links()
    {
        var random = new Random(4);
        var links = Enumerable.Range(0, 260).Select(_ => (One: random.Next(150), Other: random.Next(150)))
            .Where(l => l.One < l.Other).Distinct().Select(l => $"{l.One}{(random.Next(2) == 0 ? '-' : '~')}{l.Other}");
        var graph = OrbitsTests.Graph(150, string.Join(' ', links));
        foreach (var handshakesOnly in new[] { false, true })
        {
            var orbits = Orbits.Around(0, graph, handshakesOnly);
            Assert.All(orbits.Uncharted, p => Assert.Null(ShortestPath.Find(0, p, graph, handshakesOnly)));
            for (var distance = 1; distance < Orbits.Distant; distance++)
            {
                foreach (var person in orbits[distance])
                {
                    var path = ShortestPath.Find(0, person, graph, handshakesOnly)!;
                    Assert.Equal(distance, path.Links.Count);
                    for (var i = 0; i < distance; i++)
                    {
                        Assert.Contains(new Neighbour(path.People[i + 1], path.Links[i]), graph.NeighboursOf(path.People[i]).ToArray());
                    }
                }
            }
        }
    }

    [Fact]
    public void A_crowded_orbit_shows_the_lowest_ranks_and_everyone_who_must_be_shown()
    {
        int[] people = [.. Enumerable.Range(0, 100)];
        int[] Pick(int limit, params int[] alwaysShown) =>
            [.. GraphEndpoints.Pick(people, limit, alwaysShown.ToHashSet(), person => (person + 50) % 100)];

        Assert.Equal([50, 51, 52, 53, 54], Pick(5));
        Assert.Equal([41, 42, 50, 51, 52], Pick(5, 41, 42));
        Assert.Equal([1, 2, 3], Pick(2, 1, 2, 3));
        Assert.Equal([7], Pick(0, 7));
        Assert.Equal(people, Pick(100, 7));
    }

    [Fact]
    public void One_new_person_changes_at_most_one_other_place()
    {
        var ranks = Enumerable.Range(0, 1000).Select(_ => Guid.CreateVersion7().GetHashCode()).ToArray();
        List<int> Pick(IEnumerable<int> people) => GraphEndpoints.Pick([.. people], 200, new HashSet<int>(), p => ranks[p]);

        var before = Pick(Enumerable.Range(0, 1000).Where(p => p != 500));
        var after = Pick(Enumerable.Range(0, 1000));
        Assert.True(before.Except(after).Count() <= 1);
    }
}
