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

        Assert.Equal(new GraphPerson(people[2].Id, "Person 2"), graph.Main);
        Assert.Equal([1, 1, 0, 0, 0, 0, 0], graph.Orbits.Select(o => o.Total));
        Assert.Equal([new GraphPerson(people[1].Id, "Person 1")], graph.Orbits[0].People);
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
        Assert.Equal([new GraphPerson(people[2].Id, "Person 2")], graph.Uncharted.People);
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
    [InlineData("handshakesOnly=perhaps")]
    public async Task Bad_values_are_refused(string query)
    {
        var people = await SaveAsync(1);
        var answer = await _app.CreateClient().GetAsync("/api/graph?" + query.Replace("{0}", people[0].Id.ToString()), Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }
}
