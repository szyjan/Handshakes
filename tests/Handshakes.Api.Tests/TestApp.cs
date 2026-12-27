using Handshakes.Api.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Handshakes.Api.Tests;

/// <summary>The real app on a database in its own temporary folder. Two apps can share a folder, to test a restart.</summary>
public sealed class TestApp(string? folder = null, bool sampleData = false, string? dataFolder = null) : WebApplicationFactory<Program>
{
    public string Folder { get; } = folder ?? Directory.CreateTempSubdirectory("handshakes-test-").FullName;

    /// <summary>The time in the tested app, which stands still.</summary>
    public static DateTime Now { get; } = new(2026, 12, 27, 13, 0, 0, DateTimeKind.Utc);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Handshakes:DataFolder", dataFolder ?? Folder);
        builder.UseSetting("Handshakes:SampleData", sampleData.ToString());

        // A stand-in for the built frontend, so that the tests do not depend on it.
        var page = Directory.CreateDirectory(Path.Combine(Folder, "page")).FullName;
        File.WriteAllText(Path.Combine(page, "index.html"), "<title>Handshakes</title>");
        builder.UseWebRoot(page);
        builder.ConfigureServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new StoppedClock())));
    }

    public async Task WithDbAsync(Func<HandshakesDb, Task> work)
    {
        await using var scope = Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<HandshakesDb>());
    }

    public class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public void DeleteFolder()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(Folder, recursive: true);
    }
}
