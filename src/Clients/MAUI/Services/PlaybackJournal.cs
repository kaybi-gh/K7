using K7.Clients.MAUI.Data;
using K7.Clients.Shared.Interfaces;
using Microsoft.Data.Sqlite;

namespace K7.Clients.MAUI.Services;

public class PlaybackJournal : IPlaybackJournal
{
    private readonly OfflineDatabase _database;
    private DateTimeOffset _lastRecordedAt = DateTimeOffset.MinValue;
    private static readonly TimeSpan ThrottleInterval = TimeSpan.FromSeconds(10);

    public PlaybackJournal(OfflineDatabase database)
    {
        _database = database;
    }

    public async Task RecordProgressAsync(
        Guid mediaId,
        Guid indexedFileId,
        double position,
        double duration,
        string identityUserId,
        Guid? sharedProfileId = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        if (now - _lastRecordedAt < ThrottleInterval)
            return;
        _lastRecordedAt = now;

        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var transaction = connection.BeginTransaction();

        await OfflineMediaStore.UpdateLastPlaybackPositionAsync(
            connection, transaction, mediaId, position, now, cancellationToken);

        if (!string.IsNullOrEmpty(identityUserId))
        {
            await InsertAsync(connection, transaction, CreateEvent(
                mediaId,
                indexedFileId,
                PlaybackEventType.Progress,
                position,
                duration,
                identityUserId,
                sharedProfileId,
                ratingValue: null,
                now), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public Task RecordCompletedAsync(
        Guid mediaId,
        Guid indexedFileId,
        double duration,
        string identityUserId,
        Guid? sharedProfileId = null,
        CancellationToken cancellationToken = default) =>
        AddEventAsync(
            mediaId,
            indexedFileId,
            PlaybackEventType.Completed,
            duration,
            duration,
            identityUserId,
            sharedProfileId,
            cancellationToken: cancellationToken);

    public Task RecordSkippedAsync(
        Guid mediaId,
        Guid indexedFileId,
        double position,
        double duration,
        string identityUserId,
        Guid? sharedProfileId = null,
        CancellationToken cancellationToken = default) =>
        AddEventAsync(
            mediaId,
            indexedFileId,
            PlaybackEventType.Skipped,
            position,
            duration,
            identityUserId,
            sharedProfileId,
            cancellationToken: cancellationToken);

    public Task RecordRatingAsync(
        Guid mediaId,
        int value,
        string identityUserId,
        CancellationToken cancellationToken = default) =>
        AddEventAsync(
            mediaId,
            Guid.Empty,
            PlaybackEventType.Rated,
            0,
            0,
            identityUserId,
            sharedProfileId: null,
            ratingValue: value,
            cancellationToken: cancellationToken);

    public async Task<IReadOnlyList<PendingPlaybackEvent>> GetPendingEventsAsync(
        string identityUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(identityUserId))
            return [];

        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT "Id", "MediaId", "IndexedFileId", "EventType", "Position", "Duration", "Timestamp",
                   "IdentityUserId", "RatingValue", "SharedProfileId", "IsSynced"
            FROM "PendingPlaybackEvents"
            WHERE "IsSynced" = 0 AND "IdentityUserId" = $userId
            ORDER BY "Timestamp"
            """;
        SqliteValues.Add(command, "$userId", identityUserId);

        var events = new List<PendingPlaybackEvent>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            events.Add(new PendingPlaybackEvent
            {
                Id = SqliteValues.GetGuid(reader, 0),
                MediaId = SqliteValues.GetGuid(reader, 1),
                IndexedFileId = SqliteValues.GetGuid(reader, 2),
                EventType = (PlaybackEventType)reader.GetInt32(3),
                Position = reader.GetDouble(4),
                Duration = reader.GetDouble(5),
                Timestamp = SqliteValues.GetDateTimeOffset(reader, 6),
                IdentityUserId = reader.GetString(7),
                RatingValue = SqliteValues.GetNullableInt32(reader, 8),
                SharedProfileId = SqliteValues.GetNullableGuid(reader, 9),
                IsSynced = reader.GetBoolean(10)
            });
        }

        return events;
    }

    public async Task MarkSyncedAsync(IEnumerable<Guid> eventIds, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var transaction = connection.BeginTransaction();

        await using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = "UPDATE \"PendingPlaybackEvents\" SET \"IsSynced\" = 1 WHERE \"Id\" = $id";
            var id = update.Parameters.Add("$id", SqliteType.Text);
            foreach (var eventId in eventIds.Distinct())
            {
                id.Value = SqliteValues.ToDb(eventId);
                await update.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await using (var prune = connection.CreateCommand())
        {
            prune.Transaction = transaction;
            prune.CommandText = "DELETE FROM \"PendingPlaybackEvents\" WHERE \"IsSynced\" = 1 AND \"Timestamp\" < $cutoff";
            SqliteValues.Add(prune, "$cutoff", SqliteValues.ToDb(DateTimeOffset.UtcNow.AddHours(-24)));
            await prune.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task AddEventAsync(
        Guid mediaId,
        Guid indexedFileId,
        PlaybackEventType eventType,
        double position,
        double duration,
        string identityUserId,
        Guid? sharedProfileId,
        int? ratingValue = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(identityUserId))
            return;

        await using var connection = await _database.OpenAsync(cancellationToken);
        await InsertAsync(connection, transaction: null, CreateEvent(
            mediaId,
            indexedFileId,
            eventType,
            position,
            duration,
            identityUserId,
            sharedProfileId,
            ratingValue,
            DateTimeOffset.UtcNow), cancellationToken);
    }

    private static PendingPlaybackEvent CreateEvent(
        Guid mediaId,
        Guid indexedFileId,
        PlaybackEventType eventType,
        double position,
        double duration,
        string identityUserId,
        Guid? sharedProfileId,
        int? ratingValue,
        DateTimeOffset timestamp) =>
        new()
        {
            Id = Guid.NewGuid(),
            MediaId = mediaId,
            IndexedFileId = indexedFileId,
            EventType = eventType,
            Position = position,
            Duration = duration,
            RatingValue = ratingValue,
            SharedProfileId = sharedProfileId,
            IdentityUserId = identityUserId,
            Timestamp = timestamp,
            IsSynced = false
        };

    private static async Task InsertAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        PendingPlaybackEvent playbackEvent,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO "PendingPlaybackEvents"
                ("Id", "MediaId", "IndexedFileId", "EventType", "Position", "Duration", "RatingValue",
                 "SharedProfileId", "IdentityUserId", "Timestamp", "IsSynced")
            VALUES ($id, $mediaId, $indexedFileId, $eventType, $position, $duration, $ratingValue,
                    $sharedProfileId, $identityUserId, $timestamp, $isSynced)
            """;
        SqliteValues.Add(command, "$id", SqliteValues.ToDb(playbackEvent.Id));
        SqliteValues.Add(command, "$mediaId", SqliteValues.ToDb(playbackEvent.MediaId));
        SqliteValues.Add(command, "$indexedFileId", SqliteValues.ToDb(playbackEvent.IndexedFileId));
        SqliteValues.Add(command, "$eventType", (int)playbackEvent.EventType);
        SqliteValues.Add(command, "$position", playbackEvent.Position);
        SqliteValues.Add(command, "$duration", playbackEvent.Duration);
        SqliteValues.Add(command, "$ratingValue", SqliteValues.ToDb(playbackEvent.RatingValue));
        SqliteValues.Add(command, "$sharedProfileId", SqliteValues.ToDb(playbackEvent.SharedProfileId));
        SqliteValues.Add(command, "$identityUserId", playbackEvent.IdentityUserId);
        SqliteValues.Add(command, "$timestamp", SqliteValues.ToDb(playbackEvent.Timestamp));
        SqliteValues.Add(command, "$isSynced", SqliteValues.ToDb(playbackEvent.IsSynced));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
