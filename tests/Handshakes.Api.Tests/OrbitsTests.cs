using System.Globalization;
using Handshakes.Api.Data;
using Handshakes.Api.Graph;

namespace Handshakes.Api.Tests;

/// <summary>Orbits in small graphs made by hand. People are numbered, and their IDs are in the same order.</summary>
public class OrbitsTests
{
    internal static Guid Id(int person) => new($"{person:x8}-0000-7000-8000-000000000000");

    internal static PeopleGraph Graph(int people, string links, int? owner = null) => new(
        [.. Enumerable.Range(0, people).Select(i => (Id(i), $"Person {i}"))],
        [.. links.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(link =>
        {
            // "1-2" is a handshake, "1~2" means they met.
            var ends = link.Split('-', '~');
            return (Id(int.Parse(ends[0], CultureInfo.InvariantCulture)), Id(int.Parse(ends[1], CultureInfo.InvariantCulture)), link.Contains('-') ? LinkKind.Handshake : LinkKind.Met);
        })],
        owner is { } o ? Id(o) : null);

    private const string Chain = "0-1 1-2 2-3 3-4 4-5 5-6 6-7 7-8";

    [Fact]
    public void Everyone_in_a_chain_is_one_orbit_further_and_seven_or_more_share_the_distant_orbit()
    {
        var orbits = Orbits.Around(0, Graph(10, Chain), handshakesOnly: false);

        for (var distance = 1; distance <= 6; distance++)
        {
            Assert.Equal([distance], orbits[distance]);
        }

        Assert.Equal([7, 8], orbits[Orbits.Distant]);
        Assert.Equal([9], orbits.Uncharted);
    }

    [Fact]
    public void Another_main_person_has_other_orbits()
    {
        var orbits = Orbits.Around(4, Graph(10, Chain), handshakesOnly: false);
        Assert.Equal([3, 5], orbits[1]);
        Assert.Equal([0, 8], orbits[4]);
        Assert.Empty(orbits[5]);
    }

    [Fact]
    public void The_shortest_way_counts()
    {
        var orbits = Orbits.Around(0, Graph(5, "0-1 1-2 2-3 3-4 0-4"), handshakesOnly: false);
        Assert.Equal([1, 4], orbits[1]);
        Assert.Equal([2, 3], orbits[2]);
    }

    [Fact]
    public void Handshakes_only_takes_the_longer_way_and_can_leave_people_uncharted()
    {
        var graph = Graph(5, "0-1 1-2 0~2 2~3 3-4");

        var everything = Orbits.Around(0, graph, handshakesOnly: false);
        Assert.Equal([1, 2], everything[1]);
        Assert.Equal([3], everything[2]);
        Assert.Empty(everything.Uncharted);

        var handshakes = Orbits.Around(0, graph, handshakesOnly: true);
        Assert.Equal([1], handshakes[1]);
        Assert.Equal([2], handshakes[2]);
        Assert.Equal([3, 4], handshakes.Uncharted);
    }

    [Fact]
    public void People_on_an_orbit_are_in_the_order_of_those_who_connect_them()
    {
        // 3 and 6 are known through 1, and 4 and 5 through 2.
        var orbits = Orbits.Around(0, Graph(7, "0-2 0-1 2-4 1-6 2-5 1-3"), handshakesOnly: false);
        Assert.Equal([3, 6, 4, 5], orbits[2]);
    }

    [Fact]
    public void The_first_main_person_is_the_owner_or_else_whoever_has_the_most_links()
    {
        Assert.Equal(3, Graph(4, "0-1 1-2", owner: 3).DefaultMain);
        Assert.Equal(1, Graph(4, "0-1 1-2").DefaultMain);
        Assert.Equal(0, Graph(4, "0-1 2-3").DefaultMain);
        Assert.Null(Graph(0, "").DefaultMain);
    }
}
