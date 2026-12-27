using System.Globalization;
using Handshakes.Api.Data;
using Handshakes.Api.Graph;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Handshakes.Api.Backup;

/// <param name="Info">Null if the file cannot be read.</param>
public record StoredBackup(string FileName, long Bytes, BackupInfo? Info)
{
    /// <summary>Whether it came from elsewhere, so that it cannot be mistaken for one that this app made.</summary>
    public bool Added => FileName.Contains(BackupStore.AddedMark, StringComparison.Ordinal);
}

/// <summary>Makes, lists and restores backups. They are files in the "backups" folder, and only the owner deletes one.</summary>
public class BackupStore(
    IServiceScopeFactory scopes,
    IOptions<HandshakesOptions> options,
    GraphStore graph,
    TimeProvider time,
    ILogger<BackupStore> log)
{
    public const string AddedMark = "-added";

    public string Folder { get; } = Path.Combine(Path.GetFullPath(options.Value.DataFolder), "backups");

    /// <summary>For unfinished files. The system's own folder for these can be on a drive without space.</summary>
    private string TempFolder { get; } = Path.Combine(Path.GetFullPath(options.Value.DataFolder), "handshakes-temp");

    /// <summary>Removes what an app that was stopped halfway left behind.</summary>
    public void ClearTemp()
    {
        if (Directory.Exists(TempFolder))
        {
            // Only the folders that the app makes itself, in case this one is ever used for something else.
            foreach (var folder in Directory.GetDirectories(TempFolder)
                .Where(f => Guid.TryParseExact(Path.GetFileName(f), "N", out _)))
            {
                Remove(folder);
            }
        }
    }

    public bool Any() => Files().Any();

    /// <summary>All backups, newest first. Files that cannot be read come last.</summary>
    public async Task<IReadOnlyList<StoredBackup>> ListAsync(CancellationToken cancel)
    {
        List<StoredBackup> found = [];
        foreach (var file in Files())
        {
            BackupInfo? info = null;
            try
            {
                info = await BackupFile.ReadInfoAsync(file.FullName, cancel);
            }
            catch (Exception error) when (error is BackupRefusedException or IOException or UnauthorizedAccessException)
            {
                // Shown in the list as a file that cannot be read.
            }

            found.Add(new StoredBackup(file.Name, file.Length, info));
        }

        return [.. found.OrderByDescending(b => b.Info?.CreatedAt).ThenByDescending(b => b.FileName, StringComparer.Ordinal)];
    }

    /// <summary>The full path of a backup, or null if there is no such file. The name is only compared, never used in a path.</summary>
    public string? Find(string fileName) => Files().SingleOrDefault(f => f.Name == fileName)?.FullName;

    /// <summary>Deletes a backup because the owner asked for it.</summary>
    /// <returns>Whether there was such a file.</returns>
    public bool Delete(string fileName)
    {
        if (Find(fileName) is not { } path)
        {
            return false;
        }

        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new BackupRefusedException("This backup could not be deleted. Another program may be using the file.", error);
        }
    }

    /// <summary>Copies the live database, also while it is being used.</summary>
    public Task<StoredBackup> CreateAsync(BackupReason reason, CancellationToken cancel) => InTempAsync(async temp =>
    {
        var database = Path.Combine(temp, "copy.db");
        await using var scope = scopes.CreateAsyncScope();
        var live = scope.ServiceProvider.GetRequiredService<HandshakesDb>();
        // One moment in time, with the newest changes and without the remains of deleted rows.
        await live.Database.ExecuteSqlAsync($"VACUUM INTO {database}", cancel);

        BackupInfo info;
        long pictureBytes;
        await using (var copy = new HandshakesDb(new DbContextOptionsBuilder<HandshakesDb>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString()).Options))
        {
            pictureBytes = await BackupDatabase.PictureBytesAsync(copy, cancel);
            if (!BackupFile.Fits(new FileInfo(database).Length, pictureBytes))
            {
                throw new BackupRefusedException("The database has become too large for a backup. Backups need a higher limit in the app.");
            }

            info = new BackupInfo(
                BackupFile.Format,
                time.GetUtcNow(),
                reason,
                (await copy.Database.GetAppliedMigrationsAsync(cancel)).LastOrDefault() ?? "",
                await copy.People.CountAsync(cancel),
                await copy.Links.CountAsync(cancel),
                "");
        }

        var zip = Path.Combine(temp, "backup.zip");
        await BackupFile.WriteAsync(zip, database, pictureBytes, info, cancel);
        return Keep(zip, info, "");
    });

    /// <summary>Backs up before a change that is hard to undo. If this fails, the change must not happen.</summary>
    /// <param name="consequence">Such as "nothing was restored".</param>
    public async Task CreateBeforeAsync(BackupReason reason, string consequence, CancellationToken cancel)
    {
        try
        {
            await CreateAsync(reason, cancel);
        }
        catch (SqliteException error)
        {
            throw new BackupRefusedException(
                $"The current data could not be backed up first, so {consequence}. {Storage.Recovery}", error);
        }
        catch (BackupRefusedException error)
        {
            throw new BackupRefusedException(
                $"The current data could not be backed up first, so {consequence}. {error.Message}", error);
        }
    }

    /// <summary>Checks a backup file from elsewhere, and adds it to the list.</summary>
    public Task<StoredBackup> AddAsync(Stream content, CancellationToken cancel) => InTempAsync(async temp =>
    {
        var zip = Path.Combine(temp, "added.zip");
        await using (var file = File.Create(zip))
        {
            await content.CopyToAsync(file, cancel);
            // The owner may delete the original as soon as this one is in the list.
            file.Flush(flushToDisk: true);
        }

        var database = Path.Combine(temp, "added.db");
        var info = await BackupFile.UnpackAsync(zip, database, cancel);
        await BackupDatabase.CheckAsync(database, info, cancel);
        // Otherwise it would stay on top of the list as the newest one.
        return info.CreatedAt <= time.GetUtcNow().AddDays(1)
            ? Keep(zip, info, AddedMark)
            : throw new BackupRefusedException("This backup says that it was made in the future. Check the clock of this computer.");
    });

    /// <summary>Puts back everything from a backup, after backing up what is there now.</summary>
    public Task RestoreAsync(string path, CancellationToken cancel) => InTempAsync(async temp =>
    {
        var database = Path.Combine(temp, "restore.db");
        var info = await BackupFile.UnpackAsync(path, database, cancel);
        var restored = await BackupDatabase.CheckAsync(database, info, cancel);

        await graph.ReplaceAsync(
            restored,
            async () =>
            {
                await CreateBeforeAsync(BackupReason.BeforeRestore, "nothing was restored", cancel);

                // From here on it no longer matters whether the browser still waits for the answer.
                await using var scope = scopes.CreateAsyncScope();
                await BackupDatabase.ReplaceAsync(scope.ServiceProvider.GetRequiredService<HandshakesDb>(), database);
            },
            cancel);
        return true;
    });

    private IEnumerable<FileInfo> Files() =>
        Directory.Exists(Folder) ? new DirectoryInfo(Folder).EnumerateFiles("*.zip") : [];

    /// <summary>Moves a finished file into the folder. Its name is made from checked values, and an existing file is never replaced.</summary>
    private StoredBackup Keep(string zip, BackupInfo info, string suffix)
    {
        Directory.CreateDirectory(Folder);
        var reason = info.Reason switch
        {
            BackupReason.Manual => "manual",
            BackupReason.BeforeRestore => "before-restore",
            BackupReason.BeforeUpgrade => "before-upgrade",
            BackupReason.BeforeMerge => "before-merge",
            _ => throw new ArgumentOutOfRangeException(nameof(info)),
        };
        var when = TimeZoneInfo.ConvertTime(info.CreatedAt, time.LocalTimeZone)
            .ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        for (var number = 1; ; number++)
        {
            var name = $"handshakes-{when}-{reason}{suffix}{(number == 1 ? "" : $"-{number}")}.zip";
            var path = Path.Combine(Folder, name);
            try
            {
                File.Move(zip, path, overwrite: false);
                return new StoredBackup(name, new FileInfo(path).Length, info);
            }
            catch (IOException) when (File.Exists(path))
            {
                // Two backups in the same second. The next number is free.
            }
        }
    }

    /// <summary>Gives the work its own folder, and always removes it, because it holds a copy of all contacts.</summary>
    private async Task<T> InTempAsync<T>(Func<string, Task<T>> work)
    {
        var temp = Path.Combine(TempFolder, Guid.CreateVersion7().ToString("N"));
        try
        {
            Directory.CreateDirectory(temp);
            return await work(temp);
        }
        catch (Exception error) when (
            error is IOException and not BadHttpRequestException || error is UnauthorizedAccessException || error is SqliteException sqlite && BackupDatabase.IsAboutTheDrive(sqlite))
        {
            throw new BackupRefusedException(
                "The files could not be read or written. Check that the drive has enough space, and that the app may use the data folder.", error);
        }
        finally
        {
            Remove(temp);
        }
    }

    /// <summary>
    /// A virus scanner can hold a new file for a moment. If it stays held, the next start removes it. That must not
    /// make a restore that worked look like a failure.
    /// </summary>
    private void Remove(string folder)
    {
        for (var attempt = 1; Directory.Exists(folder); attempt++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt == 5)
                {
                    log.LogWarning(error, "Temporary files could not be removed. The next start tries again.");
                    return;
                }

                Thread.Sleep(100);
            }
        }
    }
}
