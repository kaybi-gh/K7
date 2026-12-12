using Microsoft.Data.Sqlite;

namespace K7.Clients.MAUI.Services.Authentication.TokenStore;

/// <summary>
/// SQLite file of the OpenIddict client tokens. It replaces k7-openiddict.db, which EF Core
/// created: that file only held short-lived client tokens (the refresh token is kept in
/// SecureStorage), so it is deleted instead of being read.
/// </summary>
public sealed class K7TokenDatabase
{
    public const string FileName = "k7-openiddict-tokens.db";
    private const string LegacyFileName = "k7-openiddict.db";

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS "Tokens" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "ApplicationId" TEXT NULL,
            "AuthorizationId" TEXT NULL,
            "ConcurrencyToken" TEXT NOT NULL,
            "CreationDate" TEXT NULL,
            "ExpirationDate" TEXT NULL,
            "Payload" TEXT NULL,
            "Properties" TEXT NULL,
            "RedemptionDate" TEXT NULL,
            "ReferenceId" TEXT NULL,
            "Status" TEXT NULL,
            "Subject" TEXT NULL,
            "Type" TEXT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_Tokens_ReferenceId" ON "Tokens" ("ReferenceId");
        CREATE INDEX IF NOT EXISTS "IX_Tokens_Subject" ON "Tokens" ("Subject");
        """;

    private readonly Lock _gate = new();
    private readonly string _directory;
    private readonly string _connectionString;
    private Task? _ready;

    public K7TokenDatabase(string directory)
    {
        _directory = directory;
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, FileName),
        }.ToString();
    }

    /// <summary>Creates the schema on a worker thread. Safe to call more than once.</summary>
    public Task EnsureStarted()
    {
        lock (_gate)
        {
            return _ready ??= Task.Run(Initialize);
        }
    }

    public async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        await EnsureStarted().WaitAsync(cancellationToken);
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private void Initialize()
    {
        using (var connection = new SqliteConnection(_connectionString))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = Schema;
            command.ExecuteNonQuery();
        }

        DeleteLegacyFile();
    }

    private void DeleteLegacyFile()
    {
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm", "-journal" })
        {
            try
            {
                var path = Path.Combine(_directory, LegacyFileName + suffix);
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (IOException)
            {
                // Best effort: the old file is unused.
            }
            catch (UnauthorizedAccessException)
            {
                // Best effort: the old file is unused.
            }
        }
    }
}
