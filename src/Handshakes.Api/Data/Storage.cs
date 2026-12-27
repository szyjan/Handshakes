using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Handshakes.Api.Data;

public static class Storage
{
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
        DataSource = Path.Combine(Path.GetFullPath(options.DataFolder), "handshakes.db"),
        ForeignKeys = true,
    }.ToString();
}
