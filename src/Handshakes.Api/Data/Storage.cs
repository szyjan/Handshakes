using Handshakes.Api.Backup;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Handshakes.Api.Data;

public static class Storage
{
    /// <summary>What to do when the database itself is damaged.</summary>
    public const string Recovery =
        "If the database is damaged: stop the app, move handshakes.db, handshakes.db-wal and handshakes.db-shm out of the " +
        "data folder together, start the app again, and restore the newest backup that has the number of people you expect.";

    public static IServiceCollection AddHandshakesDb(this IServiceCollection services) =>
        services.AddDbContext<HandshakesDb>((provider, options) =>
            options.UseSqlite(ConnectionString(provider.GetRequiredService<IOptions<HandshakesOptions>>().Value)));

    /// <summary>Creates or upgrades the database, and adds what every database needs.</summary>
    public static async Task PrepareAsync(IServiceProvider services, CancellationToken cancel = default)
    {
        await using var scope = services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<HandshakesOptions>>().Value;
        Directory.CreateDirectory(options.DataFolder);

        var db = scope.ServiceProvider.GetRequiredService<HandshakesDb>();
        var backups = scope.ServiceProvider.GetRequiredService<BackupStore>();
        backups.ClearTemp();
        if (File.Exists(DatabasePath(options)))
        {
            if (new FileInfo(DatabasePath(options)).Length == 0 && backups.Any())
            {
                // Otherwise the app would quietly start without anybody in it.
                throw new InvalidOperationException("The database file is empty, although there are backups.");
            }

            // Left behind if the app was stopped during an upgrade. The next upgrade would wait for it forever.
            // Two apps never use one data folder at the same time.
            await db.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS __EFMigrationsLock", cancel);

            // Without this table, the very first start was stopped halfway, and there is nothing to back up.
            var hasPeople = await db.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE name = 'People'").SingleAsync(cancel) > 0;
            if (hasPeople && (await db.Database.GetPendingMigrationsAsync(cancel)).Any())
            {
                await backups.CreateAsync(BackupReason.BeforeUpgrade, cancel);
            }
        }

        await db.Database.MigrateAsync(cancel);

        if (!await db.Contributors.AnyAsync(cancel))
        {
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            db.Contributors.Add(new Contributor { DisplayName = "Owner", CreatedAt = now });
            db.Sources.Add(new Source { Name = "Typed in", Kind = SourceKind.Manual, CreatedAt = now });
            await db.SaveChangesAsync(cancel);
        }
    }

    private static string ConnectionString(HandshakesOptions options) => new SqliteConnectionStringBuilder
    {
        DataSource = DatabasePath(options),
        ForeignKeys = true,
    }.ToString();

    private static string DatabasePath(HandshakesOptions options) =>
        Path.Combine(Path.GetFullPath(options.DataFolder), "handshakes.db");
}
