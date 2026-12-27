using Handshakes.Api.Data;
using Handshakes.Api.Features;
using Handshakes.Api.Graph;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Handshakes.Api.Backup;

/// <summary>Checks the database from a backup, and copies its rows into the live one.</summary>
public static class BackupDatabase
{
    /// <summary>In the order in which rows can be added. Deleting goes the other way.</summary>
    public static readonly IReadOnlyList<Type> Tables = [typeof(Source), typeof(Contributor), typeof(Person), typeof(Link)];

    /// <summary>The number SQLite gives when a row breaks a rule of its table.</summary>
    private const int RuleBroken = 19;

    /// <summary>More than any text in the app needs. A backup must not carry hidden data along.</summary>
    private const int MaxTextBytes = 2000;

    private const string Hex = "[0-9A-F]";

    /// <summary>
    /// Upgrades the unpacked database and checks everything in it by the app's own rules, because a backup can come from anywhere.
    /// </summary>
    public static async Task<PeopleGraph> CheckAsync(string path, BackupInfo info, CancellationToken cancel)
    {
        try
        {
            // Without pooling, or Windows keeps the file locked after it is closed.
            await using var connection = new SqliteConnection(
                new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = false }.ToString());
            await connection.OpenAsync(cancel);
            await RunAsync(connection, "PRAGMA trusted_schema = OFF; PRAGMA cell_size_check = ON; PRAGMA temp_store = MEMORY", cancel);
            await using var db = Open(connection);
            // First of all, because even a check of the content runs the rules that a file has for its own tables.
            await CheckTablesAsync(db, connection, info.Migration, cancel);
            if (await ReadAsync<string>(connection, "PRAGMA integrity_check(1)", cancel) != "ok"
                || await ReadAsync<long>(connection, "SELECT COUNT(*) FROM pragma_foreign_key_check", cancel) != 0)
            {
                throw Refused();
            }

            await UpgradeAsync(db, connection, info.Migration, cancel);
            await CheckTextAsync(db, connection, cancel);
            await CheckRowsAsync(db, info, cancel);
            return await PeopleGraph.ReadAsync(db, cancel);
        }
        catch (Exception error) when (
            error is SqliteException sqlite && !IsAboutTheDrive(sqlite)
            || error is FormatException or ArgumentException or InvalidOperationException or InvalidCastException)
        {
            throw Refused(error);
        }
    }

    /// <summary>
    /// Replaces every row in the live database with those of a checked one, in one transaction. The live tables keep
    /// their own rules, so they check every row once more.
    /// </summary>
    public static async Task ReplaceAsync(HandshakesDb live, string checkedPath)
    {
        await using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder(live.Database.GetConnectionString()) { Pooling = false }.ToString());
        await connection.OpenAsync();
        await using (var attach = connection.CreateCommand())
        {
            attach.CommandText = "ATTACH DATABASE $path AS backup";
            attach.Parameters.AddWithValue("$path", checkedPath);
            await attach.ExecuteNonQueryAsync();
        }

        await RunAsync(connection, "PRAGMA trusted_schema = OFF; PRAGMA temp_store = MEMORY", default);
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            await CopyRowsAsync(live, connection);
            await transaction.CommitAsync();
        }
        catch (SqliteException error) when (error.SqliteErrorCode == RuleBroken)
        {
            throw Refused(error);
        }
    }

    private static async Task CopyRowsAsync(HandshakesDb live, SqliteConnection connection)
    {
        // A contributor can point to a person who is only added after them.
        await RunAsync(connection, "PRAGMA defer_foreign_keys = ON", default);
        foreach (var table in Tables.Reverse())
        {
            await RunAsync(connection, $"DELETE FROM main.{NameOf(live, table)}", default);
        }

        foreach (var table in Tables)
        {
            var columns = string.Join(", ", ColumnsOf(live, table));
            await RunAsync(
                connection,
                $"INSERT INTO main.{NameOf(live, table)} ({columns}) SELECT {columns} FROM backup.{NameOf(live, table)}",
                default);
        }
    }

    /// <summary>Whether SQLite could not read or write, or found the drive full. That says nothing about the backup.</summary>
    public static bool IsAboutTheDrive(SqliteException error) => error.SqliteErrorCode is 5 or 6 or 10 or 13;

    /// <summary>The tables must be exactly those that this app makes for the same version, with nothing added.</summary>
    private static async Task CheckTablesAsync(
        HandshakesDb db, SqliteConnection connection, string migration, CancellationToken cancel)
    {
        if (migration == "")
        {
            throw Refused();
        }

        if (!db.Database.GetMigrations().Contains(migration))
        {
            throw Newer();
        }

        await using var own = new SqliteConnection("Data Source=:memory:");
        await own.OpenAsync(cancel);
        await using var ownDb = Open(own);
        await ownDb.GetService<IMigrator>().MigrateAsync(migration, cancel);
        var expected = await TablesAsync(own);
        // EF Core adds this table while upgrading, so a backup from before an upgrade may not have it. Its whole
        // definition must match, because every part of it, also the name of its table, comes from the file.
        var optional = expected.Where(t => t.Table == "__EFMigrationsLock").ToList();
        if (!(await TablesAsync(connection)).Except(optional).SequenceEqual(expected.Except(optional)))
        {
            throw Refused();
        }

        async Task<List<(string Type, string Name, string Table, string Sql)>> TablesAsync(SqliteConnection from)
        {
            await using var command = from.CreateCommand();
            command.CommandText =
                "SELECT type, name, tbl_name, ifnull(sql, '') FROM sqlite_master ORDER BY type, name";
            await using var rows = await command.ExecuteReaderAsync(cancel);
            List<(string, string, string, string)> found = [];
            while (await rows.ReadAsync(cancel))
            {
                // EF Core writes other line ends on Windows than on Linux, and SQLite keeps them.
                found.Add((rows.GetString(0), rows.GetString(1), rows.GetString(2), rows.GetString(3).Replace("\r\n", "\n")));
            }

            return found;
        }
    }

    private static async Task UpgradeAsync(
        HandshakesDb db, SqliteConnection connection, string migration, CancellationToken cancel)
    {
        // A lock left behind by an app that was stopped during an upgrade would make this wait forever.
        await RunAsync(connection, "DROP TABLE IF EXISTS __EFMigrationsLock", cancel);
        var known = db.Database.GetMigrations().ToList();
        if (!(await db.Database.GetAppliedMigrationsAsync(cancel)).SequenceEqual(known.Take(known.IndexOf(migration) + 1)))
        {
            throw Refused();
        }

        await db.Database.MigrateAsync(cancel);
    }

    /// <summary>
    /// Everything is stored as text. C# reads a text only up to a zero character, so anything hidden behind one is found here.
    /// IDs are compared as text, so there is only one right way to write them.
    /// </summary>
    private static async Task CheckTextAsync(HandshakesDb db, SqliteConnection connection, CancellationToken cancel)
    {
        var id = string.Join('-', new[] { 8, 4, 4, 4, 12 }.Select(n => string.Concat(Enumerable.Repeat(Hex, n))));
        foreach (var type in Tables.Select(t => db.Model.FindEntityType(t)!))
        {
            foreach (var column in type.GetProperties())
            {
                var name = column.GetColumnName();
                var rule = $"typeof({name}) = 'text' AND instr(CAST({name} AS BLOB), x'00') = 0 " +
                           $"AND length(CAST({name} AS BLOB)) <= {MaxTextBytes}";
                if (column.ClrType == typeof(Guid) || column.ClrType == typeof(Guid?))
                {
                    rule += $" AND {name} GLOB '{id}'";
                }

                var wrong = await ReadAsync<long>(
                    connection,
                    $"SELECT COUNT(*) FROM {type.GetTableName()} WHERE {name} IS NOT NULL AND NOT ({rule})",
                    cancel);
                if (wrong > 0)
                {
                    throw Refused();
                }
            }
        }
    }

    private static async Task CheckRowsAsync(HandshakesDb db, BackupInfo info, CancellationToken cancel)
    {
        int people = 0, links = 0;
        List<Person> outdated = [];
        await foreach (var person in db.People.AsNoTracking().AsAsyncEnumerable().WithCancellation(cancel))
        {
            people++;
            var text = PersonText.Read(person.Name, person.Description);
            if (text.Problems.Count > 0 || text.Name != person.Name || text.Description != person.Description)
            {
                throw Refused();
            }

            if (person.SearchName != SearchName.From(person.Name))
            {
                outdated.Add(person);
            }
        }

        // An older version may have made search names in another way. Setting the name makes them again.
        foreach (var some in outdated.Chunk(1000))
        {
            db.AttachRange(some);
            Array.ForEach(some, person => person.Name = person.Name);
            await db.SaveChangesAsync(cancel);
            db.ChangeTracker.Clear();
        }

        // Reading a row is a check too: it fails on a date or a kind that the app cannot read.
        await foreach (var _ in db.Links.AsNoTracking().AsAsyncEnumerable().WithCancellation(cancel))
        {
            links++;
        }

        var sources = await db.Sources.AsNoTracking().ToListAsync(cancel);
        var contributors = await db.Contributors.AsNoTracking().ToListAsync(cancel);
        if (people != info.People || links != info.Links
            || !sources.Any(s => s.Kind == SourceKind.Manual) || contributors.Count == 0
            || sources.Select(s => s.Name).Concat(contributors.Select(c => c.DisplayName))
                .Any(name => PersonText.Read(name, null).Problems.Count > 0))
        {
            throw Refused();
        }
    }

    private static HandshakesDb Open(SqliteConnection connection) =>
        new(new DbContextOptionsBuilder<HandshakesDb>().UseSqlite(connection).Options);

    private static BackupRefusedException Newer() => new("This backup was made by a newer version of Handshakes.");

    private static BackupRefusedException Refused(Exception? error = null) =>
        new("The database in this backup is damaged, or was not made by Handshakes.", error);

    // These names come from the app's own classes, never from a backup.
    private static string NameOf(HandshakesDb db, Type table) => db.Model.FindEntityType(table)!.GetTableName()!;

    private static IEnumerable<string> ColumnsOf(HandshakesDb db, Type table) =>
        db.Model.FindEntityType(table)!.GetProperties().Select(p => p.GetColumnName());

    private static async Task RunAsync(SqliteConnection connection, string sql, CancellationToken cancel)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancel);
    }

    private static async Task<T> ReadAsync<T>(SqliteConnection connection, string sql, CancellationToken cancel)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (T)(await command.ExecuteScalarAsync(cancel))!;
    }
}
