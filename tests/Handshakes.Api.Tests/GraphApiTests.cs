using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Handshakes.Api.Graph;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Handshakes.Api.Tests;

public sealed class GraphApiTests : IAsyncDisposable
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;
    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private readonly TestApp _app = new();

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _app.DeleteFolder();
    }

    private async Task<GraphAround> GetAsync(string query = "") =>
        (await _app.CreateClient().GetFromJsonAsync<GraphAround>($"/api/graph?{query}", Json, Cancel))!;

    /// <summary>Saves people, and links between them given by their places in the list.</summary>
    private async Task<List<Person>> SaveAsync(int count, params (int One, int Other, LinkKind Kind)[] links)
    {
        List<Person> people = [];
        await _app.WithDbAsync(async db =>
        {
            var source = await db.Sources.SingleAsync(Cancel);
            var owner = await db.Contributors.SingleAsync(Cancel);
            people.AddRange(Enumerable.Range(0, count).Select(i => new Person
            {
                Id = OrbitsTests.Id(i),
                Name = $"Person {i}",
                SourceId = source.Id,
                AddedById = owner.Id,
                CreatedAt = TestApp.Now,
                UpdatedAt = TestApp.Now,
            }));
            db.People.AddRange(people);
            db.Links.AddRange(links.Select(l =>
                Link.Between(people[l.One].Id, people[l.Other].Id, l.Kind, source.Id, owner.Id, TestApp.Now)));
            await db.SaveChangesAsync(Cancel);
        });
        await _app.Services.GetRequiredService<GraphStore>().LoadAsync(Cancel);
        return people;
    }

    [Fact]
    public async Task An_empty_graph_has_no_main_person()
    {
        var graph = await GetAsync();
        Assert.Null(graph.Main);
        Assert.Empty(graph.Orbits);
    }

    [Fact]
    public async Task Shows_the_people_around_the_chosen_main_person()
    {
        var people = await SaveAsync(4, (0, 1, LinkKind.Handshake), (1, 2, LinkKind.Met));

        var graph = await GetAsync($"mainPersonId={people[2].Id}");

        Assert.Equal(new GraphPerson(people[2].Id, "Person 2", null), graph.Main);
        Assert.Equal([1, 1, 0, 0, 0, 0, 0], graph.Orbits.Select(o => o.Total));
        Assert.Equal([new GraphPerson(people[1].Id, "Person 1", null)], graph.Orbits[0].People);
        Assert.Equal([new GraphLink(people[2].Id, people[1].Id, LinkKind.Met)], graph.Links);
        Assert.Equal(1, graph.Uncharted.Total);
        Assert.Empty(graph.Uncharted.People);
    }

    [Fact]
    public async Task The_switches_hide_met_links_and_show_uncharted_people()
    {
        var people = await SaveAsync(3, (0, 1, LinkKind.Handshake), (0, 2, LinkKind.Met));

        var graph = await GetAsync($"mainPersonId={people[0].Id}&handshakesOnly=true&showUncharted=true");

        Assert.Equal([people[1].Id], graph.Links.Select(l => l.To));
        Assert.Equal([new GraphPerson(people[2].Id, "Person 2", null)], graph.Uncharted.People);
    }

    [Fact]
    public async Task The_owner_is_the_first_main_person()
    {
        var people = await SaveAsync(3, (0, 1, LinkKind.Handshake));
        await _app.WithDbAsync(db => db.Contributors.ExecuteUpdateAsync(c => c.SetProperty(x => x.PersonId, people[2].Id), Cancel));
        await _app.Services.GetRequiredService<GraphStore>().LoadAsync(Cancel);

        Assert.Equal(people[2].Id, (await GetAsync()).Main!.Id);
    }

    [Fact]
    public async Task Crowded_orbits_show_some_people_and_count_all()
    {
        // 130 people around the main person, and 130 without any path.
        var people = await SaveAsync(261, [.. Enumerable.Range(1, 130).Select(i => (0, i, LinkKind.Handshake))]);

        var graph = await GetAsync($"mainPersonId={people[0].Id}&showUncharted=true");

        var orbit = graph.Orbits[0];
        Assert.Equal(130, orbit.Total);
        Assert.Equal(GraphEndpoints.OrbitLimits[0], orbit.People.Distinct().Count());
        Assert.Equal(orbit.People.Select(p => p.Id).Order(), graph.Links.Select(l => l.To).Order());
        Assert.Equal(130, graph.Uncharted.Total);
        Assert.Equal(GraphEndpoints.UnchartedLimit, graph.Uncharted.People.Distinct().Count());
    }

    [Fact]
    public async Task A_path_shows_everyone_on_it_even_on_a_crowded_orbit()
    {
        // 130 people around the main person, and a chain of ten behind the one with the highest rank.
        var crowdedOut = Enumerable.Range(1, 130).MaxBy(i => OrbitsTests.Id(i).GetHashCode());
        var people = await SaveAsync(141, [
            .. Enumerable.Range(1, 130).Select(i => (0, i, LinkKind.Handshake)),
            (crowdedOut, 131, LinkKind.Met),
            .. Enumerable.Range(131, 9).Select(i => (i, i + 1, LinkKind.Met)),
        ]);
        var before = await GetAsync($"mainPersonId={people[0].Id}");
        Assert.DoesNotContain(people[crowdedOut].Id, before.Orbits[0].People.Select(p => p.Id));

        var graph = await GetAsync($"mainPersonId={people[0].Id}&targetPersonId={people[140].Id}");

        int[] expected = [0, crowdedOut, .. Enumerable.Range(131, 10)];
        Assert.Equal(expected.Select(i => people[i].Id), graph.Path!.People.Select(p => p.Id));
        Assert.Equal(new GraphPerson(people[140].Id, "Person 140", null), graph.Path.Target);
        Assert.Equal([LinkKind.Handshake, .. Enumerable.Repeat(LinkKind.Met, 10)], graph.Path.Links.Select(l => l.Kind));
        Assert.Equal(graph.Path.People.Skip(1).Select(p => p.Id), graph.Path.Links.Select(l => l.To));
        Assert.False(graph.Path.OthersExist);

        var drawn = graph.Orbits.SelectMany(o => o.People).Append(graph.Main!).ToHashSet();
        Assert.All(graph.Path.People, p => Assert.Contains(p, drawn));
        Assert.Equal(GraphEndpoints.OrbitLimits[0], graph.Orbits[0].People.Count);
    }

    [Fact]
    public async Task Without_a_known_path_the_target_is_still_shown()
    {
        var people = await SaveAsync(3, (0, 1, LinkKind.Handshake));

        var graph = await GetAsync($"mainPersonId={people[0].Id}&targetPersonId={people[2].Id}");

        Assert.Empty(graph.Path!.People);
        Assert.Equal([graph.Path.Target], graph.Uncharted.People);
    }

    [Fact]
    public async Task There_is_no_path_without_a_target_or_to_an_unknown_person()
    {
        await SaveAsync(2, (0, 1, LinkKind.Handshake));
        Assert.Null((await GetAsync()).Path);
        Assert.Null((await GetAsync($"targetPersonId={Guid.NewGuid()}")).Path);
    }

    [Fact]
    public async Task An_unknown_person_is_not_found()
    {
        await SaveAsync(1);
        var answer = await _app.CreateClient().GetAsync($"/api/graph?mainPersonId={Guid.NewGuid()}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Theory]
    [InlineData("mainPersonId=")]
    [InlineData("mainPersonId=junk")]
    [InlineData("mainPersonId={0}%0A")]
    [InlineData("mainPersonId=%0A{0}")]
    [InlineData("mainPersonId=%7B{0}%7D")]
    [InlineData("mainPersonId={0}x")]
    [InlineData("mainPersonId={0}%00")]
    [InlineData("mainPersonId={0}';DROP TABLE People")]
    [InlineData("targetPersonId=junk")]
    [InlineData("targetPersonId={0}%0A")]
    [InlineData("handshakesOnly=perhaps")]
    public async Task Bad_values_are_refused(string query)
    {
        var people = await SaveAsync(1);
        var answer = await _app.CreateClient().GetAsync("/api/graph?" + query.Replace("{0}", people[0].Id.ToString()), Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }
}
