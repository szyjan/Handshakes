using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Data;

public static class Storage
{
    public const string FolderSetting = "Handshakes:DataFolder";

    public static IServiceCollection AddHandshakesDb(this IServiceCollection services) =>
        services.AddDbContext<HandshakesDb>((provider, options) =>
            options.UseSqlite(ConnectionString(provider.GetRequiredService<IConfiguration>())));

    /// <summary>Creates or upgrades the database, and adds what every database needs.</summary>
    public static async Task PrepareAsync(IServiceProvider services, CancellationToken cancel = default)
    {
        await using var scope = services.CreateAsyncScope();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        Directory.CreateDirectory(DataFolder(configuration));

        var db = scope.ServiceProvider.GetRequiredService<HandshakesDb>();
        await db.Database.MigrateAsync(cancel);

        if (!await db.Contributors.AnyAsync(cancel))
        {
            var now = DateTime.UtcNow;
            db.Contributors.Add(new Contributor { DisplayName = "Owner", CreatedAt = now });
            db.Sources.Add(new Source { Name = "Typed in", Kind = SourceKind.Manual, CreatedAt = now });
            await db.SaveChangesAsync(cancel);
        }
    }

    private static string ConnectionString(IConfiguration configuration) => new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(DataFolder(configuration), "handshakes.db"),
        ForeignKeys = true,
    }.ToString();

    private static string DataFolder(IConfiguration configuration) =>
        configuration[FolderSetting] is { Length: > 0 } folder
            ? Path.GetFullPath(folder)
            : throw new InvalidOperationException(
                $"Set {FolderSetting} to the folder that holds the database. The start command does this for you.");
}
