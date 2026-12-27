using Handshakes.Api.Data;
using Handshakes.Api.Sample;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Handshakes.Api.Tests;

/// <summary>The real app on a database in its own temporary folder. Two apps can share a folder, to test a restart.</summary>
public sealed class TestApp(string? folder = null, bool sampleData = false) : WebApplicationFactory<Program>
{
    public string Folder { get; } = folder ?? Directory.CreateTempSubdirectory("handshakes-test-").FullName;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(Storage.FolderSetting, Folder);
        builder.UseSetting(SampleData.Setting, sampleData.ToString());

        // A stand-in for the built frontend, so that the tests do not depend on it.
        var page = Directory.CreateDirectory(Path.Combine(Folder, "page")).FullName;
        File.WriteAllText(Path.Combine(page, "index.html"), "<title>Handshakes</title>");
        builder.UseWebRoot(page);
    }

    public async Task WithDbAsync(Func<HandshakesDb, Task> work)
    {
        await using var scope = Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<HandshakesDb>());
    }

    public void DeleteFolder()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(Folder, recursive: true);
    }
}
