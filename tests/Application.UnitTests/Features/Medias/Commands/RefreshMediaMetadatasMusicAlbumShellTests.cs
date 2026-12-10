using K7.Server.Application.Features.Medias.Commands.RefreshMediaMetadatas;
using K7.Server.Application.Features.Medias.Services;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using K7.Server.Infrastructure.Database.Context.Data;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

/// <summary>
/// File-less tracks of the release next to the tracks that have the files (Future Nostalgia:
/// 13 shells for slots a scan batch saved seconds before the refresh saved).
/// </summary>
[TestFixture]
public class RefreshMediaMetadatasMusicAlbumShellTests
{
    private const string ReleaseGroupId = "rg-future-nostalgia";

    private SqliteConnection _connection = null!;
    private DbContextOptions<ApplicationDbContext> _options = null!;
    private ApplicationDbContext _context = null!;
    private ServiceProvider _serviceProviderRoot = null!;
    private IMetadataProvider<ExternalMusicAlbumMetadata> _albumProvider = null!;
    private RefreshMediaMetadatasCommandHandler _handler = null!;
    private Guid _libraryId;

    private static readonly ExternalMusicAlbumMetadata _release = new()
    {
        Title = "Future Nostalgia",
        Tracks =
        [
            new() { Title = "Future Nostalgia", DiscNumber = 1, TrackNumber = 1, MusicBrainzRecordingId = "rec-1", Isrc = "ISRC1" },
            new() { Title = "Don\u2019t Start Now", DiscNumber = 1, TrackNumber = 2, MusicBrainzRecordingId = "rec-2", Isrc = "ISRC2" },
            new() { Title = "Cool", DiscNumber = 1, TrackNumber = 3, MusicBrainzRecordingId = "rec-3", Isrc = "GBAHT1901297" },
            new() { Title = "Physical", DiscNumber = 1, TrackNumber = 4, MusicBrainzRecordingId = "rec-4", Isrc = "ISRC4" },
            new() { Title = "Levitating", DiscNumber = 1, TrackNumber = 5, MusicBrainzRecordingId = "rec-5", Isrc = "ISRC5" },
            new() { Title = "We\u2019re Good", DiscNumber = 1, TrackNumber = 13, MusicBrainzRecordingId = "rec-13", Isrc = "ISRC13" }
        ]
    };

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new ApplicationDbContext(_options);
        _context.Database.EnsureCreated();

        var groupId = Guid.NewGuid();
        _libraryId = Guid.NewGuid();
        _context.LibraryGroups.Add(new LibraryGroup { Id = groupId, Title = "Music", MediaType = LibraryMediaType.Music });
        _context.Libraries.Add(new Library
        {
            Id = _libraryId,
            LibraryGroupId = groupId,
            Title = "Music",
            MediaType = LibraryMediaType.Music,
            RootPath = "/music",
            MetadataProviderName = "musicbrainz",
            MetadataLanguage = "en",
            MetadataFallbackLanguage = "en"
        });
        _context.SaveChanges();

        _albumProvider = Substitute.For<IMetadataProvider<ExternalMusicAlbumMetadata>>();
        _albumProvider.ProviderName.Returns("musicbrainz");

        var services = new ServiceCollection();
        services.AddKeyedSingleton("musicbrainz", _albumProvider);
        _serviceProviderRoot = services.BuildServiceProvider();

        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<object>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Guid.NewGuid()));

        _handler = new RefreshMediaMetadatasCommandHandler(
            _context,
            _serviceProviderRoot,
            sender,
            [],
            Substitute.For<IMediaMetadataTagSyncService>(),
            new MetadataPictureDeletionService(_context, Substitute.For<ILogger<MetadataPictureDeletionService>>()),
            Substitute.For<ILogger<RefreshMediaMetadatasCommandHandler>>());
    }

    [TearDown]
    public void TearDown()
    {
        _serviceProviderRoot.Dispose();
        _context.Dispose();
        _connection.Dispose();
    }

    [Test]
    public async Task Handle_ShouldNotAddFileLessTracks_WhenAScanBatchSavesTheirSlotsDuringTheProviderCall()
    {
        var album = await SeedAlbumAsync();
        var oldShell = new MusicTrack { Title = "We're Good", AlbumId = album.Id };
        _context.Medias.Add(oldShell);
        await AddTrackWithFileAsync(album.Id, "Physical", 4);
        await _context.SaveChangesAsync();

        // The scan queued the refresh, then saved its tracks while MusicBrainz answered.
        _albumProvider.FetchMetadata(ReleaseGroupId, "en", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                using var scan = new ApplicationDbContext(_options);
                AddTrackWithFile(scan, album.Id, "Future Nostalgia", 1);
                AddTrackWithFile(scan, album.Id, "Don\u2019t Start Now", 2);
                AddTrackWithFile(scan, album.Id, "Cool", 3);
                AddTrackWithFile(scan, album.Id, "We\u2019re Good", 13);
                scan.SaveChanges();
                return Task.FromResult(_release);
            });

        await RefreshAsync(album.Id);

        var tracks = await LoadTracksAsync(album.Id);
        tracks.Should().HaveCount(6, "one track per slot of the release, Levitating as the only file-less one");
        tracks.Where(t => t.IndexedFiles.Count == 0).Should().ContainSingle()
            .Which.TrackNumber.Should().Be(5);
        tracks.Should().NotContain(t => t.Id == oldShell.Id, "the numberless shell is the track 13 file");
        var cool = tracks.Single(t => t.TrackNumber == 3);
        cool.ExternalIds.Should().Contain(e => e.ProviderName == "isrc" && e.Value == "GBAHT1901297");
        cool.ExternalIds.Should().Contain(e => e.ProviderName == "musicbrainz" && e.Value == "rec-3");
    }

    [Test]
    public async Task Handle_ShouldFoldEarlierFileLessTwins_IntoTheTracksWithFiles()
    {
        var album = await SeedAlbumAsync();
        var userId = Guid.NewGuid();
        _context.Users.Add(new User { Id = userId, DisplayName = "listener" });

        var coolWithFile = await AddTrackWithFileAsync(album.Id, "Cool", 3);
        var coolShell = new MusicTrack { Title = "Cool", AlbumId = album.Id, DiscNumber = 1, TrackNumber = 3 };
        coolShell.ExternalIds.Add(new ExternalId { ProviderName = "isrc", Value = "GBAHT1901297" });
        coolShell.ExternalIds.Add(new ExternalId { ProviderName = "musicbrainz", Value = "rec-3" });
        var goodWithFile = await AddTrackWithFileAsync(album.Id, "We\u2019re Good", 13);
        var goodShell = new MusicTrack { Title = "We\u2019re Good", AlbumId = album.Id, DiscNumber = 1, TrackNumber = 13 };
        var numberlessShell = new MusicTrack { Title = "We're Good", AlbumId = album.Id };
        _context.Medias.AddRange(coolShell, goodShell, numberlessShell);
        await _context.SaveChangesAsync();
        _context.UserMediaStates.Add(new UserMediaState { UserId = userId, MediaId = numberlessShell.Id, PlayCount = 7 });
        await _context.SaveChangesAsync();

        _albumProvider.FetchMetadata(ReleaseGroupId, "en", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(_release));

        await RefreshAsync(album.Id);

        var tracks = await LoadTracksAsync(album.Id);
        tracks.Should().NotContain(t => t.Id == coolShell.Id || t.Id == goodShell.Id || t.Id == numberlessShell.Id);
        tracks.Where(t => t.TrackNumber == 3).Should().ContainSingle().Which.Id.Should().Be(coolWithFile.Id);
        tracks.Where(t => t.TrackNumber == 13).Should().ContainSingle().Which.Id.Should().Be(goodWithFile.Id);
        var cool = tracks.Single(t => t.Id == coolWithFile.Id);
        cool.ExternalIds.Where(e => e.ProviderName == "isrc").Should().ContainSingle().Which.Value.Should().Be("GBAHT1901297");
        cool.ExternalIds.Where(e => e.ProviderName == "musicbrainz").Should().ContainSingle().Which.Value.Should().Be("rec-3");
        (await _context.UserMediaStates.AsNoTracking().SingleAsync(s => s.UserId == userId))
            .MediaId.Should().Be(goodWithFile.Id, "the plays of the old shell stay with the song");
    }

    private async Task<MusicAlbum> SeedAlbumAsync()
    {
        var album = new MusicAlbum { Title = "Future Nostalgia" };
        album.ExternalIds.Add(new ExternalId { ProviderName = "musicbrainz", Value = ReleaseGroupId });
        _context.Medias.Add(album);
        await _context.SaveChangesAsync();
        return album;
    }

    private async Task<MusicTrack> AddTrackWithFileAsync(Guid albumId, string title, int trackNumber)
    {
        var track = AddTrackWithFile(_context, albumId, title, trackNumber);
        await _context.SaveChangesAsync();
        return track;
    }

    private MusicTrack AddTrackWithFile(ApplicationDbContext context, Guid albumId, string title, int trackNumber)
    {
        var track = new MusicTrack { Title = title, AlbumId = albumId, DiscNumber = 1, TrackNumber = trackNumber };
        var name = $"{trackNumber:00} - {title}.flac";
        track.IndexedFiles.Add(new IndexedFile
        {
            LibraryId = _libraryId,
            Path = $"/music/Dua Lipa/Future Nostalgia/{name}",
            Name = name,
            Extension = ".flac",
            ParentDirectory = "Future Nostalgia",
            Hash = (uint)trackNumber,
            Size = 1_000
        });
        context.Medias.Add(track);
        return track;
    }

    private Task RefreshAsync(Guid albumId) =>
        _handler.Handle(new RefreshMediaMetadatasCommand
        {
            MediaId = albumId,
            MetadataProviderExternalId = ReleaseGroupId,
            MetadataProviderName = "musicbrainz",
            Language = "en",
            FallbackLanguage = "en"
        }, CancellationToken.None);

    private async Task<List<MusicTrack>> LoadTracksAsync(Guid albumId)
    {
        using var reader = new ApplicationDbContext(_options);
        return await reader.Medias.OfType<MusicTrack>()
            .Include(t => t.IndexedFiles)
            .Include(t => t.ExternalIds)
            .Where(t => t.AlbumId == albumId)
            .ToListAsync();
    }
}
