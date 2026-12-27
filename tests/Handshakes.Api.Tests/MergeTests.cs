using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Handshakes.Api.Graph;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Handshakes.Api.Tests.TestEvidence;

namespace Handshakes.Api.Tests;

/// <summary>The rules under "Merging two people" in docs/data-model-logical.md.</summary>
public sealed class MergeTests : IAsyncLifetime
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;
    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private readonly TestApp _app = new();
    private HttpClient _client = null!;
    private Guid _source, _owner;

    public async ValueTask InitializeAsync()
    {
        _client = _app.CreateClient();
        await _app.WithDbAsync(async db =>
        {
            _source = (await db.Sources.SingleAsync()).Id;
            _owner = (await db.Contributors.SingleAsync()).Id;
        });
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _app.DeleteFolder();
    }

    private Person NewPerson(string name, Guid? id = null) => new()
    {
        Id = id ?? Guid.CreateVersion7(),
        Name = name,
        Description = $"About {name}",
        SourceId = _source,
        AddedById = _owner,
        CreatedAt = TestApp.Now,
        UpdatedAt = TestApp.Now,
    };

    private Link NewLink(Person one, Person other, LinkKind kind, int day = 0) =>
        Link.Between(one.Id, other.Id, kind, _source, _owner, TestApp.Now.AddDays(day));

    private Evidence Note(Link link, string text) => new()
    {
        LinkId = link.Id,
        Type = EvidenceType.Note,
        Text = text,
        SourceId = _source,
        AddedById = _owner,
        CreatedAt = TestApp.Now,
        UpdatedAt = TestApp.Now,
    };

    private static Picture PhotoOf(Person person) => new() { PersonId = person.Id, Content = Jpeg(), CreatedAt = TestApp.Now };

    private async Task SaveAsync(params object[] rows)
    {
        await _app.WithDbAsync(async db =>
        {
            db.AddRange(rows);
            await db.SaveChangesAsync(Cancel);
        });
        await _app.Services.GetRequiredService<GraphStore>().LoadAsync(Cancel);
    }

    private static string Url(Person kept, Person removed) => $"/api/people/{kept.Id}/merge/{removed.Id}";

    private async Task<MergePreview> PreviewAsync(Person kept, Person removed) =>
        (await _client.GetFromJsonAsync<MergePreview>(Url(kept, removed), Json, Cancel))!;

    private Task<HttpResponseMessage> MergeAsync(Person kept, Person removed, string version, string name = "Ola", string? description = null) =>
        _client.PostAsJsonAsync(Url(kept, removed), new MergeRequest(name, description, version), Json, Cancel);

    private async Task MergeAsync(Person kept, Person removed)
    {
        var answer = await MergeAsync(kept, removed, (await PreviewAsync(kept, removed)).Version);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
    }

    private async Task<PersonDetails> GetAsync(Person person) =>
        (await _client.GetFromJsonAsync<PersonDetails>($"/api/people/{person.Id}", Json, Cancel))!;

    private async Task<IEnumerable<string?>> TextsAsync(Person one, Person other) =>
        (await _client.GetFromJsonAsync<LinkDetails>($"/api/people/{one.Id}/links/{other.Id}", Json, Cancel))!
        .Evidence.Select(e => e.Facts.Text).Order();

    private string[] Backups()
    {
        var folder = Path.Combine(_app.Folder, "backups");
        return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
    }

    /// <summary>Everything in the database as text, to compare it exactly.</summary>
    private async Task<string> ContentAsync()
    {
        var content = "";
        await _app.WithDbAsync(async db => content = JsonSerializer.Serialize(new
        {
            People = await db.People.AsNoTracking().OrderBy(p => p.Id).ToListAsync(),
            Links = await db.Links.AsNoTracking().OrderBy(l => l.Id).ToListAsync(),
            Evidence = await db.Evidence.AsNoTracking().OrderBy(e => e.Id).ToListAsync(),
            Pictures = await db.Pictures.AsNoTracking().OrderBy(p => p.Id).ToListAsync(),
            Contributors = await db.Contributors.AsNoTracking().OrderBy(c => c.Id).ToListAsync(),
        }));
        return content;
    }

    /// <summary>The refusal, after checking that nothing changed and no backup was made for it.</summary>
    private async Task<string> RefusedAsync(string before, HttpResponseMessage answer)
    {
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Equal(before, await ContentAsync());
        Assert.Empty(Backups());
        return await answer.Content.ReadAsStringAsync(Cancel);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Links_and_evidence_move_to_the_kept_person_and_restoring_undoes_it(bool keepNewer)
    {
        // Random IDs, so that the kept person comes before some people and after others.
        var people = Enumerable.Range(0, 40).Select(i => NewPerson($"P{i:00}", Guid.NewGuid())).ToList();
        var (first, second) = (NewPerson("Ola Kos"), NewPerson("Aleksandra Kos"));
        var (kept, removed) = keepNewer ? (second, first) : (first, second);
        var ofKept = people.Take(25).Select(p => NewLink(kept, p, LinkKind.Met)).ToList();
        var ofRemoved = people.Skip(15).Select(p => NewLink(removed, p, LinkKind.Met)).ToList();
        var between = NewLink(kept, removed, LinkKind.Handshake);
        var photo = new Evidence
        {
            LinkId = ofRemoved[3].Id,
            Type = EvidenceType.Photo,
            Text = "photo",
            SourceId = _source,
            AddedById = _owner,
            CreatedAt = TestApp.Now,
            UpdatedAt = TestApp.Now,
        };
        var picture = new Picture { EvidenceId = photo.Id, Content = Jpeg(), CreatedAt = TestApp.Now };
        await SaveAsync(
        [
            .. people, kept, removed, .. ofKept, .. ofRemoved, between, photo, picture,
            NewLink(people[0], people[39], LinkKind.Met),
            .. ofKept.Select(l => Note(l, "of kept")), .. ofRemoved.Select(l => Note(l, "of removed")), Note(between, "between"),
        ]);
        var before = await ContentAsync();

        var preview = await PreviewAsync(kept, removed);
        Assert.Equal((26, 26, 15), (preview.Kept.Links, preview.Removed.Links, preview.MovedLinks));
        Assert.Equal(people.Skip(15).Take(10).Select(p => p.Name), preview.Shared.Select(p => p.Name));
        Assert.Equal("between", Assert.Single(preview.Between!.Evidence).Facts.Text);
        Assert.Equal(before, await ContentAsync());

        var answer = await MergeAsync(kept, removed, preview.Version, " Ola Łoś ", "");
        Assert.Equal(new GraphPerson(kept.Id, "Ola Łoś", null), await answer.Content.ReadFromJsonAsync<GraphPerson>(Json, Cancel));

        // From the graph in memory, and from the database after a restart.
        Assert.Equal(41, _app.Services.GetRequiredService<GraphStore>().Current.Count);
        await using (var again = new TestApp(_app.Folder))
        {
            var graph = await again.CreateClient().GetFromJsonAsync<GraphAround>($"/api/graph?mainPersonId={kept.Id}", Json, Cancel);
            Assert.Equal(40, graph!.Orbits[0].Total);
        }

        var details = await GetAsync(kept);
        Assert.Equal(("Ola Łoś", null), (details.Name, details.Description));
        Assert.Equal(people.Select(p => (p.Id, 1)).Order(), details.Links.Select(l => (l.PersonId, 1)).Order());
        Assert.Equal(["of kept"], await TextsAsync(kept, people[0]));
        Assert.Equal(["of kept", "of removed"], await TextsAsync(kept, people[20]));
        Assert.Equal(["of kept", "of removed", "photo"], await TextsAsync(kept, people[18]));
        Assert.Equal(["of removed"], await TextsAsync(kept, people[39]));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/people/{removed.Id}", Cancel)).StatusCode);
        await _app.WithDbAsync(async db =>
        {
            Assert.Equal("ola los", (await db.People.SingleAsync(p => p.Id == kept.Id)).SearchName);
            Assert.Equal((41, 51, 1), (await db.Links.CountAsync(), await db.Evidence.CountAsync(), await db.Pictures.CountAsync()));
            Assert.Empty(await db.Database.SqlQueryRaw<string>("SELECT \"table\" AS Value FROM pragma_foreign_key_check").ToListAsync());
        });

        var backup = Path.GetFileName(Assert.Single(Backups()));
        Assert.EndsWith("-before-merge.zip", backup);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.PostAsync($"/api/backups/{backup}/restore", null, Cancel)).StatusCode);
        Assert.Equal(before, await ContentAsync());
    }

    [Theory]
    [InlineData(LinkKind.Met, 0, LinkKind.Handshake, 5, false)]
    [InlineData(LinkKind.Handshake, 5, LinkKind.Met, 0, true)]
    [InlineData(LinkKind.Met, 0, LinkKind.Met, 5, true)]
    [InlineData(LinkKind.Handshake, 5, LinkKind.Handshake, 0, false)]
    [InlineData(LinkKind.Met, 0, LinkKind.Met, 0, null)]
    public async Task Of_two_links_to_the_same_person_the_handshake_stays_or_else_the_older(
        LinkKind ofKept, int keptDay, LinkKind ofRemoved, int removedDay, bool? keptStays)
    {
        var (kept, removed, third) = (NewPerson("Ola"), NewPerson("Ala"), NewPerson("Jan"));
        var (one, other) = (NewLink(kept, third, ofKept, keptDay), NewLink(removed, third, ofRemoved, removedDay));
        // With everything equal, the lower ID decides, so that the preview and the merge choose the same one.
        var staying = keptStays ?? one.Id.CompareTo(other.Id) < 0 ? one : other;
        await SaveAsync(kept, removed, third, one, other);

        var shared = Assert.Single((await PreviewAsync(kept, removed)).Shared);
        Assert.Equal(new SharedPerson(third.Id, "Jan", ofKept, ofRemoved, staying.Kind), shared);
        await MergeAsync(kept, removed);

        await _app.WithDbAsync(async db =>
        {
            var link = await db.Links.SingleAsync();
            Assert.Equal((staying.Id, staying.Kind, staying.CreatedAt), (link.Id, link.Kind, link.CreatedAt));
        });
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task The_kept_person_keeps_their_photo_or_gets_the_other_one(bool keptHas, bool removedHas)
    {
        var (kept, removed) = (NewPerson("Ola"), NewPerson("Ala"));
        var (one, other) = (PhotoOf(kept), PhotoOf(removed));
        await SaveAsync([kept, removed, .. keptHas ? [one] : Array.Empty<object>(), .. removedHas ? [other] : Array.Empty<object>()]);

        await MergeAsync(kept, removed);

        Guid? expected = keptHas ? one.Id : removedHas ? other.Id : null;
        Assert.Equal(expected, (await GetAsync(kept)).PhotoId);
        Assert.Equal(expected, _app.Services.GetRequiredService<GraphStore>().Current.PhotoOf(0));
        await _app.WithDbAsync(async db => Assert.Equal(expected is null ? 0 : 1, await db.Pictures.CountAsync()));
    }

    [Fact]
    public async Task The_contributor_connection_moves_and_two_contributors_are_never_merged()
    {
        var (kept, removed) = (NewPerson("Ola"), NewPerson("Ala"));
        await SaveAsync(kept, removed);
        await _app.WithDbAsync(async db =>
        {
            (await db.Contributors.SingleAsync()).PersonId = removed.Id;
            db.Contributors.Add(new Contributor { DisplayName = "Another", PersonId = kept.Id, CreatedAt = TestApp.Now });
            await db.SaveChangesAsync();
        });
        var before = await ContentAsync();
        Assert.Contains("both add data", await RefusedAsync(before, await _client.GetAsync(Url(kept, removed), Cancel)));
        Assert.Contains("both add data", await RefusedAsync(before, await MergeAsync(kept, removed, "")));

        await _app.WithDbAsync(db => db.Contributors.Where(c => c.PersonId == kept.Id).ExecuteDeleteAsync());
        await MergeAsync(kept, removed);
        await _app.WithDbAsync(async db => Assert.Equal(kept.Id, (await db.Contributors.SingleAsync()).PersonId));
    }

    [Fact]
    public async Task An_outdated_preview_is_refused()
    {
        var (kept, removed, third) = (NewPerson("Ola"), NewPerson("Ala"), NewPerson("Jan"));
        var (between, link) = (NewLink(kept, removed, LinkKind.Met), NewLink(removed, third, LinkKind.Met));
        var note = Note(between, "Old text");
        await SaveAsync(kept, removed, third, between, link, note);
        Func<HandshakesDb, Task>[] changes =
        [
            db => db.Evidence.Where(e => e.Id == note.Id).ExecuteUpdateAsync(set => set.SetProperty(e => e.Text, "New text")),
            db => db.Links.Where(l => l.Id == link.Id).ExecuteUpdateAsync(set => set.SetProperty(l => l.Kind, LinkKind.Handshake)),
            db => db.People.Where(p => p.Id == removed.Id).ExecuteUpdateAsync(set => set.SetProperty(p => p.Description, "New")),
            async db =>
            {
                db.Evidence.Add(Note(link, "One more"));
                await db.SaveChangesAsync();
            },
            async db =>
            {
                db.Pictures.Add(PhotoOf(removed));
                await db.SaveChangesAsync();
            },
        ];
        foreach (var change in changes)
        {
            var version = (await PreviewAsync(kept, removed)).Version;
            await _app.WithDbAsync(change);
            var before = await ContentAsync();
            Assert.Contains("Look at the preview again", await RefusedAsync(before, await MergeAsync(kept, removed, version)));
        }

        // A preview says who is kept, so it is not valid the other way round.
        await RefusedAsync(await ContentAsync(), await MergeAsync(removed, kept, (await PreviewAsync(kept, removed)).Version));
        await MergeAsync(kept, removed);
    }

    [Fact]
    public async Task Wrong_people_and_wrong_text_are_refused()
    {
        var (kept, removed) = (NewPerson("Ola"), NewPerson("Ala"));
        await SaveAsync(kept, removed);
        var before = await ContentAsync();
        var version = (await PreviewAsync(kept, removed)).Version;

        Assert.Contains("themselves", await RefusedAsync(before, await _client.GetAsync(Url(kept, kept), Cancel)));
        Assert.Contains("themselves", await RefusedAsync(before, await MergeAsync(kept, kept, version)));
        await RefusedAsync(before, await MergeAsync(kept, removed, version, name: "  "));
        await RefusedAsync(before, await MergeAsync(kept, removed, version, description: "Two\nlines"));
        await RefusedAsync(before, await _client.PostAsJsonAsync(Url(kept, removed), new { name = "Ola", version }, Json, Cancel));
        foreach (var id in new[] { $"{Guid.NewGuid()}", $"{removed.Id}%0A", "x" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/people/{kept.Id}/merge/{id}", Cancel)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _client.PostAsJsonAsync(
                $"/api/people/{id}/merge/{kept.Id}", new MergeRequest("Ola", null, version), Json, Cancel)).StatusCode);
        }

        Assert.Equal(before, await ContentAsync());
    }

    [Fact]
    public async Task Without_a_backup_nothing_is_merged()
    {
        var (kept, removed) = (NewPerson("Ola"), NewPerson("Ala"));
        await SaveAsync(kept, removed);
        var before = await ContentAsync();
        // A file where the folder should be.
        await File.WriteAllTextAsync(Path.Combine(_app.Folder, "backups"), "", Cancel);
        Assert.Contains(
            "nothing was merged",
            await RefusedAsync(before, await MergeAsync(kept, removed, (await PreviewAsync(kept, removed)).Version)));
        Assert.Equal(2, _app.Services.GetRequiredService<GraphStore>().Current.Count);
    }

    [Fact]
    public async Task If_a_link_would_be_lost_nothing_is_merged()
    {
        var (kept, removed, third) = (NewPerson("Ola"), NewPerson("Ala"), NewPerson("Jan"));
        await SaveAsync(kept, removed, third, NewLink(removed, third, LinkKind.Met));
        // Stands for a mistake in the merge: the link does not move.
        await _app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER Stay BEFORE UPDATE OF PersonAId ON Links BEGIN SELECT RAISE(IGNORE); END"));
        var before = await ContentAsync();
        var answer = await MergeAsync(kept, removed, (await PreviewAsync(kept, removed)).Version);
        Assert.Equal(HttpStatusCode.InternalServerError, answer.StatusCode);
        Assert.Equal(before, await ContentAsync());
    }

    [Fact]
    public async Task A_preview_does_not_wait_for_a_running_change()
    {
        var (kept, removed) = (NewPerson("Ola"), NewPerson("Ala"));
        await SaveAsync(kept, removed);
        await _app.WithDbAsync(async db =>
        {
            await using var change = await db.Database.BeginTransactionAsync(Cancel);
            await db.People.ExecuteUpdateAsync(set => set.SetProperty(p => p.Description, "Not saved yet"), Cancel);
            var preview = await PreviewAsync(kept, removed).WaitAsync(TimeSpan.FromSeconds(10), Cancel);
            Assert.Equal("About Ola", preview.Kept.Description);
        });
    }

    /// <summary>
    /// Merging must move everything that points to the removed person, or it is deleted with them. After adding to this
    /// list, add it to the merge too.
    /// </summary>
    [Fact]
    public async Task Everything_that_points_to_a_person_is_known_to_the_merge() => await _app.WithDbAsync(db =>
    {
        Assert.Equal(
            ["Contributors.PersonId", "Links.PersonAId", "Links.PersonBId", "Pictures.PersonId"],
            db.Model.FindEntityType(typeof(Person))!.GetReferencingForeignKeys()
                .Select(k => $"{k.DeclaringEntityType.GetTableName()}.{k.Properties.Single().Name}").Order());
        return Task.CompletedTask;
    });
}
