using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace Notes.API.Utils;

/// <summary>
///     Encryption at rest of the SQLite file (SQLite3 Multiple Ciphers), keyed by <c>DATABASE_KEY</c>. Without a key the file is plain.
///     The SQLCipher 4 scheme is used instead of the library's default, so DB Browser for SQLite (SQLCipher) and the sqlcipher command line can open the file with the key.
/// </summary>
public static class DatabaseEncryption
{
    public const string BackupSuffix = ".plain-backup";

    private const string WrongKeyMessage = "The database can't be opened: wrong or missing DATABASE_KEY.";

    private static ReadOnlySpan<byte> PlainHeader => "SQLite format 3\0"u8;

    /// <summary>
    ///     The connection string of the app, or without <paramref name="pooling" /> one that closes the file with the connection.
    /// </summary>
    public static string GetConnectionString(string path, string? key, bool pooling = true)
        => string.IsNullOrEmpty(key)
               ? Build(path, null, pooling)
               : Build(ToCipherUri(path), key, pooling);

    /// <summary>
    ///     Checks an existing database file against the key before EF opens it, and encrypts a plain file once a key is set. A plain copy is kept next to the file until
    ///     the encrypted one checks out.
    /// </summary>
    /// <exception cref="InvalidOperationException">The file opens neither with nor without the key.</exception>
    public static void Prepare(string path, string? key, ILogger logger)
    {
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
            return;

        if (string.IsNullOrEmpty(key))
        {
            if (!CanRead(Build(path, null, false)))
                throw new InvalidOperationException(WrongKeyMessage);

            return;
        }

        var encrypted = Build(ToCipherUri(path), key, false);
        if (CanRead(encrypted))
            return;

        // Opened with the cipher settings, so the rekey uses them
        var plain = Build(ToCipherUri(path), null, false);
        if (!CanRead(plain))
            throw new InvalidOperationException(WrongKeyMessage);

        Encrypt(path, plain, encrypted, key, logger);
    }

    private static void Encrypt(string path, string plain, string encrypted, string key, ILogger logger)
    {
        var backup = path + BackupSuffix;
        logger.LogWarning("The database {Path} isn't encrypted. Encrypting it with DATABASE_KEY.", path);

        try
        {
            // Rekeying needs a rollback journal. Leaving WAL also moves its content into the file, so the copy is complete.
            using (var connection = Open(plain))
            {
                Execute(connection, "PRAGMA journal_mode = DELETE");
                File.Copy(path, backup, true);
                Execute(connection, $"PRAGMA rekey = {Quote(connection, key)}");
            }

            using (var connection = Open(encrypted))
            {
                Execute(connection, "PRAGMA journal_mode = WAL");
                if (Query(connection, "PRAGMA quick_check") is not "ok")
                    throw new InvalidOperationException("The encrypted database failed its integrity check.");

                Query(connection, "SELECT count(*) FROM sqlite_master");
            }
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Failed to encrypt the database {Path}. The plain copy is kept as {Backup}.", path, backup);
            throw;
        }

        File.Delete(backup);
        logger.LogInformation("The database {Path} is now encrypted.", path);

        foreach (var old in DatabaseMigration.GetBackups(path).Where(b => IsPlain(b.FullName)))
            logger.LogWarning("The backup {Backup} is from before the encryption, so anyone can read it without the key. Delete it if you no longer need it.", old.FullName);
    }

    /// <summary>
    ///     True when the file starts as a plain database does. The start of an encrypted one is random.
    /// </summary>
    private static bool IsPlain(string path)
    {
        using var file   = File.OpenRead(path);
        var       header = new byte[PlainHeader.Length];
        return file.ReadAtLeast(header, header.Length, false) == header.Length && PlainHeader.SequenceEqual(header);
    }

    private static string ToCipherUri(string path)
        => $"{new Uri(Path.GetFullPath(path)).AbsoluteUri}?cipher=sqlcipher&legacy=4";

    private static string Build(string dataSource, string? key, bool pooling = true)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dataSource,
            Pooling    = pooling
        };

        if (!string.IsNullOrEmpty(key))
            builder.Password = key;

        return builder.ToString();
    }

    /// <summary>
    ///     False when the file isn't a database with these settings: encrypted while opened without the key, plain while opened with it, or a wrong key.
    /// </summary>
    private static bool CanRead(string connectionString)
    {
        try
        {
            using var connection = Open(connectionString);
            Query(connection, "SELECT count(*) FROM sqlite_master");
            return true;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == raw.SQLITE_NOTADB)
        {
            return false;
        }
    }

    private static SqliteConnection Open(string connectionString)
    {
        var connection = new SqliteConnection(connectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Pragmas take no parameters, so the key is quoted by SQLite itself.
    /// </summary>
    private static string Quote(SqliteConnection connection, string value)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT quote($value)";
        command.Parameters.AddWithValue("$value", value);
        return (string) command.ExecuteScalar()!;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static object? Query(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}