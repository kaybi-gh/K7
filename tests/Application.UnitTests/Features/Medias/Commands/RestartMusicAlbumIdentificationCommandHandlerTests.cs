using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTasksBatch;
using K7.Server.Application.Features.Diagnostics.Services;
using K7.Server.Application.Features.Medias.Commands.CreateMedia;
using K7.Server.Application.Features.Medias.Commands.RestartMusicAlbumIdentification;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Models;
using K7.Server.Infrastructure.Database.Context.Data;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NotFoundException = Ardalis.GuardClauses.NotFoundException;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

[TestFixture]
public class RestartMusicAlbumIdentificationCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private ISender _sender = null!;
    private IMediaLibraryAvailabilityService _availability = null!;
    private IMediaQueryCacheInvalidator _cacheInvalidator = null!;
    private RestartMusicAlbumIdentificationCommandHandler _handler = null!;
    private CreateBackgroundTasksBatchCommand? _queued;
    private Guid _libraryId;

    [SetUp]
    public void SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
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

        _queued = null;
        _sender = Substitute.For<ISender>();
        _sender.Send(Arg.Do<CreateBackgroundTasksBatchCommand>(c => _queued = c), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Unit.Value));
        _availability = Substitute.For<IMediaLibraryAvailabilityService>();
        _cacheInvalidator = Substitute.For<IMediaQueryCacheInvalidator>();

        _handler = new RestartMusicAlbumIdentificationCommandHandler(
            _context,
            _sender,
            new OrphanIndexedFileFixBuilder(_context),
            _availability,
            _cacheInvalidator,
            Substitute.For<ILogger<RestartMusicAlbumIdentificationCommandHandler>>());
    }

    [TearDown]
    public void TearDown()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [TestCase(MusicIdentificationSource.Local)]
    [TestCase(MusicIdentificationSource.Manual)]
    public async Task Handle_ShouldUnsettleAlbum_WhenAdministratorHadDecided(MusicIdentificationSource source)
    {
        var (album, _) = await AddSettledAlbumAsync(source);

        await _handler.Handle(new RestartMusicAlbumIdentificationCommand(album.Id), CancellationToken.None);

        _context.ChangeTracker.Clear();
        var saved = await _context.Medias.OfType<MusicAlbum>().SingleAsync(a => a.Id == album.Id);
        saved.HasSettledIdentification.Should().BeFalse();
        saved.IdentificationSource.Should().Be(MusicIdentificationSource.None);
        saved.IdentificationConfidence.Should().Be(MusicIdentificationConfidence.None);
        saved.IdentificationReviewReason.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldDetachFilesAndQueueCreateMediaWithFormerTracks_WhenAlbumHasFiles()
    {
        var (album, formerMap) = await AddSettledAlbumAsync(MusicIdentificationSource.Local);

        var queued = await _handler.Handle(new RestartMusicAlbumIdentificationCommand(album.Id), CancellationToken.None);

        queued.Should().BeGreaterThan(0);
        _context.ChangeTracker.Clear();
        (await _context.IndexedFiles.Where(f => formerMap.Keys.Contains(f.Id)).ToListAsync())
            .Should().OnlyContain(f => f.MediaId == null);
        _queued.Should().NotBeNull();
        var createMedia = _queued!.Items.Select(i => i.Request).OfType<CreateMediaCommand>().ToList();
        createMedia.SelectMany(c => c.IndexedFileIds).Should().BeEquivalentTo(formerMap.Keys);
        createMedia.SelectMany(c => c.FormerMediaIdsByIndexedFileId!).Should().BeEquivalentTo(formerMap);
        await _availability.Received(1).RebuildForLibraryAsync(_libraryId, Arg.Any<CancellationToken>());
        _cacheInvalidator.Received(1).InvalidateAll();
    }

    [Test]
    public async Task Handle_ShouldLeaveOtherAlbumsAlone_WhenLibraryHoldsSeveralAlbums()
    {
        var (album, _) = await AddSettledAlbumAsync(MusicIdentificationSource.Local);
        var (other, otherMap) = await AddSettledAlbumAsync(MusicIdentificationSource.Local, "Beautiful Lies");

        await _handler.Handle(new RestartMusicAlbumIdentificationCommand(album.Id), CancellationToken.None);

        _context.ChangeTracker.Clear();
        (await _context.Medias.OfType<MusicAlbum>().SingleAsync(a => a.Id == other.Id))
            .IdentificationSource.Should().Be(MusicIdentificationSource.Local);
        (await _context.IndexedFiles.Where(f => otherMap.Keys.Contains(f.Id)).ToListAsync())
            .Should().OnlyContain(f => f.MediaId != null);
    }

    [Test]
    public async Task Handle_ShouldChangeNothing_WhenAlbumHasNoLocalFile()
    {
        var album = new MusicAlbum { Title = "Remote Only", IdentificationSource = MusicIdentificationSource.Manual };
        _context.Medias.Add(album);
        await _context.SaveChangesAsync();

        var queued = await _handler.Handle(new RestartMusicAlbumIdentificationCommand(album.Id), CancellationToken.None);

        queued.Should().Be(0);
        _context.ChangeTracker.Clear();
        (await _context.Medias.OfType<MusicAlbum>().SingleAsync(a => a.Id == album.Id))
            .IdentificationSource.Should().Be(MusicIdentificationSource.Manual);
        await _sender.DidNotReceive().Send(Arg.Any<CreateBackgroundTasksBatchCommand>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldThrowNotFound_WhenAlbumDoesNotExist()
    {
        var act = () => _handler.Handle(new RestartMusicAlbumIdentificationCommand(Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private async Task<(MusicAlbum Album, Dictionary<Guid, Guid> FormerMap)> AddSettledAlbumAsync(
        MusicIdentificationSource source,
        string title = "Fire Within")
    {
        var artist = new MusicArtist { Title = "Birdy", SortTitle = "Birdy" };
        var album = new MusicAlbum
        {
            Title = title,
            Artist = artist,
            IdentificationSource = source,
            IdentificationConfidence = source is MusicIdentificationSource.Manual
                ? MusicIdentificationConfidence.High
                : MusicIdentificationConfidence.None
        };
        _context.Medias.AddRange(artist, album);

        var formerMap = new Dictionary<Guid, Guid>();
        string[] trackTitles = ["Wings", "Heart of Gold"];
        for (var i = 0; i < trackTitles.Length; i++)
        {
            var track = new MusicTrack
            {
                Title = trackTitles[i],
                SortTitle = trackTitles[i],
                Album = album,
                Artist = artist,
                TrackNumber = i + 1
            };
            _context.Medias.Add(track);
            var file = new IndexedFile
            {
                Id = Guid.NewGuid(),
                LibraryId = _libraryId,
                Path = $"/music/Birdy/{title}/{i + 1:00} - {trackTitles[i]}.flac",
                ParentDirectory = title,
                Name = $"{i + 1:00} - {trackTitles[i]}.flac",
                Extension = ".flac",
                Hash = (uint)(i + 1),
                Size = 1,
                Media = track,
                Identification = new MediaIdentification(trackTitles[i]) { AlbumName = title, ArtistName = "Birdy" }
            };
            _context.IndexedFiles.Add(file);
            formerMap[file.Id] = track.Id;
        }

        await _context.SaveChangesAsync();
        return (album, formerMap);
    }
}
