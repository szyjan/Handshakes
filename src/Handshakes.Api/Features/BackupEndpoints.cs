using Handshakes.Api.Backup;
using Handshakes.Api.Graph;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Handshakes.Api.Features;

/// <param name="Added">Whether the file came from elsewhere.</param>
/// <param name="CreatedAt">Null if the file cannot be read, like the other facts from inside the file.</param>
public record BackupSummary(
    string FileName, long Bytes, bool Added, DateTimeOffset? CreatedAt, BackupReason? Reason, int? People, int? Links);

/// <param name="People">How many people and links the app has now, to compare a backup with.</param>
public record BackupList(string Folder, int People, int Links, IReadOnlyList<BackupSummary> Backups);

public static class BackupEndpoints
{
    public const long MaxUploadBytes = BackupFile.MaxDatabaseBytes;

    public static void MapBackups(this IEndpointRouteBuilder app)
    {
        var backups = app.MapGroup("/api/backups");
        backups.MapGet("/", ListAsync).WithName("ListBackups");
        backups.MapPost("/", CreateAsync).WithName("CreateBackup");
        backups.MapGet("/{fileName}", Download).WithName("DownloadBackup");
        backups.MapDelete("/{fileName}", Delete).WithName("DeleteBackup");
        backups.MapPost("/upload", AddAsync).WithName("AddBackup")
            .Accepts<Stream>("application/zip").WithMetadata(new RequestSizeLimitAttribute(MaxUploadBytes));
        backups.MapPost("/{fileName}/restore", RestoreAsync).WithName("RestoreBackup");
    }

    private static async Task<Ok<BackupList>> ListAsync(BackupStore store, GraphStore graph, CancellationToken cancel)
    {
        var current = graph.Current;
        return TypedResults.Ok(new BackupList(
            store.Folder, current.Count, current.LinkCount, [.. (await store.ListAsync(cancel)).Select(Summary)]));
    }

    private static async Task<Results<Ok<BackupSummary>, ProblemHttpResult>> CreateAsync(
        BackupStore store, CancellationToken cancel)
    {
        try
        {
            return TypedResults.Ok(Summary(await store.CreateAsync(BackupReason.Manual, cancel)));
        }
        catch (BackupRefusedException error)
        {
            return Refused(error);
        }
    }

    private static Results<PhysicalFileHttpResult, NotFound> Download(string fileName, BackupStore store, HttpResponse response)
    {
        if (store.Find(fileName) is not { } path)
        {
            return TypedResults.NotFound();
        }

        // It holds all contacts, so the browser must not keep its own copy.
        response.Headers.CacheControl = "no-store";
        return TypedResults.PhysicalFile(path, "application/zip", Path.GetFileName(path));
    }

    private static Results<NoContent, NotFound, ProblemHttpResult> Delete(string fileName, BackupStore store)
    {
        try
        {
            return store.Delete(fileName) ? TypedResults.NoContent() : TypedResults.NotFound();
        }
        catch (BackupRefusedException error)
        {
            return Refused(error);
        }
    }

    /// <summary>Adds a backup file from elsewhere. The file is the whole request, because forms are kept in the system's own folder first.</summary>
    private static async Task<Results<Ok<BackupSummary>, ProblemHttpResult>> AddAsync(
        HttpRequest request, BackupStore store, CancellationToken cancel)
    {
        try
        {
            return TypedResults.Ok(Summary(await store.AddAsync(request.Body, cancel)));
        }
        catch (BackupRefusedException error)
        {
            return Refused(error);
        }
    }

    private static async Task<Results<NoContent, NotFound, ProblemHttpResult>> RestoreAsync(
        string fileName, BackupStore store, CancellationToken cancel)
    {
        if (store.Find(fileName) is not { } path)
        {
            return TypedResults.NotFound();
        }

        try
        {
            await store.RestoreAsync(path, cancel);
            return TypedResults.NoContent();
        }
        catch (BackupRefusedException error)
        {
            return Refused(error);
        }
    }

    private static ProblemHttpResult Refused(BackupRefusedException error) =>
        TypedResults.Problem(error.Message, statusCode: StatusCodes.Status400BadRequest);

    private static BackupSummary Summary(StoredBackup backup) => new(
        backup.FileName,
        backup.Bytes,
        backup.Added,
        backup.Info?.CreatedAt,
        backup.Info?.Reason,
        backup.Info?.People,
        backup.Info?.Links);
}
