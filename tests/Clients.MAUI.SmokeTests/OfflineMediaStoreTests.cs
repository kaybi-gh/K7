using K7.Clients.MAUI.Data;
using K7.Clients.MAUI.Services;
using K7.Clients.Shared.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Metadatas.Files.Tracks;
using Microsoft.Data.Sqlite;

namespace K7.Clients.MAUI.SmokeTests;

[TestFixture]
public class OfflineMediaStoreTests
{
    private string _directory = "";
    private OfflineDatabase _database = null!;
    private OfflineMediaStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), "k7-offline-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _database = new OfflineDatabase(Path.Combine(_directory, "k7-offline.db"));
        _store = new OfflineMediaStore(_database);
    }

    [TearDown]
    public void TearDown()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Test]
    public async Task AddAsync_ShouldRoundTripItem_WhenReadByIndexedFileId()
    {
        var item = NewItem(isCacheItem: false);

        await _store.AddAsync(item);
        var found = await _store.GetByIndexedFileIdAsync(item.IndexedFileId);

        found.Should().NotBeNull();
        found!.Title.Should().Be(item.Title);
        found.MediaType.Should().Be(item.MediaType);
        found.DownloadedAt.Should().Be(item.DownloadedAt);
        found.SubtitleTracks.Should().ContainSingle().Which.Language.Should().Be("fr");
        (await _store.IsAvailableOfflineAsync(item.IndexedFileId)).Should().BeTrue();
    }

    [Test]
    public async Task RemoveAllCacheItemsAsync_ShouldKeepDownloads_WhenCacheItemsExist()
    {
        var download = NewItem(isCacheItem: false);
        var cached = NewItem(isCacheItem: true);
        await _store.AddAsync(download);
        await _store.AddAsync(cached);

        await _store.RemoveAllCacheItemsAsync();

        var all = await _store.GetAllAsync();
        all.Should().ContainSingle().Which.Id.Should().Be(download.Id);
    }

    [Test]
    public async Task UpdateLastPlaybackPositionAsync_ShouldStorePosition_WhenMediaIsDownloaded()
    {
        var item = NewItem(isCacheItem: false);
        await _store.AddAsync(item);

        await _store.UpdateLastPlaybackPositionAsync(item.MediaId, 42.5);

        (await _store.GetLastPlaybackPositionAsync(item.MediaId)).Should().Be(42.5);
    }

    [Test]
    public async Task MarkSyncedAsync_ShouldHidePendingEvents_WhenSynced()
    {
        var journal = new PlaybackJournal(_database);
        var mediaId = Guid.NewGuid();
        await journal.RecordCompletedAsync(mediaId, Guid.NewGuid(), 100, "user-1");
        await journal.RecordRatingAsync(mediaId, 4, "user-1");

        var pending = await journal.GetPendingEventsAsync("user-1");
        pending.Should().HaveCount(2);
        pending.Select(e => e.EventType).Should().BeEquivalentTo(new[] { PlaybackEventType.Completed, PlaybackEventType.Rated });
        (await journal.GetPendingEventsAsync("user-2")).Should().BeEmpty();

        await journal.MarkSyncedAsync(pending.Select(e => e.Id));

        (await journal.GetPendingEventsAsync("user-1")).Should().BeEmpty();
    }

    private static DownloadedMediaItem NewItem(bool isCacheItem) => new()
    {
        Id = Guid.NewGuid(),
        IndexedFileId = Guid.NewGuid(),
        MediaId = Guid.NewGuid(),
        MediaType = MediaType.Movie,
        Title = "Title " + Guid.NewGuid().ToString("N")[..6],
        MediaLocalPath = "C:/media/file.mkv",
        SubtitleTracks = [new SubtitleFileTrackDto { Language = "fr", Codec = "srt", IsTextBased = true }],
        FileSize = 1234,
        DownloadedAt = new DateTimeOffset(2026, 12, 1, 10, 30, 0, TimeSpan.Zero),
        IsCacheItem = isCacheItem
    };
}
