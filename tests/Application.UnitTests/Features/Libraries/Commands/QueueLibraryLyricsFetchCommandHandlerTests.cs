using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTasksBatch;
using K7.Server.Application.Features.Libraries.Commands.QueueLibraryLyricsFetch;
using K7.Server.Application.Features.Medias.Commands.FetchTrackLyrics;
using K7.Server.Application.UnitTests.Features.Medias;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.Database.Context.Data;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.Libraries.Commands;

[TestFixture]
public class QueueLibraryLyricsFetchCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private ISender _sender = null!;
    private QueueLibraryLyricsFetchCommandHandler _handler = null!;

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
        _sender.Send(Arg.Any<CreateBackgroundTasksBatchCommand>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Unit.Value));

        _handler = new QueueLibraryLyricsFetchCommandHandler(
            _context,
            _sender,
            NullLogger<QueueLibraryLyricsFetchCommandHandler>.Instance);
    }

    [TearDown]
    public async Task TearDown()
    {
        _context.Dispose();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task Handle_ShouldQueueOnlyTracksWithoutLyrics_WhenLibraryIsMusic()
    {
        var libraryId = await LyricsTestData.AddLibraryAsync(_context);
        var otherLibraryId = await LyricsTestData.AddLibraryAsync(_context);
        var missing = await LyricsTestData.AddTrackAsync(_context, libraryId, "Missing");
        await LyricsTestData.AddTrackAsync(_context, libraryId, "Plain", t => t.Lyrics = "plain");
        await LyricsTestData.AddTrackAsync(_context, libraryId, "Synced", t => t.LyricsLrc = "[00:01.00]synced");
        await LyricsTestData.AddTrackAsync(_context, libraryId, "RecentMiss", t => t.LyricsFetchAttemptedAt = DateTimeOffset.UtcNow.AddDays(-1));
        await LyricsTestData.AddTrackAsync(_context, otherLibraryId, "Elsewhere");

        var queued = await _handler.Handle(new QueueLibraryLyricsFetchCommand(libraryId), CancellationToken.None);

        queued.Should().Be(1);
        await _sender.Received(1).Send(
            Arg.Is<CreateBackgroundTasksBatchCommand>(batch =>
                batch.Items.Count == 1
                && batch.Items[0].TargetEntityId == missing.Id
                && batch.Items[0].Request is FetchTrackLyricsCommand
                && batch.Items[0].Lane == BackgroundTaskLane.Metadata
                && batch.Items[0].MetadataProviderName == "lrclib"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldQueueATrackAgain_WhenItsLastMissIsOlderThanTheRetryInterval()
    {
        var libraryId = await LyricsTestData.AddLibraryAsync(_context);
        await LyricsTestData.AddTrackAsync(
            _context,
            libraryId,
            configure: t => t.LyricsFetchAttemptedAt = DateTimeOffset.UtcNow - FetchTrackLyricsCommand.RetryInterval - TimeSpan.FromDays(1));

        var queued = await _handler.Handle(new QueueLibraryLyricsFetchCommand(libraryId), CancellationToken.None);

        queued.Should().Be(1);
    }

    [Test]
    public async Task Handle_ShouldQueueNothing_WhenLibraryHasOnlineLyricsTurnedOff()
    {
        var libraryId = await LyricsTestData.AddLibraryAsync(_context, lyricsDownloadEnabled: false);
        await LyricsTestData.AddTrackAsync(_context, libraryId);

        var queued = await _handler.Handle(new QueueLibraryLyricsFetchCommand(libraryId), CancellationToken.None);

        queued.Should().Be(0);
        await _sender.DidNotReceiveWithAnyArgs()
            .Send(default(CreateBackgroundTasksBatchCommand)!, default);
    }

    [Test]
    public async Task Handle_ShouldQueueNothing_WhenLibraryIsNotMusic()
    {
        var libraryId = await LyricsTestData.AddLibraryAsync(_context, LibraryMediaType.Movie);

        var queued = await _handler.Handle(new QueueLibraryLyricsFetchCommand(libraryId), CancellationToken.None);

        queued.Should().Be(0);
        await _sender.DidNotReceiveWithAnyArgs()
            .Send(default(CreateBackgroundTasksBatchCommand)!, default);
    }
}
