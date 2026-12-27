using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Handshakes.Api.Features;

namespace Handshakes.Api.Backup;

public enum BackupReason { Manual, BeforeRestore, BeforeUpgrade, BeforeMerge }

/// <summary>What backup.json inside a backup says about it.</summary>
/// <param name="Format">Goes up when the content of the zip file changes, so that an older app can say it is too old.</param>
/// <param name="Migration">The newest database migration, which tells how the tables look.</param>
/// <param name="DatabaseSha256">A fingerprint of the database file, to notice damage.</param>
public record BackupInfo(
    int Format, DateTimeOffset CreatedAt, BackupReason Reason, string Migration, int People, int Links, string DatabaseSha256);

/// <summary>A backup that cannot be used. The message says why, in words for the owner.</summary>
public class BackupRefusedException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Writes and reads the zip file of a backup. The format is described in docs/data-model-physical.md.</summary>
public static class BackupFile
{
    public const int Format = 1;

    /// <summary>Everything in the database except pictures.</summary>
    private const long MaxTextBytes = 500L * 1024 * 1024;
    public const long MaxDatabaseBytes = EvidenceEndpoints.MaxAllPictureBytes + MaxTextBytes;
    private const int MaxInfoBytes = 16 * 1024;
    private const string InfoName = "backup.json";
    private const string DatabaseName = "handshakes.db";
    private const string Damaged = "This is not a complete Handshakes backup. The file may be damaged.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <summary>Whether a database is small enough to back up and to restore. A backup must never be refused when it is needed.</summary>
    public static bool Fits(long databaseBytes, long pictureBytes) =>
        pictureBytes <= EvidenceEndpoints.MaxAllPictureBytes && databaseBytes - pictureBytes <= MaxTextBytes;

    /// <param name="info">Everything about the backup except the fingerprint, which is added here.</param>
    /// <param name="pictureBytes">How much of the database is pictures.</param>
    public static async Task WriteAsync(
        string zipPath, string databasePath, long pictureBytes, BackupInfo info, CancellationToken cancel)
    {
        await using var database = File.OpenRead(databasePath);
        info = info with { DatabaseSha256 = Convert.ToHexString(await SHA256.HashDataAsync(database, cancel)) };
        database.Position = 0;
        await using var file = File.Create(zipPath);
        await using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            await using (var entry = await zip.CreateEntry(InfoName).OpenAsync(cancel))
            {
                await JsonSerializer.SerializeAsync(entry, info, Json, cancel);
            }

            // Pictures do not get smaller, and trying takes most of the time of a large backup.
            var compression = pictureBytes > database.Length / 2 ? CompressionLevel.NoCompression : CompressionLevel.Fastest;
            await using (var entry = await zip.CreateEntry(DatabaseName, compression).OpenAsync(cancel))
            {
                await database.CopyToAsync(entry, cancel);
            }
        }

        // Windows may keep new files in memory for a while. This one must survive a power cut right after a restore or upgrade.
        file.Flush(flushToDisk: true);
    }

    public static async Task<BackupInfo> ReadInfoAsync(string zipPath, CancellationToken cancel) =>
        await ReadAsync(zipPath, ReadInfoAsync, cancel);

    /// <summary>Unpacks the database, and checks that it is exactly the one that was backed up.</summary>
    public static async Task<BackupInfo> UnpackAsync(string zipPath, string databasePath, CancellationToken cancel) =>
        await ReadAsync(
            zipPath,
            async (zip, token) =>
            {
                var info = await ReadInfoAsync(zip, token);
                await using var entry = await Single(zip, DatabaseName).OpenAsync(token);
                await using (var file = File.Create(databasePath))
                {
                    await CopyAsync(entry, file, MaxDatabaseBytes, token);
                }

                await using var written = File.OpenRead(databasePath);
                var fingerprint = Convert.ToHexString(await SHA256.HashDataAsync(written, token));
                return fingerprint == info.DatabaseSha256 ? info : throw new BackupRefusedException(Damaged);
            },
            cancel);

    private static async Task<T> ReadAsync<T>(
        string zipPath, Func<ZipArchive, CancellationToken, Task<T>> read, CancellationToken cancel)
    {
        try
        {
            await using var file = File.OpenRead(zipPath);
            await CheckEndAsync(file, cancel);
            await using var zip = new ZipArchive(file, ZipArchiveMode.Read);
            return await read(zip, cancel);
        }
        catch (Exception error) when (error is InvalidDataException or JsonException or NotSupportedException)
        {
            throw new BackupRefusedException(Damaged, error);
        }
    }

    /// <summary>
    /// A zip file ends with a list of its entries, and then 22 bytes about that list. A list of millions of entries would
    /// fill the memory as soon as the file is opened, so this looks at those 22 bytes first.
    /// </summary>
    private static async Task CheckEndAsync(FileStream file, CancellationToken cancel)
    {
        const int endLength = 22;
        const int maxListLength = 1000;
        var end = new byte[endLength];
        if (file.Length < endLength)
        {
            throw new BackupRefusedException(Damaged);
        }

        file.Position = file.Length - endLength;
        await file.ReadExactlyAsync(end, cancel);
        file.Position = 0;
        var entries = BinaryPrimitives.ReadUInt16LittleEndian(end.AsSpan(10));
        long listLength = BinaryPrimitives.ReadUInt32LittleEndian(end.AsSpan(12));
        long listStart = BinaryPrimitives.ReadUInt32LittleEndian(end.AsSpan(16));
        // The four zeros mean one file, and not the larger kind of zip file that keeps its list somewhere else.
        if (!end.AsSpan(0, 8).SequenceEqual("PK\x05\x06\0\0\0\0"u8)
            || entries != 2 || listLength > maxListLength || listStart + listLength + endLength != file.Length)
        {
            throw new BackupRefusedException(Damaged);
        }
    }

    private static async Task<BackupInfo> ReadInfoAsync(ZipArchive zip, CancellationToken cancel)
    {
        await using var entry = await Single(zip, InfoName).OpenAsync(cancel);
        using var text = new MemoryStream();
        await CopyAsync(entry, text, MaxInfoBytes, cancel);

        // The format comes first, because a newer one may have other fields.
        using var json = JsonDocument.Parse(text.ToArray());
        if (json.RootElement.ValueKind != JsonValueKind.Object
            || !json.RootElement.TryGetProperty("format", out var found) || found.ValueKind != JsonValueKind.Number
            || !found.TryGetInt32(out var format) || format < 1)
        {
            throw new BackupRefusedException(Damaged);
        }

        return format > Format
            ? throw new BackupRefusedException("This backup was made by a newer version of Handshakes.")
            : json.Deserialize<BackupInfo>(Json) ?? throw new BackupRefusedException(Damaged);
    }

    /// <summary>The names of the entries are only compared, and never used as a place to write to.</summary>
    private static ZipArchiveEntry Single(ZipArchive zip, string name)
    {
        var found = zip.Entries.Where(e => e.FullName == name).ToList();
        return zip.Entries.Count == 2 && found.Count == 1 ? found[0] : throw new BackupRefusedException(Damaged);
    }

    /// <summary>Counts while copying, because the size that a zip file states can be wrong.</summary>
    private static async Task CopyAsync(Stream from, Stream to, long limit, CancellationToken cancel)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await from.ReadAsync(buffer, cancel)) > 0)
        {
            total += read;
            if (total > limit)
            {
                throw new BackupRefusedException("This backup is larger than the app accepts.");
            }

            await to.WriteAsync(buffer.AsMemory(0, read), cancel);
        }
    }
}
