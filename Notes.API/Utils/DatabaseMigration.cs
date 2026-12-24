using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Notes.API.Models.Configs;
using Notes.Persistence;

namespace Notes.API.Utils;

/// <summary>
///     Applies the pending migrations at startup. The database file is copied before them, and put back if they fail: EF Core commits after each migration, so a failed
///     update can leave a database that neither version is made for.
/// </summary>
/// <param name="path">The database file. Its backups are in the folder <see cref="BackupFolder" /> next to it.</param>
/// <param name="key">The DATABASE_KEY, or null for a plain database.</param>
/// <param name="keep">How many backups stay (see <see cref="BackupConfig.Keep" />).</param>
/// <param name="logger">Where to log what was done with the backups.</param>
public class DatabaseMigration(string path, string? key, int keep, ILogger logger)
{
    public const string BackupFolder = "backup";
    public const int    DefaultKeep  = 2;

    private readonly string _path = Path.GetFullPath(path);

    /// <summary>
    ///     Backs up the database when a migration is pending, and applies the migrations.
    /// </summary>
    /// <param name="db">The database. No other connection of the app may be open.</param>
    /// <param name="convert">The rest of the update: conversions of the data that aren't migrations. The backup is put back when they fail, too.</param>
    /// <param name="cancellationToken">The token to stop with.</param>
    /// <exception cref="InvalidOperationException">The database can't be backed up. Nothing was changed.</exception>
    public async Task RunAsync(NotesDbContext db, Func<NotesDbContext, Task> convert, CancellationToken cancellationToken = default)
    {
        var     applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        string? backup  = null;

        // Not for a new database: asking a missing file for the lock would create it, and without WAL mode
        if (applied.Count > 0)
        {
            await ClearLock(db, cancellationToken);
            if (keep != 0 && db.Database.GetMigrations().Except(applied).Any())
                backup = CreateBackup(db, applied[^1]);
        }

        try
        {
            await db.Database.MigrateAsync(cancellationToken);
            await convert(db);
        }
        catch when (backup is not null)
        {
            PutBack(db, backup);
            throw;
        }

        if (backup is not null)
            DeleteOld(backup);
    }

    /// <summary>
    ///     The backups of a database file, in no order. Other files in the folder are left out.
    /// </summary>
    public static IEnumerable<FileInfo> GetBackups(string path)
    {
        var folder = new DirectoryInfo(GetFolder(path));
        if (!folder.Exists)
            return [];

        var name = new Regex($@"^{Regex.Escape(Path.GetFileName(path))}\.[0-9]{{14}}_\w+(\.[0-9]+)?\.bak$");
        return folder.EnumerateFiles().Where(f => name.IsMatch(f.Name));
    }

    private static string GetFolder(string path)
        => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, BackupFolder);

    /// <summary>
    ///     Clears the lock that EF Core left in the database when the server was killed during a migration. Every later start would wait for it forever.
    /// </summary>
    private async Task ClearLock(NotesDbContext db, CancellationToken cancellationToken)
    {
        var exists = await db.Database
                             .SqlQuery<int>($"""SELECT COUNT(*) AS "Value" FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsLock'""")
                             .SingleAsync(cancellationToken)
                   > 0;

        if (!exists || await db.Database.SqlQuery<int>($"""SELECT COUNT(*) AS "Value" FROM "__EFMigrationsLock" """).SingleAsync(cancellationToken) == 0)
            return;

        // Stops here if the lock is that of another server, which is migrating right now
        Close(db);
        await db.Database.ExecuteSqlAsync($"""DELETE FROM "__EFMigrationsLock" """, cancellationToken);
        logger.LogWarning("Cleared the migration lock of the database {Path}. An earlier start was stopped during an update.", _path);
    }

    /// <summary>
    ///     Closes the app's connections. SQLite then moves the <c>-wal</c> into the database file and deletes it and the <c>-shm</c>, so the file alone is complete.
    ///     They are never deleted here: after a crash, the <c>-wal</c> holds saved changes.
    /// </summary>
    /// <exception cref="InvalidOperationException">SQLite left one of them.</exception>
    private void Close(NotesDbContext db)
    {
        SqliteConnection.ClearPool((SqliteConnection) db.Database.GetDbConnection());

        foreach (var file in new[] { $"{_path}-wal", $"{_path}-shm" })
            if (File.Exists(file))
                throw new InvalidOperationException($"The database can't be closed: {file} is still there. Another program has the database open, or the disk is full.");
    }

    /// <returns>The path of the backup, which is complete and readable.</returns>
    private string CreateBackup(NotesDbContext db, string migration)
    {
        var folder    = GetFolder(_path);
        var name      = Path.Combine(folder, $"{Path.GetFileName(_path)}.{migration}");
        var temporary = Path.Combine(folder, $"{Path.GetFileName(_path)}.tmp");

        try
        {
            Close(db);
            Directory.CreateDirectory(folder);
            DeleteTemporary(temporary);
            File.Copy(_path, temporary);

            // On the disk before the update starts, in case the power fails during it
            using (var file = File.OpenHandle(temporary, access: FileAccess.ReadWrite))
            {
                RandomAccess.FlushToDisk(file);
            }

            Check(temporary);

            // The name is taken after going back to a backup and updating again. Both hold different notes, so both stay
            var backup = $"{name}.bak";
            for (var i = 2; File.Exists(backup); i++)
                backup = $"{name}.{i}.bak";

            File.Move(temporary, backup);
            logger.LogInformation("Backed up the database to {Backup} before updating it.", backup);
            return backup;
        }
        catch (Exception ex)
        {
            TryDelete(() => DeleteTemporary(temporary), temporary);
            throw new InvalidOperationException($"The database {_path} needs an update, but backing it up first failed. It wasn't changed.", ex);
        }
    }

    /// <summary>
    ///     Opens a copy of the database with the key and checks that it is intact.
    /// </summary>
    private void Check(string copy)
    {
        using var connection = new SqliteConnection(DatabaseEncryption.GetConnectionString(copy, key, false));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA quick_check";
        if (command.ExecuteScalar() is not "ok")
            throw new InvalidOperationException("The copy of the database failed its integrity check.");
    }

    /// <summary>
    ///     Puts the backup back after a failed update. It is moved, so a server that is restarted over and over doesn't fill the disk with copies.
    /// </summary>
    private void PutBack(NotesDbContext db, string backup)
    {
        try
        {
            Close(db);
            File.Move(backup, _path, true);
            logger.LogWarning("The update of the database {Path} failed. Its backup was put back, so it is as it was before the update.", _path);
        }
        catch (Exception ex)
        {
            // Not thrown: the error of the update is the one to show
            logger.LogCritical(ex,
                               "The update of the database {Path} failed, and its backup couldn't be put back. To do it by hand, stop the server, delete the database with its -wal and -shm files, and copy {Backup} to its place.",
                               _path,
                               backup);
        }
    }

    /// <summary>
    ///     Deletes the oldest backups beyond the number to keep. The new one always stays.
    /// </summary>
    private void DeleteOld(string backup)
    {
        if (keep == BackupConfig.KeepAll)
            return;

        foreach (var old in GetBackups(_path)
                           .Where(f => f.FullName != backup)
                           .OrderByDescending(f => f.LastWriteTimeUtc)
                           .ThenByDescending(f => f.Name, StringComparer.Ordinal)
                           .Skip(keep - 1)
                           .ToList())
            if (TryDelete(old.Delete, old.FullName))
                logger.LogInformation("Deleted the old backup {Backup}.", old.FullName);
    }

    private static void DeleteTemporary(string temporary)
    {
        // With what a start that was killed while checking its copy may have left
        foreach (var file in new[] { temporary, $"{temporary}-wal", $"{temporary}-shm" })
            File.Delete(file);
    }

    private bool TryDelete(Action delete, string file)
    {
        try
        {
            delete();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Failed to delete {File}.", file);
            return false;
        }
    }
}