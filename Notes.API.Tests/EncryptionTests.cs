using System.Text;
using Microsoft.Data.Sqlite;
using Notes.API.Models.Responses.Sync.Enums;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;

namespace Notes.API.Tests;

/// <summary>
///     Encryption at rest with DATABASE_KEY.
/// </summary>
public class EncryptionTests
{
    // With a quote, which the rekey must escape
    private const string Key = "correct horse 'battery' staple";

    private const string PlainHeader = "SQLite format 3\0";

    [Theory]
    [InlineData("wrong key")]
    [InlineData(null)]
    public async Task WrongOrMissingKey_StopsStartup(string? key)
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            await using (var factory = new NotesApiFactory(Key, directory))
            {
                factory.CreateApiClient();
            }

            await using (var factory = new NotesApiFactory(key, directory))
            {
                var ex = Assert.ThrowsAny<Exception>(() => factory.CreateApiClient());
                Assert.Contains("DATABASE_KEY", Messages(ex));
            }

            // The file is left as it was
            await using (var factory = new NotesApiFactory(Key, directory))
            {
                await factory.CreateApiClient().LoginAsAdmin();
            }

            AssertEncrypted(directory);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    ///     Checks that the file is in the SQLCipher 4 format: it opens with the key only with those cipher settings.
    /// </summary>
    private static void AssertEncrypted(string directory)
    {
        var path = Path.Combine(directory, "notes.db");
        var uri  = new Uri(path).AbsoluteUri;
        Assert.NotEqual(PlainHeader, ReadHeader(directory));

        Assert.Throws<SqliteException>(() => ReadSchema(path, null));
        Assert.Throws<SqliteException>(() => ReadSchema(uri, Key));
        Assert.Throws<SqliteException>(() => ReadSchema($"{uri}?cipher=sqlcipher&legacy=4", "wrong key"));
        Assert.True(ReadSchema($"{uri}?cipher=sqlcipher&legacy=4", Key) > 0);
    }

    private static long ReadSchema(string dataSource, string? key)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dataSource,
            Pooling    = false
        };

        if (key is not null)
            builder.Password = key;

        using var connection = new SqliteConnection(builder.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT count(*) FROM sqlite_master";
        return (long) command.ExecuteScalar()!;
    }

    private static string ReadHeader(string directory)
    {
        using var stream = new FileStream(Path.Combine(directory, "notes.db"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var       header = new byte[PlainHeader.Length];
        stream.ReadExactly(header);
        return Encoding.ASCII.GetString(header);
    }

    private static string Messages(Exception ex)
    {
        var messages = new StringBuilder();
        for (var current = ex; current is not null; current = current.InnerException)
            messages.AppendLine(current.Message);

        if (ex is AggregateException aggregate)
            foreach (var inner in aggregate.Flatten().InnerExceptions)
                messages.AppendLine(inner.Message);

        return messages.ToString();
    }

    private static void DeleteDirectory(string directory)
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(directory, true);
        }
        catch (IOException)
        {
            // Left for the OS to clean up
        }
    }

    [Fact]
    public async Task NewDatabase_WithKey_IsEncrypted()
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            var noteId = Guid.CreateVersion7();
            await using (var factory = new NotesApiFactory(Key, directory))
            {
                var client = factory.CreateApiClient();
                await client.LoginAsAdmin();
                await client.Push(notes: [Changes.Note(noteId)]);

                Assert.Equal([noteId], (await client.Pull(0)).Notes.Select(n => n.Id));
            }

            AssertEncrypted(directory);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task PlainDatabase_IsEncryptedOnStartup()
    {
        var directory = NotesApiFactory.NewDirectory();
        try
        {
            var plainNote = Guid.CreateVersion7();
            await using (var factory = new NotesApiFactory(null, directory))
            {
                var client = factory.CreateApiClient();
                await client.LoginAsAdmin();
                await client.Push(notes: [Changes.Note(plainNote)]);
            }

            Assert.Equal(PlainHeader, ReadHeader(directory));

            var encryptedNote = Guid.CreateVersion7();
            await using (var factory = new NotesApiFactory(Key, directory))
            {
                var client = factory.CreateApiClient();
                await client.LoginAsAdmin();

                Assert.Equal([plainNote], (await client.Pull(0)).Notes.Select(n => n.Id));
                Assert.Equal(SyncResultStatus.Applied, (await client.Push(notes: [Changes.Note(encryptedNote, sortKey: "b")])).Notes[0].Status);
            }

            AssertEncrypted(directory);
            Assert.False(File.Exists(Path.Combine(directory, "notes.db" + DatabaseEncryption.BackupSuffix)));

            // Started again on the encrypted file
            await using (var factory = new NotesApiFactory(Key, directory))
            {
                var client = factory.CreateApiClient();
                await client.LoginAsAdmin();

                Assert.Equal(new[] { plainNote, encryptedNote }.Order(), (await client.Pull(0)).Notes.Select(n => n.Id).Order());
            }
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }
}