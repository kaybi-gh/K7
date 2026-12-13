using K7.Clients.MAUI.Data;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Serialization;
using K7.Server.Domain.Enums;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace K7.Clients.MAUI.Services;

public class OfflineMediaStore : IOfflineMediaStore
{
    private const string Columns = """
        "Id", "IndexedFileId", "MediaId", "MediaType", "Title", "Artist", "AlbumTitle", "CoverLocalPath",
        "MediaLocalPath", "SubtitleLocalPathsJson", "FileSize", "DownloadedAt", "LastPlayedAt",
        "LastPlaybackPosition", "IsCacheItem"
        """;

    private readonly OfflineDatabase _database;

    public OfflineMediaStore(OfflineDatabase database)
    {
        _database = database;
    }

    public async Task<bool> IsAvailableOfflineAsync(Guid indexedFileId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM \"DownloadedMedia\" WHERE \"IndexedFileId\" = $id)";
        SqliteValues.Add(command, "$id", SqliteValues.ToDb(indexedFileId));
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(result, System.Globalization.CultureInfo.InvariantCulture) != 0;
    }

    public async Task<DownloadedMediaItem?> GetByIndexedFileIdAsync(Guid indexedFileId, CancellationToken cancellationToken = default)
    {
        var items = await QueryAsync(
            $"SELECT {Columns} FROM \"DownloadedMedia\" WHERE \"IndexedFileId\" = $id LIMIT 1",
            command => SqliteValues.Add(command, "$id", SqliteValues.ToDb(indexedFileId)),
            cancellationToken);
        return items.Count > 0 ? items[0] : null;
    }

    public async Task<IReadOnlyList<DownloadedMediaItem>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await QueryAsync(
            $"SELECT {Columns} FROM \"DownloadedMedia\" ORDER BY \"DownloadedAt\" DESC",
            static _ => { },
            cancellationToken);
    }

    public async Task<IReadOnlyList<DownloadedMediaItem>> GetByMediaTypeAsync(MediaType mediaType, CancellationToken cancellationToken = default)
    {
        return await QueryAsync(
            $"SELECT {Columns} FROM \"DownloadedMedia\" WHERE \"MediaType\" = $type ORDER BY \"DownloadedAt\" DESC",
            command => SqliteValues.Add(command, "$type", (int)mediaType),
            cancellationToken);
    }

    public async Task<OfflineStorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken = default)
    {
        long usedBytes = 0;
        long cacheBytes = 0;
        var totalItems = 0;
        var cacheItems = 0;

        await using (var connection = await _database.OpenAsync(cancellationToken))
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT \"FileSize\", \"IsCacheItem\" FROM \"DownloadedMedia\"";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var size = reader.GetInt64(0);
                usedBytes += size;
                totalItems++;
                if (reader.GetBoolean(1))
                {
                    cacheBytes += size;
                    cacheItems++;
                }
            }
        }

        var (deviceTotalBytes, deviceAvailableBytes) = DeviceStorageCapacity.GetForAppData();

        return new OfflineStorageInfo
        {
            UsedBytes = usedBytes,
            CacheBytes = cacheBytes,
            TotalItems = totalItems,
            CacheItems = cacheItems,
            DeviceTotalBytes = deviceTotalBytes,
            DeviceAvailableBytes = deviceAvailableBytes
        };
    }

    public async Task AddAsync(DownloadedMediaItem item, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO "DownloadedMedia" ({Columns})
            VALUES ($id, $indexedFileId, $mediaId, $mediaType, $title, $artist, $albumTitle, $coverLocalPath,
                    $mediaLocalPath, $subtitles, $fileSize, $downloadedAt, $lastPlayedAt, 0, $isCacheItem)
            """;
        SqliteValues.Add(command, "$id", SqliteValues.ToDb(item.Id));
        SqliteValues.Add(command, "$indexedFileId", SqliteValues.ToDb(item.IndexedFileId));
        SqliteValues.Add(command, "$mediaId", SqliteValues.ToDb(item.MediaId));
        SqliteValues.Add(command, "$mediaType", (int)item.MediaType);
        SqliteValues.Add(command, "$title", item.Title);
        SqliteValues.Add(command, "$artist", SqliteValues.ToDb(item.Artist));
        SqliteValues.Add(command, "$albumTitle", SqliteValues.ToDb(item.AlbumTitle));
        SqliteValues.Add(command, "$coverLocalPath", SqliteValues.ToDb(item.CoverLocalPath));
        SqliteValues.Add(command, "$mediaLocalPath", item.MediaLocalPath);
        SqliteValues.Add(command, "$subtitles", SqliteValues.ToDb(item.SubtitleTracks is { Length: > 0 }
            ? JsonSerializer.Serialize(item.SubtitleTracks, ClientJsonContext.Default.SubtitleFileTrackDtoArray)
            : null));
        SqliteValues.Add(command, "$fileSize", item.FileSize);
        SqliteValues.Add(command, "$downloadedAt", SqliteValues.ToDb(item.DownloadedAt));
        SqliteValues.Add(command, "$lastPlayedAt", SqliteValues.ToDb(item.LastPlayedAt));
        SqliteValues.Add(command, "$isCacheItem", SqliteValues.ToDb(item.IsCacheItem));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task RemoveAsync(Guid indexedFileId, CancellationToken cancellationToken = default)
    {
        var item = await GetByIndexedFileIdAsync(indexedFileId, cancellationToken);
        if (item is null) return;

        // Delete local files
        TryDeleteFile(item.MediaLocalPath);
        if (item.CoverLocalPath is not null) TryDeleteFile(item.CoverLocalPath);

        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM \"DownloadedMedia\" WHERE \"Id\" = $id";
        SqliteValues.Add(command, "$id", SqliteValues.ToDb(item.Id));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task RemoveAllCacheItemsAsync(CancellationToken cancellationToken = default)
    {
        var cacheItems = await QueryAsync(
            $"SELECT {Columns} FROM \"DownloadedMedia\" WHERE \"IsCacheItem\" = 1",
            static _ => { },
            cancellationToken);

        foreach (var item in cacheItems)
        {
            TryDeleteFile(item.MediaLocalPath);
            if (item.CoverLocalPath is not null) TryDeleteFile(item.CoverLocalPath);
        }

        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM \"DownloadedMedia\" WHERE \"IsCacheItem\" = 1";
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateLastPlaybackPositionAsync(Guid mediaId, double position, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await UpdateLastPlaybackPositionAsync(connection, transaction: null, mediaId, position, DateTimeOffset.UtcNow, cancellationToken);
    }

    public async Task<double> GetLastPlaybackPositionAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT \"LastPlaybackPosition\" FROM \"DownloadedMedia\" WHERE \"MediaId\" = $mediaId LIMIT 1";
        SqliteValues.Add(command, "$mediaId", SqliteValues.ToDb(mediaId));
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is null or DBNull ? 0 : Convert.ToDouble(result, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Same row EF used to update: the first download of <paramref name="mediaId"/>.
    /// </summary>
    internal static async Task UpdateLastPlaybackPositionAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        Guid mediaId,
        double position,
        DateTimeOffset playedAt,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE "DownloadedMedia" SET "LastPlaybackPosition" = $position, "LastPlayedAt" = $playedAt
            WHERE "Id" = (SELECT "Id" FROM "DownloadedMedia" WHERE "MediaId" = $mediaId LIMIT 1)
            """;
        SqliteValues.Add(command, "$position", position);
        SqliteValues.Add(command, "$playedAt", SqliteValues.ToDb(playedAt));
        SqliteValues.Add(command, "$mediaId", SqliteValues.ToDb(mediaId));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<List<DownloadedMediaItem>> QueryAsync(
        string sql,
        Action<SqliteCommand> bind,
        CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        bind(command);

        var items = new List<DownloadedMediaItem>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            items.Add(Read(reader));
        return items;
    }

    private static DownloadedMediaItem Read(SqliteDataReader reader)
    {
        var subtitles = SqliteValues.GetNullableString(reader, 9);
        return new DownloadedMediaItem
        {
            Id = SqliteValues.GetGuid(reader, 0),
            IndexedFileId = SqliteValues.GetGuid(reader, 1),
            MediaId = SqliteValues.GetGuid(reader, 2),
            MediaType = (MediaType)reader.GetInt32(3),
            Title = reader.GetString(4),
            Artist = SqliteValues.GetNullableString(reader, 5),
            AlbumTitle = SqliteValues.GetNullableString(reader, 6),
            CoverLocalPath = SqliteValues.GetNullableString(reader, 7),
            MediaLocalPath = reader.GetString(8),
            SubtitleTracks = subtitles is not null
                ? JsonSerializer.Deserialize(subtitles, ClientJsonContext.Default.SubtitleFileTrackDtoArray)
                : null,
            FileSize = reader.GetInt64(10),
            DownloadedAt = SqliteValues.GetDateTimeOffset(reader, 11),
            LastPlayedAt = SqliteValues.GetNullableDateTimeOffset(reader, 12),
            LastPlaybackPosition = reader.GetDouble(13),
            IsCacheItem = reader.GetBoolean(14)
        };
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Best effort cleanup
        }
    }
}
