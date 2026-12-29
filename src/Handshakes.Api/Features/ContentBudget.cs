using System.Text;
using Handshakes.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Handshakes.Api.Features;

/// <summary>The budget as the app uses it, so that a test can set a lower one.</summary>
public record ContentLimit(long Bytes = ContentBudget.Default);

/// <summary>
/// Keeps the database within a size the backup can always handle. A backup refuses a database whose content, apart from
/// pictures, is larger than 500 MB (see BackupFile). Without a limit when data is written, the app could grow past that
/// and then be unable to back up, merge or restore, because merge and restore make a backup first. This is finding A of
/// the first attacker review.
///
/// It measures the same thing the backup caps: the whole database file minus the pictures. That counts the rows, the
/// IDs, the indexes and the free pages, so many tiny rows are caught as well as a little large text. The live file is a
/// bit larger than the backup's VACUUMed copy, which only makes the limit bite a little early: a safe direction.
/// </summary>
public static class ContentBudget
{
    /// <summary>Under the backup's 500 MB cap, with room for the free pages the live file carries that a backup drops.</summary>
    public const long Default = 450L * 1024 * 1024;

    /// <summary>How many bytes some text takes. Text is stored as UTF-8, which is what the file holds.</summary>
    public static long BytesOf(params string?[] values) =>
        values.Sum(value => value is null ? 0L : Encoding.UTF8.GetByteCount(value));

    /// <summary>
    /// Whether the database still fits a backup after growing by this much non-picture content. A write that does not
    /// grow it (<paramref name="growth"/> of zero or less, such as shrinking or replacing text) is always allowed, so
    /// the owner can still edit and delete to recover. Only a growing write pays for the size check.
    /// </summary>
    public static async Task<bool> FitsAsync(HandshakesDb db, long growth, ContentLimit limit, CancellationToken cancel) =>
        growth <= 0 || await CurrentBytesAsync(db, cancel) + growth <= limit.Bytes;

    /// <summary>The live size of everything except the pictures. The page count is read from the file header, so it is cheap.</summary>
    public static Task<long> CurrentBytesAsync(HandshakesDb db, CancellationToken cancel) =>
        db.Database.SqlQueryRaw<long>(
            """
            SELECT (SELECT page_count FROM pragma_page_count) * (SELECT page_size FROM pragma_page_size)
                 - COALESCE((SELECT SUM(length(Content)) FROM Pictures), 0) AS Value
            """).SingleAsync(cancel);
}
