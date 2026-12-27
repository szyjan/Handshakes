using Handshakes.Api.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Tests;

/// <summary>The rules from docs/data-model-physical.md, tested against a real SQLite database.</summary>
public sealed class DatabaseTests : IAsyncLifetime
{
    private static readonly DateTime Now = TestApp.Now;
    private readonly TestApp _app = new();
    private Guid _source, _owner;

    public async ValueTask InitializeAsync() => await _app.WithDbAsync(async db =>
    {
        _source = (await db.Sources.SingleAsync()).Id;
        _owner = (await db.Contributors.SingleAsync()).Id;
    });

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _app.DeleteFolder();
    }

    private Person NewPerson(string name) =>
        new() { Name = name, SourceId = _source, AddedById = _owner, CreatedAt = Now, UpdatedAt = Now };

    private Link NewLink(Person one, Person other, LinkKind kind = LinkKind.Met) =>
        Link.Between(one.Id, other.Id, kind, _source, _owner, Now);

    [Fact]
    public async Task Two_people_may_have_the_same_name() => await _app.WithDbAsync(async db =>
    {
        db.People.AddRange(NewPerson("Jan Kowal"), NewPerson("Jan Kowal"));
        await db.SaveChangesAsync();
        Assert.Equal(2, await db.People.CountAsync());
    });

    [Theory]
    [InlineData("")]
    [InlineData("  \n")]
    public void A_person_needs_a_name(string name) => Assert.Throws<ArgumentException>(() => NewPerson(name));

    [Fact]
    public async Task The_search_name_follows_the_name() => await _app.WithDbAsync(async db =>
    {
        var person = NewPerson("Ola");
        db.People.Add(person);
        await db.SaveChangesAsync();
        person.Name = "Łucja";
        await db.SaveChangesAsync();
        Assert.Equal("lucja", await db.People.Select(p => p.SearchName).SingleAsync());
    });

    [Fact]
    public async Task Links_are_saved_whichever_way_round_the_people_are_given() => await _app.WithDbAsync(async db =>
    {
        // Many random IDs, so that the order in C# is checked against the order in the database.
        var people = Enumerable.Range(0, 60).Select(i => new Person
        {
            Id = Guid.NewGuid(),
            Name = $"P{i}",
            SourceId = _source,
            AddedById = _owner,
            CreatedAt = Now,
            UpdatedAt = Now,
        }).ToList();
        db.People.AddRange(people);
        db.Links.AddRange(people.Zip(people.Skip(1), (a, b) => NewLink(a, b)));
        await db.SaveChangesAsync();
        Assert.Equal(59, await db.Links.CountAsync());
    });

    [Fact]
    public async Task A_pair_has_only_one_link() => await _app.WithDbAsync(async db =>
    {
        var (a, b) = (NewPerson("A"), NewPerson("B"));
        db.AddRange(a, b, NewLink(a, b), NewLink(b, a));
        await AssertRefusedAsync("UNIQUE", () => db.SaveChangesAsync());
    });

    [Fact]
    public void A_person_cannot_be_linked_to_themselves()
    {
        var person = NewPerson("A");
        Assert.Throws<ArgumentException>(() => NewLink(person, person));
    }

    [Fact]
    public async Task The_database_itself_refuses_bad_rows() => await _app.WithDbAsync(async db =>
    {
        var (a, b) = (NewPerson("A"), NewPerson("B"));
        var link = NewLink(a, b);
        db.AddRange(a, b, link);
        await db.SaveChangesAsync();

        await AssertRefusedAsync("CK_Links_PairOrder", () =>
            db.Database.ExecuteSqlAsync($"UPDATE Links SET PersonAId = PersonBId, PersonBId = PersonAId"));
        await AssertRefusedAsync("CK_Links_Kind", () => db.Database.ExecuteSqlAsync($"UPDATE Links SET Kind = 'friend'"));
        await AssertRefusedAsync("CK_People_Name", () => db.Database.ExecuteSqlAsync($"UPDATE People SET Name = ' '"));
        await AssertRefusedAsync("FOREIGN KEY", () => db.Database.ExecuteSqlAsync($"DELETE FROM Sources"));
        await AssertRefusedAsync("FOREIGN KEY", () => db.Database.ExecuteSqlAsync($"DELETE FROM Contributors"));
    });

    [Fact]
    public async Task Deleting_a_person_deletes_their_links_and_nothing_else() => await _app.WithDbAsync(async db =>
    {
        var (a, b, c) = (NewPerson("A"), NewPerson("B"), NewPerson("C"));
        db.AddRange(a, b, c, NewLink(a, b), NewLink(c, a), NewLink(b, c));
        var owner = await db.Contributors.SingleAsync();
        await db.SaveChangesAsync();
        owner.PersonId = a.Id;
        await db.SaveChangesAsync();

        await db.People.Where(p => p.Id == a.Id).ExecuteDeleteAsync();

        Assert.Equal(2, await db.People.CountAsync());
        Assert.Equal(1, await db.Links.CountAsync());
        Assert.Null(await db.Contributors.Select(o => o.PersonId).SingleAsync());
    });

    [Fact]
    public async Task Dates_are_utc_when_read_back()
    {
        await _app.WithDbAsync(async db =>
        {
            db.People.Add(NewPerson("A"));
            await db.SaveChangesAsync();
        });
        await _app.WithDbAsync(async db =>
        {
            var created = (await db.People.SingleAsync()).CreatedAt;
            Assert.Equal(DateTimeKind.Utc, created.Kind);
            Assert.Equal(Now, created);
        });
    }

    private static async Task AssertRefusedAsync(string reason, Func<Task> work)
    {
        var error = await Assert.ThrowsAnyAsync<Exception>(work);
        Assert.Contains(reason, Assert.IsType<SqliteException>(error.GetBaseException()).Message);
    }
}
