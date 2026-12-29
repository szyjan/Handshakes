using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Handshakes.Api.Tests.TestEvidence;

namespace Handshakes.Api.Tests;

public sealed class EvidenceApiTests : IAsyncLifetime
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;
    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private readonly TestApp _app = new();
    private HttpClient _client = null!;
    private Guid _one, _other;

    private string LinkUrl => $"/api/people/{_one}/links/{_other}";

    public async ValueTask InitializeAsync()
    {
        _client = _app.CreateClient();
        _one = await AddPersonAsync(new NewPerson("Ola Żuk", null));
        _other = await AddPersonAsync(new NewPerson("Jan Kos", null, new FirstLink(_one, LinkKind.Met)));
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _app.DeleteFolder();
    }

    private async Task<Guid> AddPersonAsync(NewPerson person) =>
        (await (await _client.PostAsJsonAsync("/api/people", person, Json, Cancel)).Content.ReadFromJsonAsync<GraphPerson>(Json, Cancel))!.Id;

    private Task<HttpResponseMessage> AddAsync(EvidenceType type, EvidenceFacts facts, byte[]? picture = null) =>
        _client.PostAsJsonAsync($"{LinkUrl}/evidence", new NewEvidence(type, facts, picture), Json, Cancel);

    private Task<HttpResponseMessage> ChangeAsync(Guid id, EvidenceChange change) =>
        _client.PutAsJsonAsync($"/api/evidence/{id}", change, Json, Cancel);

    private async Task<IReadOnlyList<EvidenceItem>> EvidenceAsync() =>
        (await _client.GetFromJsonAsync<LinkDetails>(LinkUrl, Json, Cancel))!.Evidence;

    private Task<HttpResponseMessage> SavePhotoAsync(byte[] picture) =>
        _client.PutAsJsonAsync($"/api/people/{_one}/photo", new NewPhoto(picture), Json, Cancel);

    private async Task<PersonDetails> PersonAsync() =>
        (await _client.GetFromJsonAsync<PersonDetails>($"/api/people/{_one}", Json, Cancel))!;

    private async Task<int> PicturesAsync()
    {
        var count = 0;
        await _app.WithDbAsync(async db => count = await db.Pictures.CountAsync(Cancel));
        return count;
    }

    private static async Task AssertRefusedAsync(string field, HttpResponseMessage answer)
    {
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        var problem = await answer.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(Cancel);
        Assert.Equal(field, Assert.Single(problem!.Errors).Key);
    }

    [Fact]
    public async Task A_photo_of_a_person_can_be_added_replaced_and_removed()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await SavePhotoAsync(Jpeg())).StatusCode);
        var first = (await PersonAsync()).PhotoId;
        var graph = await _client.GetFromJsonAsync<GraphAround>($"/api/graph?mainPersonId={_one}", Json, Cancel);
        Assert.Equal(first, graph!.Main!.PhotoId);

        var answer = await _client.GetAsync($"/api/pictures/{first}", Cancel);
        Assert.Equal(Jpeg(), await answer.Content.ReadAsByteArrayAsync(Cancel));
        Assert.Equal("image/jpeg", answer.Content.Headers.ContentType!.MediaType);
        Assert.True(answer.Headers.CacheControl!.NoStore);
        Assert.Equal(["nosniff"], answer.Headers.GetValues("X-Content-Type-Options"));
        Assert.Equal(["same-origin"], answer.Headers.GetValues("Cross-Origin-Resource-Policy"));

        // The largest picture also fits in a request.
        var large = Jpeg(imageBytes: PlainJpeg.MaxBytes - 100);
        Assert.Equal(HttpStatusCode.NoContent, (await SavePhotoAsync(large)).StatusCode);
        var second = (await PersonAsync()).PhotoId;
        Assert.NotEqual(first, second);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/pictures/{first}", Cancel)).StatusCode);
        Assert.Equal(large, await _client.GetByteArrayAsync($"/api/pictures/{second}", Cancel));

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/people/{_one}/photo", Cancel)).StatusCode);
        Assert.Null((await PersonAsync()).PhotoId);
        Assert.Equal(0, await PicturesAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/people/{_one}/photo", Cancel)).StatusCode);
    }

    [Fact]
    public async Task A_file_that_is_not_a_plain_picture_is_refused_and_keeps_the_old_photo()
    {
        await SavePhotoAsync(Jpeg());
        var before = (await PersonAsync()).PhotoId;
        await AssertRefusedAsync("picture", await SavePhotoAsync("<svg/>"u8.ToArray()));
        Assert.Equal(before, (await PersonAsync()).PhotoId);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await _client.PutAsJsonAsync($"/api/people/{Guid.NewGuid()}/photo", new NewPhoto(Jpeg()), Json, Cancel)).StatusCode);
    }

    [Fact]
    public async Task Every_type_of_evidence_can_be_added_opened_and_removed()
    {
        await AddAsync(EvidenceType.Note, Facts(text: "  Two lines\r\nof text ", eventDate: "2015"));
        await AddAsync(EvidenceType.Quote, Facts(text: "We met.", quotedPerson: "Jan", eventDate: "2015-06-14"));
        await AddAsync(EvidenceType.Photo, Facts(text: "At a party", eventDate: "2016-02"), Jpeg());
        await AddAsync(EvidenceType.Article, Facts(url: "https://example.com/łódź", title: "A title"));

        var items = await EvidenceAsync();
        Assert.Equal([EvidenceType.Photo, EvidenceType.Quote, EvidenceType.Note, EvidenceType.Article], items.Select(i => i.Type));
        Assert.Equal("Two lines\nof text", items[2].Facts.Text);
        Assert.Equal("https://example.com/%C5%82%C3%B3d%C5%BA", items[3].Facts.Url);
        Assert.Equal([true, false, false, false], items.Select(i => i.PictureId is not null));
        Assert.Equal(4, (await PersonAsync()).Links.Single().EvidenceCount);

        foreach (var item in items)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/evidence/{item.Id}", Cancel)).StatusCode);
        }

        Assert.Empty(await EvidenceAsync());
        Assert.Equal(0, await PicturesAsync());
    }

    public static TheoryData<EvidenceType, string, string> WrongFacts
    {
        get
        {
            var wrong = new TheoryData<EvidenceType, string, string>
            {
                { EvidenceType.Note, "text", """{ "text": " \n " }""" },
                { EvidenceType.Note, "text", """{ "text": "zero \u0000" }""" },
                { EvidenceType.Note, "text", """{ "text": "backwards \u202E" }""" },
                { EvidenceType.Note, "text", $$"""{ "text": "{{new string('x', 4001)}}" }""" },
                { EvidenceType.Note, "url", """{ "text": "x", "url": "https://example.com" }""" },
                { EvidenceType.Note, "quotedPerson", """{ "text": "x", "quotedPerson": "Jan" }""" },
                { EvidenceType.Quote, "quotedPerson", """{ "text": "x", "quotedPerson": "Jan\nKos" }""" },
                { EvidenceType.Quote, "title", """{ "text": "x", "title": "y" }""" },
                { EvidenceType.Article, "url", """{ "title": "x" }""" },
            };
            foreach (var url in new[]
            {
                "example.com", "javascript:alert(1)", "file:///C:/", "ftp://example.com", "https://a:b@example.com", "https://",
                "https://example.com/\\nx", "/local", "x https://example.com", $"https://example.com/{new string('ł', 1000)}",
            })
            {
                wrong.Add(EvidenceType.Article, "url", $$"""{ "url": "{{url}}" }""");
            }

            foreach (var date in new[]
            {
                "2027", "2027-01", "2026-12-28", "2015-02-30", "2015-13", "2015-6", "15", "0000", "14.06.2015", "2015-06-14T00:00", "2015\\n2016",
                "2015-06-14' OR 1=1", "٢٠١٥", "2015\\u0000",
            })
            {
                wrong.Add(EvidenceType.Note, "eventDate", $$"""{ "text": "x", "eventDate": "{{date}}" }""");
            }

            return wrong;
        }
    }

    [Theory]
    [MemberData(nameof(WrongFacts))]
    public async Task Facts_that_break_a_rule_are_refused(EvidenceType type, string field, string facts)
    {
        var body = $$"""{ "type": "{{type.ToString().ToLowerInvariant()}}", "facts": {{WithAllFields(facts)}}, "picture": null }""";
        await AssertRefusedAsync(field, await _client.PostAsync(
            $"{LinkUrl}/evidence", new StringContent(body, null, "application/json"), Cancel));
        Assert.Empty(await EvidenceAsync());
    }

    private static string WithAllFields(string facts)
    {
        var all = JsonSerializer.SerializeToNode(EvidenceFacts.None, Json)!.AsObject();
        foreach (var (name, value) in JsonNode.Parse(facts)!.AsObject())
        {
            all[name] = value?.DeepClone();
        }

        return all.ToJsonString();
    }

    [Fact]
    public async Task A_missing_field_is_refused_and_erases_nothing()
    {
        await AddAsync(EvidenceType.Note, Facts(text: "x", eventDate: "2015"));
        var item = (await EvidenceAsync()).Single();
        var answer = await _client.PutAsync(
            $"/api/evidence/{item.Id}",
            new StringContent("""{ "facts": { "text": "y" }, "keepPicture": true, "picture": null }""", null, "application/json"),
            Cancel);
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Equal(item, (await EvidenceAsync()).Single());
    }

    [Fact]
    public async Task When_there_is_no_room_the_old_picture_stays_and_a_smaller_one_can_replace_it()
    {
        await using var app = _app.WithWebHostBuilder(b => b.ConfigureTestServices(
            s => s.Replace(ServiceDescriptor.Singleton(new EvidenceEndpoints.PictureLimit(3000)))));
        _client = app.CreateClient();
        await SavePhotoAsync(Jpeg(imageBytes: 1200));
        await AddAsync(EvidenceType.Photo, Facts(), Jpeg(imageBytes: 1200));
        var photo = (await PersonAsync()).PhotoId;
        var item = (await EvidenceAsync()).Single();

        var large = Jpeg(imageBytes: 1800);
        await AssertRefusedAsync("picture", await SavePhotoAsync(large));
        await AssertRefusedAsync("picture", await AddAsync(EvidenceType.Photo, Facts(), large));
        await AssertRefusedAsync("picture", await ChangeAsync(item.Id, new(Facts(), KeepPicture: false, large)));
        Assert.Equal(photo, (await PersonAsync()).PhotoId);
        Assert.Equal(item, (await EvidenceAsync()).Single());

        var small = Jpeg(imageBytes: 1100);
        Assert.Equal(HttpStatusCode.NoContent, (await SavePhotoAsync(small)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ChangeAsync(item.Id, new(Facts(), KeepPicture: false, small))).StatusCode);
    }

    [Fact]
    public async Task Only_photos_and_articles_have_a_picture()
    {
        await AssertRefusedAsync("picture", await AddAsync(EvidenceType.Photo, Facts()));
        await AssertRefusedAsync("picture", await AddAsync(EvidenceType.Note, Facts(text: "x"), Jpeg()));
        await AssertRefusedAsync("picture", await AddAsync(EvidenceType.Photo, Facts(), [1, 2, 3]));
    }

    [Fact]
    public async Task Evidence_can_be_changed_with_or_without_its_picture()
    {
        await AddAsync(EvidenceType.Article, Facts(url: "https://example.com/"));
        var id = (await EvidenceAsync()).Single().Id;

        // For example when a preview arrives later.
        Assert.Equal(HttpStatusCode.NoContent, (await ChangeAsync(
            id, new(Facts(url: "https://example.com/", title: "New"), KeepPicture: false, Jpeg()))).StatusCode);
        var changed = (await EvidenceAsync()).Single();
        Assert.Equal(("New", true), (changed.Facts.Title, changed.PictureId is not null));

        await ChangeAsync(id, new(Facts(url: "https://example.com/", eventDate: "2015"), KeepPicture: true, null));
        Assert.Equal((null, "2015", changed.PictureId), (await EvidenceAsync()).Select(e => (e.Facts.Title, e.Facts.EventDate, e.PictureId)).Single());

        await AssertRefusedAsync("url", await ChangeAsync(id, new(Facts(), KeepPicture: false, null)));
        Assert.Equal(changed.PictureId, (await EvidenceAsync()).Single().PictureId);

        await ChangeAsync(id, new(Facts(url: "https://example.com/"), KeepPicture: false, null));
        Assert.Null((await EvidenceAsync()).Single().PictureId);
        Assert.Equal(0, await PicturesAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await ChangeAsync(Guid.NewGuid(), new(Facts(text: "x"), true, null))).StatusCode);
    }

    [Fact]
    public async Task A_photo_as_evidence_keeps_a_picture()
    {
        await AddAsync(EvidenceType.Photo, Facts(), Jpeg());
        var id = (await EvidenceAsync()).Single().Id;
        await AssertRefusedAsync("picture", await ChangeAsync(id, new(Facts(), KeepPicture: false, null)));
        Assert.Equal(1, await PicturesAsync());
    }

    [Fact]
    public async Task Deleting_a_person_or_link_also_deletes_its_evidence_and_pictures()
    {
        await SavePhotoAsync(Jpeg());
        await AddAsync(EvidenceType.Photo, Facts(), Jpeg());
        Assert.Equal(2, await PicturesAsync());
        await _client.DeleteAsync(LinkUrl, Cancel);
        Assert.Equal(1, await PicturesAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await AddAsync(EvidenceType.Note, Facts(text: "x"))).StatusCode);

        await _client.PutAsJsonAsync(LinkUrl, new LinkChange(LinkKind.Met), Json, Cancel);
        await AddAsync(EvidenceType.Photo, Facts(), Jpeg());
        await _client.DeleteAsync($"/api/people/{_one}", Cancel);
        Assert.Equal(0, await PicturesAsync());
        await _app.WithDbAsync(async db => Assert.False(await db.Evidence.AnyAsync(Cancel)));
    }

    [Fact]
    public async Task Changing_the_kind_of_a_link_or_the_name_of_a_person_keeps_evidence_and_photos()
    {
        await SavePhotoAsync(Jpeg());
        await AddAsync(EvidenceType.Note, Facts(text: "x"));
        await _client.PutAsJsonAsync(LinkUrl, new LinkChange(LinkKind.Handshake), Json, Cancel);
        var answer = await _client.PutAsJsonAsync($"/api/people/{_one}", new PersonChange("Ola Nowa", null), Json, Cancel);
        Assert.NotNull((await answer.Content.ReadFromJsonAsync<GraphPerson>(Json, Cancel))!.PhotoId);
        Assert.Single(await EvidenceAsync());
    }

    [Theory]
    [InlineData("POST", "/api/people/x/links/y/evidence")]
    [InlineData("PUT", "/api/evidence/x")]
    [InlineData("DELETE", "/api/evidence/x")]
    [InlineData("PUT", "/api/people/x/photo")]
    [InlineData("DELETE", "/api/people/x/photo")]
    public async Task Another_website_cannot_change_evidence(string method, string url)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url) { Headers = { { "Sec-Fetch-Site", "cross-site" } } };
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(request, Cancel)).StatusCode);
    }

    // Finding A of the first attacker review: evidence text cannot grow past what a backup can hold.
    [Fact]
    public async Task Evidence_is_refused_once_the_text_budget_is_reached()
    {
        await using var app = _app.WithWebHostBuilder(b => b.ConfigureTestServices(
            s => s.Replace(ServiceDescriptor.Singleton(new ContentLimit(200)))));
        _client = app.CreateClient();

        var answer = await AddAsync(EvidenceType.Note, Facts(text: new string('x', 300)));
        await AssertRefusedAsync("text", answer);
        Assert.Empty(await EvidenceAsync());
    }

    // Finding B: evidence text must not hide invisible characters, the same check that guards names.
    [Fact]
    public async Task Evidence_text_with_invisible_characters_is_refused()
    {
        await AssertRefusedAsync("text", await AddAsync(EvidenceType.Note, Facts(text: "We\u200bmet")));
        Assert.Empty(await EvidenceAsync());
    }

    // Finding A, change path: growing an item over the budget is refused, shrinking it is always allowed.
    [Fact]
    public async Task Growing_evidence_over_the_budget_is_refused_but_shrinking_is_allowed()
    {
        Assert.Equal(HttpStatusCode.NoContent, (await AddAsync(EvidenceType.Note, Facts(text: new string('x', 500)))).StatusCode);
        var item = (await EvidenceAsync()).Single();
        long baseline = 0;
        await _app.WithDbAsync(async db => baseline = await ContentBudget.CurrentBytesAsync(db, Cancel));

        await using var tight = _app.WithWebHostBuilder(b => b.ConfigureTestServices(
            s => s.Replace(ServiceDescriptor.Singleton(new ContentLimit(baseline)))));
        _client = tight.CreateClient();

        var grow = await ChangeAsync(item.Id, new EvidenceChange(Facts(text: new string('x', 3000)), KeepPicture: true, null));
        Assert.Equal(HttpStatusCode.BadRequest, grow.StatusCode);
        var shrink = await ChangeAsync(item.Id, new EvidenceChange(Facts(text: "x"), KeepPicture: true, null));
        Assert.Equal(HttpStatusCode.NoContent, shrink.StatusCode);
    }
}
