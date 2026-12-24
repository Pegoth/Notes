using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Notes.API.Models.Configs;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;
using Notes.Persistence;

namespace Notes.API.Tests;

/// <summary>
///     Updates of a database of 1.17, which has two migrations pending, and the backup made before them.
/// </summary>
public sealed class DatabaseMigrationTests : IDisposable
{
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Left for the OS to clean up
        }
    }

    private const string Key           = "correct horse 'battery' staple";
    private const string LastMigration = "20261222173753_Passkeys";
    private const string BackupName    = $"notes.db.{LastMigration}.bak";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _directory = NotesApiFactory.NewDirectory();

    private string DatabasePath => Path.Combine(_directory, "notes.db");

    private string BackupFolder => Path.Combine(_directory, "backup");

    [Theory]
    [InlineData(null)]
    [InlineData(Key)]
    public async Task PendingMigration_IsBackedUpFirst(string? key)
    {
        await CreateOldDatabase(key);

        await using (var factory = new NotesApiFactory(key, _directory))
        {
            factory.CreateApiClient();

            await using var db = factory.CreateDbContext();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
            Assert.Equal(["bob"], await db.Users.Select(u => u.UserName).ToListAsync(Ct));
        }

        Assert.Equal("wal", Query(DatabasePath, key, "PRAGMA journal_mode"));

        // The database as it was, without a key only when the database has none
        Assert.Equal([BackupName], GetBackups());
        var backup = Path.Combine(BackupFolder, BackupName);
        Assert.Equal(LastMigration, GetLastMigration(backup, key));
        Assert.Equal("bob", Query(backup, key, "SELECT group_concat(UserName) FROM Users"));
        Assert.Equal(key is null, Encoding.ASCII.GetString(await File.ReadAllBytesAsync(backup, Ct), 0, 15) == "SQLite format 3");
    }

    [Theory]
    [InlineData(null, new[] { "notes.db.20261201000000_A.bak", $"notes.db.{LastMigration}.bak", $"notes.db.{LastMigration}.2.bak" }, new[] { "notes.db.20261201000000_A.bak" })]
    [InlineData(1, new[] { "notes.db.20261201000000_A.bak", $"notes.db.{LastMigration}.bak", $"notes.db.{LastMigration}.2.bak" }, new[] { "notes.db.20261201000000_A.bak", $"notes.db.{LastMigration}.bak" })]
    [InlineData(BackupConfig.KeepAll, new[] { "notes.db.20261201000000_A.bak", $"notes.db.{LastMigration}.bak", $"notes.db.{LastMigration}.2.bak" }, new string[0])]
    [InlineData(0, new[] { "notes.db.20261201000000_A.bak", $"notes.db.{LastMigration}.bak" }, new string[0])]
    public async Task Keep_DeletesTheOldestOwnBackups(int? keep, string[] made, string[] deleted)
    {
        await CreateOldDatabase();
        Directory.CreateDirectory(BackupFolder);

        // A backup of the same name is there already, as after going back to it. The files of the user and of another database stay
        string[] others = ["mine.txt", "notes.db.mine.bak", "other.db.20261201000000_A.bak"];
        var      day    = 1;
        foreach (var name in new[] { "notes.db.20261201000000_A.bak", BackupName }.Concat(others))
        {
            var file = Path.Combine(BackupFolder, name);
            await File.WriteAllTextAsync(file, name, Ct);
            File.SetLastWriteTimeUtc(file,
                                     new(2026,
                                         12,
                                         day++,
                                         0,
                                         0,
                                         0,
                                         DateTimeKind.Utc));
        }

        await Migrate(keep ?? DatabaseMigration.DefaultKeep);

        Assert.Equal(made.Except(deleted).Concat(others).Order(StringComparer.Ordinal), GetBackups());
        if (!deleted.Contains(BackupName))
            Assert.Equal(BackupName, await File.ReadAllTextAsync(Path.Combine(BackupFolder, BackupName), Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeftoverLock_IsCleared(bool pending)
    {
        await CreateOldDatabase();
        if (!pending)
            await Migrate();

        Execute(DatabasePath, """INSERT INTO "__EFMigrationsLock" ("Id", "Timestamp") VALUES (1, '2026-12-24 12:00:00')""");

        // EF waits for the lock forever, so a failure is a timeout
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var logs = new LogCollector();
        await Migrate(logger: logs, cancellationToken: timeout.Token);

        Assert.Contains(logs.Messages, m => m.StartsWith("Cleared the migration lock", StringComparison.Ordinal));
        Assert.Equal(0L, Query(DatabasePath, null, """SELECT count(*) FROM "__EFMigrationsLock" """));

        // Not in the backup either, so going back to it doesn't bring the lock back
        if (pending)
            Assert.Equal(0L, Query(Path.Combine(BackupFolder, BackupName), null, """SELECT count(*) FROM "__EFMigrationsLock" """));
    }

    /// <summary>
    ///     Makes a database of 1.17 with the user bob, and closes it.
    /// </summary>
    private async Task CreateOldDatabase(string? key = null)
    {
        Directory.CreateDirectory(_directory);
        await using (var db = CreateDbContext(DatabasePath, key))
        {
            await db.Database.MigrateAsync("Passkeys", Ct);
        }

        Execute(DatabasePath, InsertUser(1, "bob"), key);
        Assert.Equal([DatabasePath], Directory.GetFiles(_directory));
    }

    private static string InsertUser(int id, string name)
        => $"""
            INSERT INTO Users (Id, UserName, NormalizedUserName, PasswordHash, IsAdmin, SyncRevision, HistoryFloor, CreatedAt)
            VALUES ({id}, '{name}', '{name.ToUpperInvariant()}', 'x', 0, 0, 0, '2026-12-24T12:00:00.0000000Z')
            """;

    /// <summary>
    ///     Unpooled: the other tests clear every pool while this one runs.
    /// </summary>
    private static NotesDbContext CreateDbContext(string path, string? key = null)
        => new(new DbContextOptionsBuilder<NotesDbContext>().UseSqlite(DatabaseEncryption.GetConnectionString(path, key, false)).Options);

    /// <summary>
    ///     Runs the update without the rest of the API.
    /// </summary>
    private async Task Migrate(int keep = DatabaseMigration.DefaultKeep, Func<NotesDbContext, Task>? convert = null, ILogger? logger = null, CancellationToken? cancellationToken = null)
    {
        await using var db = new NotesDbContext(new DbContextOptionsBuilder<NotesDbContext>().UseSqlite(DatabaseEncryption.GetConnectionString(DatabasePath, null)).Options);
        try
        {
            await new DatabaseMigration(DatabasePath, null, keep, logger ?? NullLogger.Instance).RunAsync(db, convert ?? (_ => Task.CompletedTask), cancellationToken ?? Ct);
        }
        finally
        {
            SqliteConnection.ClearPool((SqliteConnection) db.Database.GetDbConnection());
        }
    }

    private static SqliteConnection Open(string path, string? key = null)
    {
        var connection = new SqliteConnection(DatabaseEncryption.GetConnectionString(path, key, false));
        connection.Open();
        return connection;
    }

    private static void Execute(string path, string sql, string? key = null)
    {
        using var connection = Open(path, key);
        Execute(connection, sql);
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static object? Query(string path, string? key, string sql)
    {
        using var connection = Open(path, key);
        using var command    = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static object? GetLastMigration(string path, string? key = null)
        => Query(path, key, """SELECT max("MigrationId") FROM "__EFMigrationsHistory" """);

    /// <summary>
    ///     The names of every file in the backup folder.
    /// </summary>
    private IEnumerable<string?> GetBackups()
        => Directory.GetFiles(BackupFolder).Select(Path.GetFileName).Order(StringComparer.Ordinal);

    [Fact]
    public async Task BackupFails_StopsBeforeTheUpdate()
    {
        await CreateOldDatabase();
        var before = await File.ReadAllBytesAsync(DatabasePath, Ct);

        // A file where the folder should be
        await File.WriteAllTextAsync(BackupFolder, "", Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Migrate());

        Assert.Equal(before, await File.ReadAllBytesAsync(DatabasePath, Ct));
    }

    [Fact]
    public async Task ConversionFails_PutsTheBackupBack()
    {
        await CreateOldDatabase();
        var before = await File.ReadAllBytesAsync(DatabasePath, Ct);
        var logs   = new LogCollector();

        await Assert.ThrowsAsync<TimeZoneNotFoundException>(() => Migrate(convert: async db =>
                                                                          {
                                                                              Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
                                                                              throw new TimeZoneNotFoundException();
                                                                          },
                                                                          logger: logs));

        Assert.Single(logs.Messages, m => m.Contains("Its backup was put back"));

        Assert.Equal(before, await File.ReadAllBytesAsync(DatabasePath, Ct));
        Assert.Empty(GetBackups());
    }

    [Fact]
    public async Task Encrypting_WarnsOfPlainBackups()
    {
        await CreateOldDatabase();
        await Migrate();
        var logs = new LogCollector();

        DatabaseEncryption.Prepare(DatabasePath, Key, logs);

        Assert.Single(logs.Messages, m => m.StartsWith($"The backup {Path.Combine(BackupFolder, BackupName)} is from before the encryption", StringComparison.Ordinal));

        // Neither for an encrypted one, nor again at the next start
        File.Copy(DatabasePath, Path.Combine(BackupFolder, BackupName), true);
        DatabaseEncryption.Prepare(DatabasePath, Key, logs);
        Assert.Single(logs.Messages, m => m.StartsWith("The backup", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FailedMigration_PutsTheBackupBack_AtEveryStart()
    {
        await CreateOldDatabase();

        // The first migration goes through and is committed, then the second one can't create this table
        Execute(DatabasePath, """CREATE TABLE "Shares" ("Id" INTEGER)""");
        var before = await File.ReadAllBytesAsync(DatabasePath, Ct);

        for (var i = 0; i < 2; i++)
        {
            await using (var factory = new NotesApiFactory(directory: _directory))
            {
                Assert.ThrowsAny<Exception>(() => factory.CreateApiClient());
            }

            Assert.Equal(before, await File.ReadAllBytesAsync(DatabasePath, Ct));
            Assert.Equal([DatabasePath], Directory.GetFiles(_directory));
            Assert.Empty(GetBackups());
        }
    }

    [Fact]
    public async Task KilledServer_LeavesItsLastChangesToTheBackup()
    {
        await CreateOldDatabase();

        // The files as a killed server leaves them: the last change is only in the -wal
        var running = Path.Combine(_directory, "running.db");
        File.Move(DatabasePath, running);
        await using (var connection = Open(running))
        {
            Execute(connection, InsertUser(2, "carol"));
            File.Copy(running, DatabasePath);
            Assert.Equal("bob", Query(DatabasePath, null, "SELECT group_concat(UserName) FROM Users"));
            File.Copy($"{running}-wal", $"{DatabasePath}-wal");
        }

        // Without the API, whose check of the key already moves the -wal into the file
        await Migrate();

        Assert.Equal([BackupName], GetBackups());
        Assert.Equal("bob,carol", Query(Path.Combine(BackupFolder, BackupName), null, "SELECT group_concat(UserName) FROM Users"));
        Assert.Equal("bob,carol", Query(DatabasePath, null, "SELECT group_concat(UserName) FROM Users"));
    }

    [Fact]
    public async Task NothingPending_MakesNoBackup()
    {
        // A new database, then a second start on it. With a key, because a plain one starts as a copy of the template
        for (var i = 0; i < 2; i++)
        {
            await using var factory = new NotesApiFactory(Key, _directory);
            factory.CreateApiClient();
        }

        Assert.False(Directory.Exists(BackupFolder));
        Assert.Equal("wal", Query(DatabasePath, Key, "PRAGMA journal_mode"));
    }

    [Fact]
    public async Task OpenElsewhere_StopsBeforeTheUpdate()
    {
        await CreateOldDatabase();
        await using (var other = Open(DatabasePath))
        {
            Execute(other, "UPDATE Users SET UserName = 'carol'");

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Migrate());
            Assert.Contains("notes.db-wal", ex.InnerException!.Message);

            // The lock can be that of the other server
            Execute(other, """INSERT INTO "__EFMigrationsLock" ("Id", "Timestamp") VALUES (1, '2026-12-24 12:00:00')""");
            ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Migrate());
            Assert.Contains("notes.db-wal", ex.Message);
        }

        Assert.False(Directory.Exists(BackupFolder));
        Assert.Equal(LastMigration, GetLastMigration(DatabasePath));
        Assert.Equal("carol", Query(DatabasePath, null, "SELECT group_concat(UserName) FROM Users"));
        Assert.Equal(1L, Query(DatabasePath, null, """SELECT count(*) FROM "__EFMigrationsLock" """));
    }

    [Fact]
    public async Task PuttingBackFails_NamesTheBackup()
    {
        await CreateOldDatabase();
        var               logs  = new LogCollector();
        SqliteConnection? other = null;
        try
        {
            // The error of the update is the one thrown
            await Assert.ThrowsAsync<TimeZoneNotFoundException>(() => Migrate(convert: _ =>
                                                                              {
                                                                                  other = Open(DatabasePath);
                                                                                  Execute(other, "UPDATE Users SET UserName = 'carol'");
                                                                                  throw new TimeZoneNotFoundException();
                                                                              },
                                                                              logger: logs));
        }
        finally
        {
            other?.Dispose();
        }

        Assert.Equal([BackupName], GetBackups());
        Assert.Single(logs.Messages, m => m.Contains($"copy {Path.Combine(BackupFolder, BackupName)} to its place"));
    }

    [Fact]
    public async Task WrongKeep_StopsStartup()
    {
        await using var factory = new NotesApiFactory(directory: _directory, settings: new Dictionary<string, string> { ["Backup:Keep"] = "-2" });

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateApiClient());

        Assert.Contains("Backup:Keep", ex.ToString());
    }
}