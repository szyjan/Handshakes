using System.Net;
using System.Net.Http.Json;
using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Handshakes.Api.Sample;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Tests;

public sealed class PeopleApiTests : IAsyncLifetime
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;
    private readonly TestApp _app = new();

    public async ValueTask InitializeAsync() => await _app.WithDbAsync(db => SampleData.AddAsync(db, new TestApp.StoppedClock(), people: 200));

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _app.DeleteFolder();
    }

    private async Task<PeoplePage> GetAsync(string address) =>
        (await _app.CreateClient().GetFromJsonAsync<PeoplePage>(address, Cancel))!;

    [Fact]
    public async Task Pages_cover_everyone_once_in_order_of_name()
    {
        var first = await GetAsync("/api/people?limit=120");
        var second = await GetAsync("/api/people?offset=120&limit=120");
        var all = first.People.Concat(second.People).ToList();

        Assert.Equal(200, first.Total);
        Assert.Equal(200, all.Select(p => p.Id).Distinct().Count());
        var names = all.Select(p => SearchName.From(p.Name)).ToList();
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
    }

    [Fact]
    public async Task Link_counts_include_both_sides_of_a_link()
    {
        var page = await GetAsync("/api/people?limit=200");
        await _app.WithDbAsync(async db => Assert.Equal(2 * await db.Links.CountAsync(), page.People.Sum(p => p.LinkCount)));
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=201")]
    [InlineData("offset=-1")]
    [InlineData("limit=abc")]
    [InlineData("limit=10%0A;DROP TABLE People")]
    [InlineData("name=%EF%BF%BE")]
    [InlineData("name=12345678901234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901")]
    public async Task Bad_paging_is_refused(string query)
    {
        var answer = await _app.CreateClient().GetAsync($"/api/people?{query}", Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }

    [Theory]
    [InlineData("lodz")]
    [InlineData("ŁÓDŹ")]
    [InlineData(" Łodz\n")]
    public async Task Search_ignores_accents_and_upper_case(string name)
    {
        var page = await GetAsync($"/api/people?name={Uri.EscapeDataString(name)}&limit=200");
        Assert.Equal(50, page.Total);
        Assert.Equal(50, page.People.Count);
        Assert.All(page.People, p => Assert.Contains("Łódz", p.Name));
    }

    [Fact]
    public async Task Search_finds_words_in_any_order_and_starts_with_names_that_begin_with_the_text()
    {
        Assert.Equal(["Zofia Łódzewicz"], (await GetAsync("/api/people?name=lodz+zof")).People.Select(p => p.Name));

        var names = (await GetAsync("/api/people?name=ma&limit=200")).People.Select(p => p.Name).ToList();
        var starting = names.TakeWhile(n => n.StartsWith("Ma", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(starting);
        Assert.NotEqual(names.Count, starting.Count);
        Assert.DoesNotContain(names.Skip(starting.Count), n => n.StartsWith("Ma", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("%25")]
    [InlineData("_")]
    [InlineData("")]
    [InlineData("%20")]
    [InlineData("%CC%81")]
    [InlineData("lodz%00")]
    [InlineData("'%20OR%201=1--")]
    [InlineData("lodz';DROP%20TABLE%20People;--")]
    public async Task Search_text_has_no_special_meaning(string name)
    {
        Assert.Equal(0, (await GetAsync($"/api/people?name={name}")).Total);
        Assert.Equal(200, (await GetAsync("/api/people")).Total);
    }

    [Fact]
    public async Task Another_host_name_is_refused()
    {
        // Otherwise a website could point its own name at this computer and read the graph from the browser.
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/people") { Headers = { Host = "example.com" } };
        var answer = await _app.CreateClient().SendAsync(request, Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/people/someone")]
    public async Task The_page_is_served_and_never_kept_by_the_browser(string address)
    {
        var answer = await _app.CreateClient().GetAsync(address, Cancel);
        Assert.Contains("<title>Handshakes</title>", await answer.Content.ReadAsStringAsync(Cancel));
        Assert.True(answer.Headers.CacheControl?.NoCache);
    }

    [Fact]
    public async Task An_unknown_api_address_is_not_answered_with_the_page()
    {
        var answer = await _app.CreateClient().GetAsync("/api/nothing", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }
}

public class RestartTests
{
    [Fact]
    public async Task Everything_added_at_the_start_has_the_time_of_the_clock()
    {
        await using var app = new TestApp(sampleData: true);
        await app.WithDbAsync(async db =>
        {
            DateTime[] now = [TestApp.Now];
            Assert.Equal(now, await db.Contributors.Select(c => c.CreatedAt).Distinct().ToListAsync());
            Assert.Equal(now, await db.Sources.Select(s => s.CreatedAt).Distinct().ToListAsync());
            Assert.Equal(now, await db.People.Select(p => p.CreatedAt).Distinct().ToListAsync());
            Assert.Equal(now, await db.People.Select(p => p.UpdatedAt).Distinct().ToListAsync());
            Assert.Equal(now, await db.Links.Select(l => l.CreatedAt).Distinct().ToListAsync());
            Assert.Equal(now, await db.Links.Select(l => l.UpdatedAt).Distinct().ToListAsync());
        });
        await app.DisposeAsync();
        app.DeleteFolder();
    }

    [Fact]
    public async Task Without_a_data_folder_the_app_says_what_to_set()
    {
        await using var app = new TestApp(dataFolder: "");
        var error = Assert.ThrowsAny<Exception>(() => app.CreateClient());
        Assert.Contains("Set Handshakes:DataFolder", error.ToString());
        app.DeleteFolder();
    }

    [Fact]
    public async Task Deleted_sample_people_do_not_come_back()
    {
        await using var app = new TestApp();
        await app.WithDbAsync(async db =>
        {
            await SampleData.AddAsync(db, new TestApp.StoppedClock(), people: 20);
            await db.People.ExecuteDeleteAsync();
            await SampleData.AddAsync(db, new TestApp.StoppedClock(), people: 20);
            Assert.Equal(0, await db.People.CountAsync());
        });
        await app.DisposeAsync();
        app.DeleteFolder();
    }

    [Fact]
    public async Task People_are_still_there_after_a_restart_and_samples_are_not_added_twice()
    {
        var cancel = TestContext.Current.CancellationToken;
        PeoplePage before, after;
        await using var first = new TestApp(sampleData: true);
        before = (await first.CreateClient().GetFromJsonAsync<PeoplePage>("/api/people", cancel))!;
        await first.DisposeAsync();

        await using var second = new TestApp(first.Folder, sampleData: true);
        after = (await second.CreateClient().GetFromJsonAsync<PeoplePage>("/api/people", cancel))!;
        await second.DisposeAsync();
        second.DeleteFolder();

        Assert.Equal(10_000, before.Total);
        Assert.Equal(before.Total, after.Total);
        Assert.Equal(before.People, after.People);
    }

    [Fact]
    public async Task A_new_database_without_sample_data_is_empty()
    {
        await using var app = new TestApp();
        var page = await app.CreateClient().GetFromJsonAsync<PeoplePage>("/api/people", TestContext.Current.CancellationToken);
        await app.DisposeAsync();
        app.DeleteFolder();
        Assert.Equal(0, page!.Total);
    }
}
