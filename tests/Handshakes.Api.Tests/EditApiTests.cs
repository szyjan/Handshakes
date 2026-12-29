using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Handshakes.Api.Graph;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Handshakes.Api.Tests;

public sealed class EditApiTests : IAsyncDisposable
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;
    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private readonly TestApp _app = new();
    private readonly HttpClient _client;

    public EditApiTests() => _client = _app.CreateClient();

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _app.DeleteFolder();
    }

    private async Task<Guid> AddAsync(string name, Guid? linkedTo = null, LinkKind kind = LinkKind.Handshake)
    {
        var body = new NewPerson(name, null, linkedTo is { } other ? new FirstLink(other, kind) : null);
        var answer = await _client.PostAsJsonAsync("/api/people", body, Json, Cancel);
        Assert.Equal(HttpStatusCode.Created, answer.StatusCode);
        var added = (await answer.Content.ReadFromJsonAsync<GraphPerson>(Json, Cancel))!;
        Assert.Equal($"/api/people/{added.Id}", answer.Headers.Location?.ToString());
        return added.Id;
    }

    private async Task<PersonDetails> GetAsync(Guid id) =>
        (await _client.GetFromJsonAsync<PersonDetails>($"/api/people/{id}", Json, Cancel))!;

    private async Task<GraphAround> GraphAsync(Guid main) =>
        (await _client.GetFromJsonAsync<GraphAround>($"/api/graph?mainPersonId={main}", Json, Cancel))!;

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string address, string? json = null) =>
        _client.SendAsync(
            new HttpRequestMessage(method, address)
            {
                Content = json is null ? null : new StringContent(json, Encoding.UTF8, "application/json"),
            },
            Cancel);

    [Fact]
    public async Task A_new_person_is_on_the_graph_at_once_and_after_a_restart()
    {
        var ada = await AddAsync("Ada");
        var ben = await AddAsync("  Ben Łódz ", ada, LinkKind.Met);

        Assert.Equal([new GraphPerson(ben, "Ben Łódz", null)], (await GraphAsync(ada)).Orbits[0].People);
        await _app.WithDbAsync(async db =>
        {
            var saved = await db.People.SingleAsync(p => p.Id == ben);
            Assert.Equal("ben lodz", saved.SearchName);
            Assert.Equal(TestApp.Now, saved.CreatedAt);
            Assert.Equal(SourceKind.Manual, (await db.Sources.SingleAsync(s => s.Id == saved.SourceId)).Kind);
        });

        await _app.DisposeAsync();
        await using var again = new TestApp(_app.Folder);
        var graph = await again.CreateClient().GetFromJsonAsync<GraphAround>($"/api/graph?mainPersonId={ada}", Json, Cancel);
        Assert.Equal([new GraphLink(ada, ben, LinkKind.Met)], graph!.Links);
    }

    [Fact]
    public async Task Details_list_the_links_from_both_sides_in_order_of_name()
    {
        var ada = await AddAsync("Ada");
        var zoe = await AddAsync("Zoe", ada);
        var lukasz = await AddAsync("Łukasz", ada, LinkKind.Met);
        var max = await AddAsync("Max", ada);

        var details = await GetAsync(ada);
        Assert.Equal(
            [
                new PersonLink(lukasz, "Łukasz", LinkKind.Met, 0),
                new PersonLink(max, "Max", LinkKind.Handshake, 0),
                new PersonLink(zoe, "Zoe", LinkKind.Handshake, 0),
            ],
            details.Links);
        Assert.Equal([new PersonLink(ada, "Ada", LinkKind.Handshake, 0)], (await GetAsync(zoe)).Links);
    }

    [Fact]
    public async Task A_person_can_be_changed_and_deleted_with_their_links()
    {
        var ada = await AddAsync("Ada");
        var ben = await AddAsync("Ben", ada);

        var answer = await SendAsync(HttpMethod.Put, $"/api/people/{ben}", """{"name":"Benek","description":" from work "}""");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal("from work", (await GetAsync(ben)).Description);
        Assert.Equal("Benek", (await GraphAsync(ada)).Orbits[0].People.Single().Name);

        await SendAsync(HttpMethod.Put, $"/api/people/{ben}", """{"name":"Benek","description":null}""");
        Assert.Null((await GetAsync(ben)).Description);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/api/people/{ben}")).StatusCode);
        Assert.Empty((await GetAsync(ada)).Links);
        Assert.Equal(0, (await GraphAsync(ada)).Orbits[0].Total);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/api/people/{ben}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Delete, $"/api/people/{ben}")).StatusCode);
    }

    [Fact]
    public async Task A_link_is_added_upgraded_and_deleted_from_either_side()
    {
        var ada = await AddAsync("Ada");
        var ben = await AddAsync("Ben");

        await SendAsync(HttpMethod.Put, $"/api/people/{ada}/links/{ben}", """{"kind":"met"}""");
        Assert.Equal(LinkKind.Met, (await GraphAsync(ada)).Links.Single().Kind);

        await SendAsync(HttpMethod.Put, $"/api/people/{ben}/links/{ada}", """{"kind":"handshake"}""");
        Assert.Equal(LinkKind.Handshake, (await GraphAsync(ada)).Links.Single().Kind);

        var answer = await SendAsync(HttpMethod.Delete, $"/api/people/{ben}/links/{ada}");
        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        Assert.Empty((await GraphAsync(ada)).Links);
        answer = await SendAsync(HttpMethod.Delete, $"/api/people/{ada}/links/{ben}");
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Fact]
    public async Task Changes_at_the_same_time_all_reach_the_graph()
    {
        var ada = await AddAsync("Ada");
        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => AddAsync($"Friend {i}", ada)));
        Assert.Equal(20, (await GraphAsync(ada)).Orbits[0].Total);
    }

    [Fact]
    public async Task A_change_that_fails_leaves_the_database_and_the_graph_as_they_were()
    {
        var ada = await AddAsync("Ada");
        var store = _app.Services.GetRequiredService<GraphStore>();
        var before = store.Current;
        using var stop = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ChangeAsync(
            async db =>
            {
                db.People.Remove((await db.People.FindAsync([ada], Cancel))!);
                await stop.CancelAsync();
                return true;
            },
            stop.Token));

        Assert.Same(before, store.Current);
        Assert.Equal("Ada", (await GetAsync(ada)).Name);
        await AddAsync("Ben", ada);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"name":null}""")]
    [InlineData("""{"name":"Ada"}""")]
    [InlineData("""{"name":"Ada","descripton":"x"}""")]
    [InlineData("""{"name":"Ada","description":null,"id":"x"}""")]
    [InlineData("""{"name":"","description":null}""")]
    [InlineData("""{"name":" \n ","description":null}""")]
    [InlineData("""{"name":"\u200b","description":null}""")]
    [InlineData("""{"name":"Ada\nBen","description":null}""")]
    [InlineData("""{"name":"Ada\u0000","description":null}""")]
    [InlineData("""{"name":"Ada\u2028Ben","description":null}""")]
    [InlineData("""{"name":"Ada\u202eneB","description":null}""")]
    [InlineData("""{"name":"Ada\ufffe","description":null}""")]
    [InlineData("""{"name":"Ada\ud83d","description":null}""")]
    [InlineData("""{"name":"Ada","description":"one\ntwo"}""")]
    [InlineData("""{"name":5,"description":null}""")]
    [InlineData("""not json""")]
    public async Task A_bad_person_is_refused_and_changes_nothing(string json)
    {
        var ada = await AddAsync("Ada");
        await SendAsync(HttpMethod.Put, $"/api/people/{ada}", """{"name":"Ada","description":"from work"}""");

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, "/api/people", json)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, $"/api/people/{ada}", json)).StatusCode);

        Assert.Equal("from work", (await GetAsync(ada)).Description);
        await _app.WithDbAsync(async db => Assert.Equal(1, await db.People.CountAsync()));
    }

    [Fact]
    public async Task Names_have_a_longest_length_and_no_special_meaning()
    {
        await AddAsync(new string('a', EditEndpoints.MaxNameLength));
        var tooLong = JsonSerializer.Serialize(new PersonChange(new string('a', EditEndpoints.MaxNameLength + 1), null), Json);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, "/api/people", tooLong)).StatusCode);

        const string name = "<b>x</b>'); DROP TABLE People;--";
        Assert.Equal(name, (await GetAsync(await AddAsync(name))).Name);
        Assert.Equal("山田 👩‍🚀", (await GetAsync(await AddAsync("山田 👩‍🚀"))).Name);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"kind":null}""")]
    [InlineData("""{"kind":0}""")]
    [InlineData("""{"kind":"0"}""")]
    [InlineData("""{"kind":"friend"}""")]
    [InlineData("""{"kind":"met\n; DROP TABLE Links"}""")]
    public async Task A_bad_kind_is_refused(string json)
    {
        var ada = await AddAsync("Ada");
        var ben = await AddAsync("Ben");
        var answer = await SendAsync(HttpMethod.Put, $"/api/people/{ada}/links/{ben}", json);
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Empty((await GetAsync(ada)).Links);
    }

    [Fact]
    public async Task A_link_needs_two_different_people_who_exist()
    {
        var ada = await AddAsync("Ada");
        var nobody = Guid.CreateVersion7();
        async Task<HttpStatusCode> LinkAsync(string one, string other) =>
            (await SendAsync(HttpMethod.Put, $"/api/people/{one}/links/{other}", """{"kind":"met"}""")).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await LinkAsync($"{ada}", $"{ada}"));
        Assert.Equal(HttpStatusCode.NotFound, await LinkAsync($"{ada}", $"{nobody}"));
        Assert.Equal(HttpStatusCode.NotFound, await LinkAsync($"{nobody}", $"{ada}"));
        Assert.Equal(HttpStatusCode.NotFound, await LinkAsync($"{ada}", $"{nobody}%0A"));

        var orphan = JsonSerializer.Serialize(new NewPerson("Ben", null, new FirstLink(nobody, LinkKind.Met)), Json);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, "/api/people", orphan)).StatusCode);
        await _app.WithDbAsync(async db => Assert.Equal(1, await db.People.CountAsync()));
    }

    [Theory]
    [InlineData("cross-site", null, false)]
    [InlineData("same-site", null, false)]
    [InlineData("none", null, false)]
    [InlineData("cross-site", "http://localhost", false)]
    [InlineData(null, "null", false)]
    [InlineData(null, "https://example.com", false)]
    [InlineData(null, "http://localhost.example.com", false)]
    [InlineData(null, "http://localhost:3000", false)]
    [InlineData(null, "http://localhost", true)]
    [InlineData("same-origin", "http://localhost:5173", true)]
    [InlineData(null, null, true)]
    public async Task Only_the_page_of_the_app_can_change_something(string? site, string? origin, bool allowed)
    {
        var ada = await AddAsync("Ada");
        var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/people/{ada}");
        if (site is not null)
        {
            request.Headers.Add("Sec-Fetch-Site", site);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        var answer = await _client.SendAsync(request, Cancel);

        Assert.Equal(allowed ? HttpStatusCode.NoContent : HttpStatusCode.Forbidden, answer.StatusCode);
        await _app.WithDbAsync(async db => Assert.Equal(allowed ? 0 : 1, await db.People.CountAsync()));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/api/people")]
    public async Task Other_websites_cannot_show_the_page_inside_theirs(string address)
    {
        var answer = await _client.GetAsync(address, Cancel);
        Assert.Contains("frame-ancestors 'none'", Assert.Single(answer.Headers.GetValues("Content-Security-Policy")));
    }

    // Finding B of the first attacker review: a name must not hide invisible or direction-forcing characters.
    [Theory]
    [InlineData("Viktor \u200fKowalsky")] // right-to-left mark, reverses the text after it
    [InlineData("Jan\u200bKowal")] // zero-width space
    [InlineData("name\u00adwith\u00adsoft\u00adhyphens")] // soft hyphens, invisible
    [InlineData("\u3164")] // Hangul filler: counts as a letter but renders blank
    public async Task A_name_with_invisible_or_directional_characters_is_refused(string name)
    {
        var answer = await _client.PostAsJsonAsync("/api/people", new NewPerson(name, null), Json, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        await _app.WithDbAsync(async db => Assert.False(await db.People.AnyAsync(Cancel)));
    }

    private async Task<long> ContentBytesAsync()
    {
        long bytes = 0;
        await _app.WithDbAsync(async db => bytes = await ContentBudget.CurrentBytesAsync(db, Cancel));
        return bytes;
    }

    private WebApplicationFactory<Program> WithBudget(long bytes) => _app.WithWebHostBuilder(b => b.ConfigureTestServices(
        s => s.Replace(ServiceDescriptor.Singleton(new ContentLimit(bytes)))));

    // Finding A: a write cannot grow the database past what a backup can hold, so backups, merges and restores keep
    // working. The budget is the whole file minus pictures, so even many tiny rows are caught, not just large text.
    [Fact]
    public async Task A_person_is_refused_when_it_would_push_the_database_over_the_budget()
    {
        var baseline = await ContentBytesAsync();

        await using var tight = WithBudget(baseline);
        var refused = await tight.CreateClient().PostAsJsonAsync("/api/people", new NewPerson("Ada", null), Json, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        await _app.WithDbAsync(async db => Assert.False(await db.People.AnyAsync(Cancel)));

        await using var roomy = WithBudget(baseline + 1_000_000);
        var ok = await roomy.CreateClient().PostAsJsonAsync("/api/people", new NewPerson("Ada", null), Json, Cancel);
        Assert.Equal(HttpStatusCode.Created, ok.StatusCode);
    }

    // Finding A, change path: a growing edit is refused once full, but a shrinking edit is always allowed, so the owner
    // can still edit and delete to recover.
    [Fact]
    public async Task Growing_a_person_over_the_budget_is_refused_but_shrinking_is_allowed()
    {
        var ada = await AddAsync(new string('a', 100));
        await using var tight = WithBudget(await ContentBytesAsync());
        var client = tight.CreateClient();

        var grow = await client.PutAsJsonAsync(
            $"/api/people/{ada}", new PersonChange(new string('a', 200), new string('b', 300)), Json, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, grow.StatusCode);

        var shrink = await client.PutAsJsonAsync($"/api/people/{ada}", new PersonChange("a", null), Json, Cancel);
        Assert.Equal(HttpStatusCode.OK, shrink.StatusCode);
    }
}
