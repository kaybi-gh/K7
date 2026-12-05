using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.Medias.Commands.FetchTrackLyrics;
using K7.Server.Application.Features.Medias.EventHandlers;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Server.Infrastructure.Database.Context.Data;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.UnitTests.Features.Medias.EventHandlers;

[TestFixture]
public class MediaCreatedLyricsFetchEventHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private ISender _sender = null!;
    private MediaCreatedLyricsFetchEventHandler _handler = null!;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new ApplicationDbContext(options);
        await _context.Database.EnsureCreatedAsync();

        _sender = Substitute.For<ISender>();
        _handler = new MediaCreatedLyricsFetchEventHandler(_sender, _context);
    }

    [TearDown]
    public async Task TearDown()
    {
        _context.Dispose();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task Handle_ShouldQueueALookup_WhenLibraryDownloadsLyricsAutomatically()
    {
        var libraryId = await LyricsTestData.AddLibraryAsync(_context, lyricsAutoDownloadEnabled: true);
        var track = await LyricsTestData.AddTrackAsync(_context, libraryId);

        await _handler.Handle(new MediaCreatedEvent(track), CancellationToken.None);

        await _sender.Received(1).Send(
            Arg.Is<CreateBackgroundTaskCommand>(c =>
                c.Request is FetchTrackLyricsCommand
                && c.TargetEntityId == track.Id
                && c.Lane == BackgroundTaskLane.Metadata
                && c.MetadataProviderName == "lrclib"
                && c.TriggeredBy == BackgroundTaskTriggeredBy.System),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldQueueNothing_WhenLibraryDoesNotDownloadLyrics()
    {
        var libraryId = await LyricsTestData.AddLibraryAsync(_context, lyricsAutoDownloadEnabled: false);
        var track = await LyricsTestData.AddTrackAsync(_context, libraryId);

        await _handler.Handle(new MediaCreatedEvent(track), CancellationToken.None);

        await _sender.DidNotReceiveWithAnyArgs().Send(default(CreateBackgroundTaskCommand)!, default);
    }

    [Test]
    public async Task Handle_ShouldQueueNothing_WhenLibraryHasOnlineLyricsTurnedOff()
    {
        var libraryId = await LyricsTestData.AddLibraryAsync(
            _context,
            lyricsAutoDownloadEnabled: true,
            lyricsDownloadEnabled: false);
        var track = await LyricsTestData.AddTrackAsync(_context, libraryId);

        await _handler.Handle(new MediaCreatedEvent(track), CancellationToken.None);

        await _sender.DidNotReceiveWithAnyArgs().Send(default(CreateBackgroundTaskCommand)!, default);
    }

    [Test]
    public async Task Handle_ShouldQueueNothing_WhenTrackAlreadyHasLyrics()
    {
        var libraryId = await LyricsTestData.AddLibraryAsync(_context, lyricsAutoDownloadEnabled: true);
        var track = await LyricsTestData.AddTrackAsync(_context, libraryId, configure: t => t.LyricsLrc = "[00:01.00]synced");

        await _handler.Handle(new MediaCreatedEvent(track), CancellationToken.None);

        await _sender.DidNotReceiveWithAnyArgs().Send(default(CreateBackgroundTaskCommand)!, default);
    }

    [Test]
    public async Task Handle_ShouldQueueNothing_WhenMediaIsNotATrack()
    {
        var album = new MusicAlbum { Title = "Fire Within" };

        await _handler.Handle(new MediaCreatedEvent(album), CancellationToken.None);

        await _sender.DidNotReceiveWithAnyArgs().Send(default(CreateBackgroundTaskCommand)!, default);
    }
}
