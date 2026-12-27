using Handshakes.Api.Backup;
using Handshakes.Api.Data;
using Handshakes.Api.Graph;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Handshakes.Api.Features;

/// <param name="Name">The name that the kept person gets.</param>
/// <param name="Version">From the preview that the owner agreed to.</param>
public record MergeRequest(string Name, string? Description, string Version);

/// <summary>Merging two entries that turn out to be the same person. The first person in the address is kept.</summary>
public static class MergeEndpoints
{
    public static void MapMerging(this IEndpointRouteBuilder app)
    {
        var merge = app.MapGroup("/api/people/{id}/merge/{otherId}")
            .WithMetadata(new RequestSizeLimitAttribute(EditEndpoints.MaxBodyBytes));
        merge.MapGet("/", PreviewAsync).WithName("PreviewMerge");
        merge.MapPost("/", MergeAsync).WithName("MergePeople");
    }

    private static async Task<Results<Ok<MergePreview>, NotFound, ValidationProblem>> PreviewAsync(
        string id, string otherId, HandshakesDb db, CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var kept) || !PersonId.TryRead(otherId, out var removed))
        {
            return TypedResults.NotFound();
        }

        if (kept == removed)
        {
            return SamePerson();
        }

        await using var transaction = await Merge.ReadOnlyAsync(db, cancel);
        return await Merge.ReadAsync(db, kept, removed, cancel) switch
        {
            null => TypedResults.NotFound(),
            { IsTwoContributors: true } => TwoContributors(),
            var merge => TypedResults.Ok(merge.Preview),
        };
    }

    private static async Task<Results<Ok<GraphPerson>, NotFound, ValidationProblem, ProblemHttpResult>> MergeAsync(
        string id,
        string otherId,
        MergeRequest body,
        GraphStore store,
        BackupStore backups,
        TimeProvider time,
        CancellationToken cancel)
    {
        if (!PersonId.TryRead(id, out var kept) || !PersonId.TryRead(otherId, out var removed))
        {
            return TypedResults.NotFound();
        }

        if (kept == removed)
        {
            return SamePerson();
        }

        var text = PersonText.Read(body.Name, body.Description);
        if (text.Problems.Count > 0)
        {
            return TypedResults.ValidationProblem(text.Problems);
        }

        try
        {
            return await store.ChangeAsync<Results<Ok<GraphPerson>, NotFound, ValidationProblem, ProblemHttpResult>>(
                async db =>
                {
                    if (await Merge.ReadAsync(db, kept, removed, cancel) is not { } merge)
                    {
                        return TypedResults.NotFound();
                    }

                    if (merge.IsTwoContributors)
                    {
                        return TwoContributors();
                    }

                    if (merge.Preview.Version != body.Version)
                    {
                        return Problem("version", "Something about these two people has changed. Look at the preview again before you merge.");
                    }

                    // Made while no other change can run, and before the first change here, so it holds exactly what was previewed.
                    await backups.CreateBeforeAsync(BackupReason.BeforeMerge, "nothing was merged", cancel);
                    await merge.ApplyAsync(text.Name, text.Description, time.GetUtcNow().UtcDateTime, cancel);
                    return TypedResults.Ok(new GraphPerson(kept, text.Name, merge.Preview.Kept.PhotoId ?? merge.Preview.Removed.PhotoId));
                },
                cancel);
        }
        catch (BackupRefusedException error)
        {
            return TypedResults.Problem(error.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }

    private static ValidationProblem SamePerson() => Problem("otherId", "A person cannot be merged with themselves.");

    private static ValidationProblem TwoContributors() =>
        Problem("otherId", "These two are different people who both add data to the app, so they cannot be merged.");

    private static ValidationProblem Problem(string field, string text) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [text] });
}
