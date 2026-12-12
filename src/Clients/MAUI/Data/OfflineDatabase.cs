using Microsoft.Data.Sqlite;

namespace K7.Clients.MAUI.Data;

/// <summary>
/// The offline SQLite file (downloads and pending playback events), opened with
/// Microsoft.Data.Sqlite. The schema is the one EF Core created before, so an existing
/// k7-offline.db is read as is. The schema is created off the UI thread on first use, or
/// earlier through <see cref="EnsureStarted"/>.
/// </summary>
public sealed class OfflineDatabase
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS "DownloadedMedia" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_DownloadedMedia" PRIMARY KEY,
            "IndexedFileId" TEXT NOT NULL,
            "MediaId" TEXT NOT NULL,
            "MediaType" INTEGER NOT NULL,
            "Title" TEXT NOT NULL,
            "Artist" TEXT NULL,
            "AlbumTitle" TEXT NULL,
            "CoverLocalPath" TEXT NULL,
            "MediaLocalPath" TEXT NOT NULL,
            "SubtitleLocalPathsJson" TEXT NULL,
            "FileSize" INTEGER NOT NULL,
            "DownloadedAt" TEXT NOT NULL,
            "LastPlayedAt" TEXT NULL,
            "LastPlaybackPosition" REAL NOT NULL DEFAULT 0,
            "IsCacheItem" INTEGER NOT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_DownloadedMedia_IndexedFileId" ON "DownloadedMedia" ("IndexedFileId");
        CREATE INDEX IF NOT EXISTS "IX_DownloadedMedia_MediaType" ON "DownloadedMedia" ("MediaType");
        CREATE TABLE IF NOT EXISTS "PendingPlaybackEvents" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_PendingPlaybackEvents" PRIMARY KEY,
            "MediaId" TEXT NOT NULL,
            "IndexedFileId" TEXT NOT NULL,
            "EventType" INTEGER NOT NULL,
            "Position" REAL NOT NULL,
            "Duration" REAL NOT NULL,
            "RatingValue" INTEGER NULL,
            "SharedProfileId" TEXT NULL,
            "IdentityUserId" TEXT NOT NULL DEFAULT '',
            "Timestamp" TEXT NOT NULL,
            "IsSynced" INTEGER NOT NULL
        );
        CREATE INDEX IF NOT EXISTS "IX_PendingPlaybackEvents_IsSynced" ON "PendingPlaybackEvents" ("IsSynced");
        CREATE INDEX IF NOT EXISTS "IX_PendingPlaybackEvents_Timestamp" ON "PendingPlaybackEvents" ("Timestamp");
        """;

    // Columns added after the first release. ALTER TABLE fails when the column exists.
    private static readonly string[] _columnUpgrades =
    [
        "ALTER TABLE \"DownloadedMedia\" ADD COLUMN \"LastPlaybackPosition\" REAL NOT NULL DEFAULT 0",
        "ALTER TABLE \"PendingPlaybackEvents\" ADD COLUMN \"SharedProfileId\" TEXT NULL",
        "ALTER TABLE \"PendingPlaybackEvents\" ADD COLUMN \"IdentityUserId\" TEXT NOT NULL DEFAULT ''",
    ];

    private readonly Lock _gate = new();
    private readonly string _connectionString;
    private Task? _ready;

    public OfflineDatabase(string databasePath)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
    }

    /// <summary>Starts the schema creation on a worker thread. Safe to call more than once.</summary>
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
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        Execute(connection, Schema);

        foreach (var upgrade in _columnUpgrades)
        {
            try
            {
                Execute(connection, upgrade);
            }
            catch (SqliteException)
            {
                // Column already exists.
            }
        }

        // Created after the IdentityUserId upgrade so an old file has the column first.
        Execute(connection,
            "CREATE INDEX IF NOT EXISTS \"IX_PendingPlaybackEvents_IdentityUserId_IsSynced\" ON \"PendingPlaybackEvents\" (\"IdentityUserId\", \"IsSynced\")");

        // Pre-attribution rows cannot be sent safely to any later signed-in user.
        Execute(connection,
            "DELETE FROM \"PendingPlaybackEvents\" WHERE \"IsSynced\" = 0 AND (\"IdentityUserId\" IS NULL OR \"IdentityUserId\" = '')");
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
