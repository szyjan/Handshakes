using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Handshakes.Api.Backup;
using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Handshakes.Api.Graph;
using Handshakes.Api.Sample;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Handshakes.Api.Tests;

public sealed class BackupTests : IAsyncLifetime
{
    private const int People = 60;
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;
    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    private readonly TestApp _app = new();
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        _client = _app.CreateClient();
        await _app.WithDbAsync(db => SampleData.AddAsync(db, new TestApp.StoppedClock(), People));
        await _app.WithDbAsync(TestEvidence.AddAsync);
        await _app.Services.GetRequiredService<GraphStore>().LoadAsync(Cancel);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        _app.DeleteFolder();
    }

    private string Backups => Path.Combine(_app.Folder, "backups");

    private async Task<BackupSummary> CreateAsync()
    {
        var answer = await _client.PostAsync("/api/backups", null, Cancel);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        return (await answer.Content.ReadFromJsonAsync<BackupSummary>(Json, Cancel))!;
    }

    private async Task<BackupList> ListAsync() => (await _client.GetFromJsonAsync<BackupList>("/api/backups", Json, Cancel))!;

    private Task<HttpResponseMessage> RestoreAsync(string fileName) =>
        _client.PostAsync($"/api/backups/{Uri.EscapeDataString(fileName)}/restore", null, Cancel);

    private static Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] zip) => client.PostAsync(
        "/api/backups/upload", new ByteArrayContent(zip) { Headers = { ContentType = new("application/zip") } }, Cancel);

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
            Sources = await db.Sources.AsNoTracking().OrderBy(s => s.Id).ToListAsync(),
            Contributors = await db.Contributors.AsNoTracking().OrderBy(c => c.Id).ToListAsync(),
        }));
        return content;
    }

    private async Task DeleteSomePeopleAsync()
    {
        foreach (var person in (await _client.GetFromJsonAsync<PeoplePage>("/api/people?limit=20", Json, Cancel))!.People)
        {
            await _client.DeleteAsync($"/api/people/{person.Id}", Cancel);
        }
    }

    [Fact]
    public async Task Restoring_brings_everything_back_and_can_be_undone()
    {
        // A contributor who is a person makes the tables point to each other.
        await _app.WithDbAsync(async db =>
        {
            (await db.Contributors.SingleAsync()).PersonId = (await db.People.OrderBy(p => p.Id).FirstAsync()).Id;
            await db.SaveChangesAsync();
        });
        var before = await ContentAsync();
        var backup = await CreateAsync();
        Assert.Equal((People, BackupReason.Manual), (backup.People, backup.Reason));

        await DeleteSomePeopleAsync();
        var after = await ContentAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await RestoreAsync(backup.FileName)).StatusCode);

        Assert.Equal(before, await ContentAsync());
        var list = await ListAsync();
        Assert.Equal((People, backup.Links), (list.People, list.Links));
        var undo = Assert.Single(list.Backups, b => b.Reason == BackupReason.BeforeRestore);
        Assert.Equal(People - 20, undo.People);

        Assert.Equal(HttpStatusCode.NoContent, (await RestoreAsync(undo.FileName)).StatusCode);
        Assert.Equal(after, await ContentAsync());
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_app.Folder, "handshakes-temp")));

        // The restored app still works, also after a restart.
        var added = await _client.PostAsJsonAsync("/api/people", new NewPerson("Ada", null), Json, Cancel);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        await _app.DisposeAsync();
        await using var again = new TestApp(_app.Folder);
        Assert.Equal(People - 19, (await again.CreateClient().GetFromJsonAsync<BackupList>("/api/backups", Json, Cancel))!.People);
    }

    [Fact]
    public async Task People_can_be_read_and_changed_while_backups_are_made_and_restored()
    {
        var backup = await CreateAsync();
        var work = Enumerable.Range(0, 24).Select(async i => (i % 6) switch
        {
            0 => await RestoreAsync(backup.FileName),
            1 => await _client.PostAsync("/api/backups", null, Cancel),
            2 => await _client.PostAsJsonAsync("/api/people", new NewPerson($"Person {i}", null), Json, Cancel),
            3 => await _client.GetAsync("/api/people", Cancel),
            _ => await _client.GetAsync("/api/graph", Cancel),
        });
        Assert.All(await Task.WhenAll(work), answer => Assert.True(answer.IsSuccessStatusCode, $"{answer}"));

        // The graph in memory is still the one in the database.
        await _app.WithDbAsync(async db => Assert.Equal(await db.People.CountAsync(), (await ListAsync()).People));
    }

    [Fact]
    public async Task A_backup_does_not_hold_people_who_were_deleted_before_it()
    {
        await _client.PostAsJsonAsync("/api/people", new NewPerson("Bartholomew Removed", null), Json, Cancel);
        var found = await _client.GetFromJsonAsync<PeoplePage>("/api/people?name=bartholomew", Json, Cancel);
        await _client.DeleteAsync($"/api/people/{found!.People.Single().Id}", Cancel);

        var backup = await CreateAsync();
        var database = Unpack(await DownloadAsync(backup.FileName))["handshakes.db"];
        Assert.Equal(-1, database.AsSpan().IndexOf("Bartholomew"u8));
    }

    [Fact]
    public async Task A_downloaded_backup_can_be_added_to_another_app()
    {
        var backup = await CreateAsync();
        var file = await DownloadAsync(backup.FileName);

        await using var other = new TestApp();
        var client = other.CreateClient();
        var answer = await UploadAsync(client, file);
        var added = (await answer.Content.ReadFromJsonAsync<BackupSummary>(Json, Cancel))!;
        Assert.EndsWith("-manual-added.zip", added.FileName);
        Assert.Equal(People, added.People);
        await client.PostAsync($"/api/backups/{added.FileName}/restore", null, Cancel);
        Assert.Equal(People, (await client.GetFromJsonAsync<BackupList>("/api/backups", Json, Cancel))!.People);
        await other.DisposeAsync();
        other.DeleteFolder();
    }

    [Fact]
    public async Task Backups_in_the_same_second_do_not_replace_each_other()
    {
        var names = new[] { await CreateAsync(), await CreateAsync(), await CreateAsync() }.Select(b => b.FileName).ToList();
        Assert.Equal(3, names.Distinct().Count());
        Assert.Equal(names.Order(), Directory.GetFiles(Backups).Select(Path.GetFileName).Order());
    }

    [Theory]
    [InlineData("nothing.zip")]
    [InlineData("../handshakes.db")]
    [InlineData("..\\handshakes.db")]
    [InlineData("*.zip")]
    [InlineData("{0}\n")]
    [InlineData(" {0}")]
    public async Task Only_files_from_the_list_can_be_downloaded_or_restored(string name)
    {
        name = string.Format(CultureInfo.InvariantCulture, name, (await CreateAsync()).FileName);
        Assert.Equal(HttpStatusCode.NotFound, (await RestoreAsync(name)).StatusCode);
        var answer = await _client.GetAsync($"/api/backups/{Uri.EscapeDataString(name)}", Cancel);
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Fact]
    public async Task Another_website_cannot_restore_or_add_a_backup()
    {
        var backup = await CreateAsync();
        foreach (var address in new[] { "/api/backups", "/api/backups/upload", $"/api/backups/{backup.FileName}/restore" })
        {
            var request = new HttpRequestMessage(HttpMethod.Post, address) { Headers = { { "Sec-Fetch-Site", "cross-site" } } };
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(request, Cancel)).StatusCode);
        }
    }

    public static TheoryData<string> DamagedFiles =>
    [
        "empty", "text", "cut off", "changed byte", "no info", "no database", "extra file", "database twice", "false number of entries", "list somewhere else", "text at the end", "huge info",
        "info is null", "format 0", "format is text", "newer format", "newer migration", "no migration", "unknown reason", "path in reason", "missing count", "wrong count",
        "other database",
    ];

    [Theory]
    [MemberData(nameof(DamagedFiles))]
    public async Task A_damaged_file_is_refused_and_changes_nothing(string damage)
    {
        var good = await DownloadAsync((await CreateAsync()).FileName);
        var entries = Unpack(good);
        byte[] WithInfo(string field, JsonNode? value)
        {
            var info = JsonNode.Parse(entries["backup.json"])!.AsObject();
            info[field] = value;
            return Pack(("backup.json", JsonSerializer.SerializeToUtf8Bytes(info)), ("handshakes.db", entries["handshakes.db"]));
        }

        var info = ("backup.json", entries["backup.json"]);
        var database = ("handshakes.db", entries["handshakes.db"]);
        var bad = damage switch
        {
            "empty" => [],
            "text" => "not a zip file"u8.ToArray(),
            "cut off" => good[..(good.Length / 2)],
            "changed byte" => Pack(info, ("handshakes.db", [.. database.Item2[..5000], (byte)(database.Item2[5000] ^ 1), .. database.Item2[5001..]])),
            "no info" => Pack(database),
            "no database" => Pack(info),
            "extra file" => Pack(info, database, ("../evil.txt", [1])),
            "database twice" => Pack(info, database, database),
            "false number of entries" => WithTwoEntriesClaimed(Pack(info, database, ("more", [1]))),
            "list somewhere else" => WithTwoEntriesClaimed(good, otherDisk: true),
            "text at the end" => [.. good, 1],
            "huge info" => Pack(("backup.json", new byte[20 * 1024 * 1024]), database),
            "info is null" => Pack(("backup.json", "null"u8.ToArray()), database),
            "format 0" => WithInfo("format", 0),
            "format is text" => WithInfo("format", "1"),
            "newer format" => WithInfo("format", 2),
            "newer migration" => WithInfo("migration", "99990101000000_Later"),
            "no migration" => WithInfo("migration", ""),
            "unknown reason" => WithInfo("reason", "other"),
            "path in reason" => WithInfo("reason", "../../evil"),
            "missing count" => WithInfo("people", null),
            "wrong count" => WithInfo("people", People + 1),
            "other database" => WithDatabase(entries, "DROP TABLE Links"),
            _ => throw new ArgumentOutOfRangeException(nameof(damage)),
        };
        var message = damage switch { "newer format" or "newer migration" => "newer version", "huge info" => "larger", _ => "damaged" };
        await AssertRefusedAsync(bad, message);
    }

    [Theory]
    // Every one of these keeps a valid fingerprint, as if someone made the file on purpose.
    [InlineData("INSERT INTO Contributors (Id, DisplayName, CreatedAt) SELECT 'abcdef01' || substr(Id, 9), 'Other', CreatedAt FROM Contributors")]
    [InlineData("UPDATE Links SET Id = lower(Id)")]
    [InlineData("UPDATE Links SET Id = Id || char(10)")]
    [InlineData("UPDATE People SET Name = 'one' || char(10) || 'two'")]
    [InlineData("UPDATE People SET Name = ' ' || Name")]
    [InlineData("UPDATE People SET Name = Name || char(0) || 'hidden'")]
    [InlineData("UPDATE People SET Description = 'x' || char(0) || 'hidden'")]
    [InlineData("UPDATE People SET SearchName = SearchName || char(0) || 'hidden'")]
    [InlineData("UPDATE People SET Description = X'35'")]
    [InlineData("UPDATE People SET Description = zeroblob(3000000)")]
    [InlineData("UPDATE People SET CreatedAt = CreatedAt || char(0) || 'hidden'")]
    [InlineData("UPDATE Sources SET Name = Name || char(0) || 'hidden'")]
    [InlineData("UPDATE Contributors SET DisplayName = DisplayName || char(0) || 'hidden'")]
    [InlineData("UPDATE People SET Description = ''")]
    [InlineData("UPDATE People SET CreatedAt = 'yesterday'")]
    [InlineData("UPDATE Links SET Kind = 'friend'")]
    [InlineData("UPDATE Links SET Kind = 'Met'")]
    [InlineData("UPDATE Links SET (PersonAId, PersonBId) = (PersonBId, PersonAId)")]
    [InlineData("UPDATE Links SET PersonAId = '00000000-0000-0000-0000-000000000000' WHERE Id = (SELECT MIN(Id) FROM Links)")]
    [InlineData("UPDATE Sources SET Kind = 'import'")]
    [InlineData("CREATE TRIGGER evil AFTER INSERT ON People BEGIN DELETE FROM Links; END")]
    [InlineData("CREATE VIEW evil AS SELECT * FROM People")]
    [InlineData("CREATE VIRTUAL TABLE evil USING fts5(text)")]
    [InlineData("CREATE TABLE evil (x TEXT)")]
    [InlineData("UPDATE People SET SearchName = 'old'; CREATE TRIGGER evil AFTER UPDATE ON People BEGIN DELETE FROM Links; END; PRAGMA writable_schema = ON; UPDATE sqlite_master SET tbl_name = '__EFMigrationsLock' WHERE name = 'evil'")]
    [InlineData("DROP TABLE __EFMigrationsLock; CREATE TABLE __EFMigrationsLock (x CHECK (length(hex(zeroblob(200000000))) > 0)); INSERT INTO __EFMigrationsLock VALUES (1), (2), (3)")]
    [InlineData("ALTER TABLE People ADD COLUMN Evil TEXT CHECK (length(hex(zeroblob(200000000))) > 0)")]
    [InlineData("DELETE FROM __EFMigrationsHistory")]
    [InlineData("PRAGMA writable_schema = ON; INSERT INTO sqlite_master SELECT * FROM sqlite_master WHERE name = 'sqlite_autoindex_People_1'")]
    [InlineData("UPDATE Pictures SET Content = Content || x'00'")]
    [InlineData("UPDATE Pictures SET Content = CAST('text' AS TEXT)")]
    [InlineData("UPDATE Pictures SET Content = zeroblob(3000000)")]
    [InlineData("UPDATE Pictures SET EvidenceId = NULL")]
    [InlineData("DELETE FROM Pictures WHERE EvidenceId IS NOT NULL")]
    [InlineData("UPDATE Evidence SET Type = 'note', Text = 'x', Url = NULL WHERE Type = 'photo'")]
    [InlineData("UPDATE Evidence SET Type = 'rumour'")]
    [InlineData("UPDATE Evidence SET EventDate = '2015-02-30'")]
    [InlineData("UPDATE Evidence SET EventDate = '2015' || char(10)")]
    [InlineData("UPDATE Evidence SET Url = 'javascript:alert(1)' WHERE Url IS NOT NULL")]
    [InlineData("UPDATE Evidence SET Url = 'https://a:b@example.com/' WHERE Url IS NOT NULL")]
    [InlineData("UPDATE Evidence SET Text = replace(hex(zeroblob(2500)), '0', 'x')")]
    [InlineData("UPDATE Evidence SET Text = Text || char(0) || 'hidden'")]
    [InlineData("UPDATE Evidence SET Title = 'Hidden' WHERE Type = 'note'")]
    [InlineData("INSERT INTO __EFMigrationsHistory VALUES ('99990101000000_Later', '99.0.0')")]
    public async Task A_backup_that_breaks_a_rule_of_the_app_is_refused_and_changes_nothing(string sql)
    {
        var entries = Unpack(await DownloadAsync((await CreateAsync()).FileName));
        await AssertRefusedAsync(WithDatabase(entries, sql), "damaged");
    }

    [Fact]
    public async Task Search_names_from_an_older_version_are_made_again()
    {
        // More than are saved at once.
        await _app.WithDbAsync(async db =>
        {
            var one = await db.People.AsNoTracking().FirstAsync(Cancel);
            db.People.AddRange(Enumerable.Range(0, 1001).Select(i => new Person
            {
                Name = $"Żaneta {i}",
                SourceId = one.SourceId,
                AddedById = one.AddedById,
                CreatedAt = one.CreatedAt,
                UpdatedAt = one.UpdatedAt,
            }));
            await db.SaveChangesAsync(Cancel);
        });
        var before = await ContentAsync();
        var entries = Unpack(await DownloadAsync((await CreateAsync()).FileName));
        await File.WriteAllBytesAsync(
            Path.Combine(Backups, "handshakes-old.zip"), WithDatabase(entries, "UPDATE People SET SearchName = 'old way'"), Cancel);
        Assert.Equal(HttpStatusCode.NoContent, (await RestoreAsync("handshakes-old.zip")).StatusCode);
        Assert.Equal(before, await ContentAsync());
    }

    [Theory]
    [InlineData("char(13, 10)")]
    [InlineData("char(10)")]
    public async Task A_backup_can_move_between_windows_and_linux(string lineEnd)
    {
        var entries = Unpack(await DownloadAsync((await CreateAsync()).FileName));
        var zip = WithDatabase(
            entries,
            "PRAGMA writable_schema = ON;" +
            $"UPDATE sqlite_master SET sql = replace(replace(sql, char(13, 10), char(10)), char(10), {lineEnd}) WHERE type = 'table'");
        var added = await (await UploadAsync(_client, zip)).Content.ReadFromJsonAsync<BackupSummary>(Json, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, (await RestoreAsync(added!.FileName)).StatusCode);
    }

    [Fact]
    public async Task An_empty_database_file_beside_backups_is_seen_as_damage()
    {
        await CreateAsync();
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        await File.WriteAllBytesAsync(Path.Combine(_app.Folder, "handshakes.db"), [], Cancel);

        await using var again = new TestApp(_app.Folder);
        Assert.Contains("restore the newest backup", Assert.ThrowsAny<Exception>(() => again.CreateClient()).ToString());
    }

    [Fact]
    public async Task A_backup_from_elsewhere_cannot_say_that_it_is_from_the_future()
    {
        var entries = Unpack(await DownloadAsync((await CreateAsync()).FileName));
        var info = JsonNode.Parse(entries["backup.json"])!;
        info["createdAt"] = "2099-01-01T00:00:00Z";
        var answer = await UploadAsync(
            _client, Pack(("backup.json", JsonSerializer.SerializeToUtf8Bytes(info)), ("handshakes.db", entries["handshakes.db"])));
        Assert.Contains("in the future", (await answer.Content.ReadFromJsonAsync<ProblemDetails>(Cancel))!.Detail);
    }

    [Fact]
    public async Task A_lock_that_was_left_behind_does_not_block_a_restore()
    {
        var entries = Unpack(await DownloadAsync((await CreateAsync()).FileName));
        var zip = WithDatabase(entries, "INSERT INTO __EFMigrationsLock VALUES (1, '2026-01-01')");
        Assert.Equal(HttpStatusCode.OK, (await UploadAsync(_client, zip)).StatusCode);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_in_the_list_and_does_not_hide_the_others()
    {
        var good = await CreateAsync();
        await File.WriteAllTextAsync(Path.Combine(Backups, "handshakes-other.zip"), "not a zip file", Cancel);
        Assert.Equal([good.FileName, "handshakes-other.zip"], (await ListAsync()).Backups.Select(b => b.FileName));
        Assert.Equal(HttpStatusCode.BadRequest, (await RestoreAsync("handshakes-other.zip")).StatusCode);
    }

    [Fact]
    public async Task Before_an_upgrade_the_app_makes_a_backup_and_says_what_to_do_if_the_upgrade_fails()
    {
        // The app now believes that the tables still have to be made, and that fails because they are there.
        await _app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync("DELETE FROM __EFMigrationsHistory"));
        await _app.DisposeAsync();

        await using var again = new TestApp(_app.Folder);
        var error = Assert.ThrowsAny<Exception>(() => again.CreateClient());

        Assert.Contains("move handshakes.db, handshakes.db-wal and handshakes.db-shm", error.ToString());
        var backup = Assert.Single(Directory.GetFiles(Backups));
        Assert.EndsWith("-before-upgrade.zip", backup);
        Assert.Equal(People, (await BackupFile.ReadInfoAsync(backup, Cancel)).People);
    }

    [Fact]
    public async Task The_app_starts_again_after_it_was_stopped_during_an_upgrade_or_its_first_start()
    {
        await _app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            "CREATE TABLE IF NOT EXISTS __EFMigrationsLock (Id INTEGER PRIMARY KEY, Timestamp TEXT NOT NULL);" +
            "INSERT INTO __EFMigrationsLock VALUES (1, '2026-01-01')"));
        await _app.DisposeAsync();
        await using var again = new TestApp(_app.Folder);
        Assert.Equal(HttpStatusCode.OK, (await again.CreateClient().GetAsync("/api/graph", Cancel)).StatusCode);

        await using var first = new TestApp();
        await File.WriteAllBytesAsync(Path.Combine(first.Folder, "handshakes.db"), [], Cancel);
        Assert.Equal(HttpStatusCode.OK, (await first.CreateClient().GetAsync("/api/graph", Cancel)).StatusCode);
        Assert.False(Directory.Exists(Path.Combine(first.Folder, "backups")));
        await first.DisposeAsync();
        first.DeleteFolder();
    }

    [Fact]
    public async Task Damage_inside_the_database_also_leads_to_the_recovery_steps()
    {
        await _app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE)"));
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        var path = Path.Combine(_app.Folder, "handshakes.db");
        var content = await File.ReadAllBytesAsync(path, Cancel);
        // The first page describes the tables and stays good.
        Array.Fill(content, (byte)0xFF, 4096, content.Length - 4096);
        await File.WriteAllBytesAsync(path, content, Cancel);

        await using var again = new TestApp(_app.Folder);
        Assert.Contains("restore the newest backup", Assert.ThrowsAny<Exception>(() => again.CreateClient()).ToString());
    }

    [Theory]
    [InlineData("UPDATE Links SET Kind = 'friend' WHERE Id = (SELECT MIN(Id) FROM Links)")]
    [InlineData("UPDATE Links SET PersonAId = '00000000-0000-0000-0000-000000000000' WHERE Id = (SELECT MIN(Id) FROM Links)")]
    [InlineData("UPDATE People SET Id = 'x' WHERE Id = (SELECT MIN(Id) FROM People)")]
    public async Task Rows_that_cannot_be_read_also_lead_to_the_recovery_steps(string sql)
    {
        await _app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE)"));
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        ChangeDatabase(Path.Combine(_app.Folder, "handshakes.db"), sql);

        await using var again = new TestApp(_app.Folder);
        Assert.Contains("restore the newest backup", Assert.ThrowsAny<Exception>(() => again.CreateClient()).ToString());
    }

    [Fact]
    public async Task Only_the_app_s_own_temporary_folders_are_removed_at_the_start()
    {
        var temp = Path.Combine(_app.Folder, "handshakes-temp");
        await _app.DisposeAsync();
        Directory.CreateDirectory(Path.Combine(temp, "of somebody else"));
        await File.WriteAllTextAsync(Path.Combine(Directory.CreateDirectory(Path.Combine(temp, $"{Guid.NewGuid():N}")).FullName, "copy.db"), "", Cancel);

        await using var again = new TestApp(_app.Folder);
        again.CreateClient();
        Assert.Equal(["of somebody else"], Directory.EnumerateFileSystemEntries(temp).Select(Path.GetFileName));
    }

    [Fact]
    public async Task After_moving_a_damaged_database_away_the_backup_can_be_restored()
    {
        var backup = await CreateAsync();
        await _app.DisposeAsync();
        SqliteConnection.ClearAllPools();
        var database = Path.Combine(_app.Folder, "handshakes.db");
        await File.WriteAllTextAsync(database, "this is not a database at all, and long enough to be noticed", Cancel);

        await using (var broken = new TestApp(_app.Folder))
        {
            Assert.Contains("restore the newest backup", Assert.ThrowsAny<Exception>(() => broken.CreateClient()).ToString());
        }

        SqliteConnection.ClearAllPools();
        foreach (var file in Directory.GetFiles(_app.Folder, "handshakes.db*"))
        {
            File.Move(file, Path.Combine(_app.Folder, $"moved-{Path.GetFileName(file)}"));
        }

        await using var fresh = new TestApp(_app.Folder);
        var answer = await fresh.CreateClient().PostAsync($"/api/backups/{backup.FileName}/restore", null, Cancel);
        Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode);
        await fresh.WithDbAsync(async db => Assert.Equal(People, await db.People.CountAsync()));
    }

    [Theory]
    [InlineData("backup-format-1.zip", 0, 0)]
    [InlineData("backup-with-evidence.zip", 4, 3)]
    public async Task Backups_from_earlier_versions_can_still_be_restored(string name, int evidence, int pictures)
    {
        // These files must never be made again, because they stand for the backups people already have.
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, name), Cancel);
        var added = (await (await UploadAsync(_client, file)).Content.ReadFromJsonAsync<BackupSummary>(Json, Cancel))!;
        Assert.Equal(HttpStatusCode.NoContent, (await RestoreAsync(added.FileName)).StatusCode);
        Assert.Equal((30, added.Links), ((await ListAsync()).People, (await ListAsync()).Links));
        await _app.WithDbAsync(async db => Assert.Equal(
            (evidence, pictures), (await db.Evidence.CountAsync(Cancel), await db.Pictures.CountAsync(Cancel))));
    }

    [Fact]
    public async Task Evidence_of_today_can_be_restored_where_it_is_still_yesterday()
    {
        // For example in a container that uses another time zone.
        await _app.WithDbAsync(db => db.Evidence.ExecuteUpdateAsync(e => e.SetProperty(x => x.EventDate, "2026-12-28")));
        Assert.Equal(HttpStatusCode.NoContent, (await RestoreAsync((await CreateAsync()).FileName)).StatusCode);
    }

    [Fact]
    public async Task Without_access_to_the_temporary_folder_nothing_happens_and_the_owner_hears_why()
    {
        var backup = await CreateAsync();
        var zip = await DownloadAsync(backup.FileName);
        var temp = Path.Combine(_app.Folder, "handshakes-temp");
        Directory.Delete(temp);
        await File.WriteAllTextAsync(temp, "in the way", Cancel);

        foreach (var answer in new[]
        {
            await _client.PostAsync("/api/backups", null, Cancel), await UploadAsync(_client, zip), await RestoreAsync(backup.FileName),
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
            Assert.Contains("could not be read or written", (await answer.Content.ReadFromJsonAsync<ProblemDetails>(Cancel))!.Detail);
        }
    }

    [Fact]
    public async Task The_owner_can_delete_one_backup()
    {
        var first = await CreateAsync();
        var second = await CreateAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"/api/backups/{first.FileName}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"/api/backups/{first.FileName}", Cancel)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync("/api/backups/..%2Fhandshakes.db", Cancel)).StatusCode);
        Assert.Equal(second.FileName, Assert.Single((await ListAsync()).Backups).FileName);
        Assert.True(File.Exists(Path.Combine(_app.Folder, "handshakes.db")));
    }

    [Fact]
    public async Task Every_table_is_part_of_a_restore() => await _app.WithDbAsync(db =>
    {
        Assert.Equal(
            db.Model.GetEntityTypes().Select(t => t.ClrType.Name).Order(), BackupDatabase.Tables.Select(t => t.Name).Order());
        return Task.CompletedTask;
    });

    private async Task<byte[]> DownloadAsync(string fileName)
    {
        var answer = await _client.GetAsync($"/api/backups/{fileName}", Cancel);
        Assert.True(answer.Headers.CacheControl?.NoStore);
        return await answer.Content.ReadAsByteArrayAsync(Cancel);
    }

    /// <summary>Tries the file both ways: added through the page, and put in the folder by hand.</summary>
    private async Task AssertRefusedAsync(byte[] zip, string message)
    {
        var before = await ContentAsync();
        var files = Directory.GetFiles(Backups).Length;

        var answer = await UploadAsync(_client, zip);
        // A rule that only the tables themselves know is checked while restoring.
        if (answer.StatusCode != HttpStatusCode.OK)
        {
            Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
            Assert.Contains(message, (await answer.Content.ReadFromJsonAsync<ProblemDetails>(Cancel))!.Detail);
            Assert.Equal(files, Directory.GetFiles(Backups).Length);
        }

        await File.WriteAllBytesAsync(Path.Combine(Backups, "handshakes-by-hand.zip"), zip, Cancel);
        answer = await RestoreAsync("handshakes-by-hand.zip");
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Contains(message, (await answer.Content.ReadFromJsonAsync<ProblemDetails>(Cancel))!.Detail);

        Assert.Equal(before, await ContentAsync());
        Assert.Equal(People, (await ListAsync()).People);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_app.Folder, "handshakes-temp")));
    }

    private static Dictionary<string, byte[]> Unpack(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip));
        return archive.Entries.ToDictionary(e => e.FullName, e =>
        {
            using var content = new MemoryStream();
            using var entry = e.Open();
            entry.CopyTo(content);
            return content.ToArray();
        });
    }

    private static byte[] Pack(params (string Name, byte[] Content)[] entries)
    {
        var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create))
        {
            foreach (var (name, content) in entries)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return zip.ToArray();
    }

    private static byte[] WithTwoEntriesClaimed(byte[] zip, bool otherDisk = false)
    {
        if (otherDisk)
        {
            Array.Fill(zip, (byte)0xFF, zip.Length - 18, 4);
        }

        zip[^12] = zip[^14] = 2;
        return zip;
    }

    /// <summary>The same backup with a changed database and the right fingerprint for it.</summary>
    private byte[] WithDatabase(Dictionary<string, byte[]> entries, string sql)
    {
        var path = Path.Combine(_app.Folder, "changed.db");
        File.WriteAllBytes(path, entries["handshakes.db"]);
        ChangeDatabase(path, sql);
        var database = File.ReadAllBytes(path);
        var info = JsonNode.Parse(entries["backup.json"])!;
        info["databaseSha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(database));
        return Pack(("backup.json", JsonSerializer.SerializeToUtf8Bytes(info)), ("handshakes.db", database));
    }

    private static void ChangeDatabase(string path, string sql)
    {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False;Foreign Keys=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA ignore_check_constraints = ON; {sql}";
        command.ExecuteNonQuery();
    }
}
