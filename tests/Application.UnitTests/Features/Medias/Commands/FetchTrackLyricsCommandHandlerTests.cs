using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Medias.Commands.FetchTrackLyrics;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using K7.Server.Infrastructure.Database.Context.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute.ExceptionExtensions;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

[TestFixture]
public class FetchTrackLyricsCommandHandlerTests
{
    private SqliteConnection _connection = null!;
    private ApplicationDbContext _context = null!;
    private ILyricsProvider _lyricsProvider = null!;
    private IMediaAccessGuard _accessGuard = null!;
    private FetchTrackLyricsCommandHandler _handler = null!;
    private Guid _libraryId;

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

        _lyricsProvider = Substitute.For<ILyricsProvider>();
        _accessGuard = Substitute.For<IMediaAccessGuard>();

        _handler = new FetchTrackLyricsCommandHandler(
            _context,
            _lyricsProvider,
            _accessGuard,
            Substitute.For<IMediaQueryCacheInvalidator>(),
            NullLogger<FetchTrackLyricsCommandHandler>.Instance);

        _libraryId = await LyricsTestData.AddLibraryAsync(_context);
    }

    [TearDown]
    public async Task TearDown()
    {
        _context.Dispose();
        await _connection.DisposeAsync();
    }

    [Test]
    public async Task Handle_ShouldStoreLyrics_WhenProviderFindsThem()
    {
        var track = await LyricsTestData.AddTrackAsync(_context, _libraryId);
        _lyricsProvider.FindAsync(Arg.Any<LyricsSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalLyrics { PlainLyrics = "plain", SyncedLyrics = "[00:01.00]synced" });

        var result = await _handler.Handle(new FetchTrackLyricsCommand { MediaId = track.Id }, CancellationToken.None);

        result.Lyrics.Should().Be("plain");
        result.LyricsLrc.Should().Be("[00:01.00]synced");

        var stored = await _context.Medias.OfType<MusicTrack>().AsNoTracking().SingleAsync(t => t.Id == track.Id);
        stored.Lyrics.Should().Be("plain");
        stored.LyricsLrc.Should().Be("[00:01.00]synced");
        stored.LyricsFetchAttemptedAt.Should().NotBeNull();

        await _lyricsProvider.Received(1).FindAsync(
            Arg.Is<LyricsSearchQuery>(q =>
                q.TrackName == "Wings"
                && q.ArtistName == "Birdy"
                && q.AlbumName == "Fire Within"
                && q.Duration == TimeSpan.FromSeconds(221)),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldNotCallProvider_WhenTrackAlreadyHasLyrics()
    {
        var track = await LyricsTestData.AddTrackAsync(_context, _libraryId, configure: t => t.Lyrics = "from tags");

        var result = await _handler.Handle(new FetchTrackLyricsCommand { MediaId = track.Id }, CancellationToken.None);

        result.Lyrics.Should().Be("from tags");
        await _lyricsProvider.DidNotReceiveWithAnyArgs().FindAsync(default!, default);
    }

    [Test]
    public async Task Handle_ShouldNotCallProvider_WhenLibraryHasOnlineLyricsTurnedOff()
    {
        var libraryId = await LyricsTestData.AddLibraryAsync(_context, lyricsDownloadEnabled: false);
        var track = await LyricsTestData.AddTrackAsync(_context, libraryId);

        var result = await _handler.Handle(new FetchTrackLyricsCommand { MediaId = track.Id }, CancellationToken.None);

        result.Lyrics.Should().BeNull();
        await _lyricsProvider.DidNotReceiveWithAnyArgs().FindAsync(default!, default);
        var stored = await _context.Medias.OfType<MusicTrack>().AsNoTracking().SingleAsync(t => t.Id == track.Id);
        stored.LyricsFetchAttemptedAt.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldRecordTheMiss_WhenProviderFindsNothing()
    {
        var track = await LyricsTestData.AddTrackAsync(_context, _libraryId);
        _lyricsProvider.FindAsync(Arg.Any<LyricsSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns((ExternalLyrics?)null);

        var result = await _handler.Handle(new FetchTrackLyricsCommand { MediaId = track.Id }, CancellationToken.None);

        result.Lyrics.Should().BeNull();
        result.LyricsLrc.Should().BeNull();
        var stored = await _context.Medias.OfType<MusicTrack>().AsNoTracking().SingleAsync(t => t.Id == track.Id);
        stored.LyricsFetchAttemptedAt.Should().NotBeNull();
    }

    [Test]
    public async Task Handle_ShouldNotCallProvider_WhenARecentLookupFoundNothing()
    {
        var track = await LyricsTestData.AddTrackAsync(
            _context,
            _libraryId,
            configure: t => t.LyricsFetchAttemptedAt = DateTimeOffset.UtcNow.AddDays(-1));

        await _handler.Handle(new FetchTrackLyricsCommand { MediaId = track.Id }, CancellationToken.None);

        await _lyricsProvider.DidNotReceiveWithAnyArgs().FindAsync(default!, default);
    }

    [Test]
    public async Task Handle_ShouldCallProviderAgain_WhenTheLastMissIsOlderThanTheRetryInterval()
    {
        var track = await LyricsTestData.AddTrackAsync(
            _context,
            _libraryId,
            configure: t => t.LyricsFetchAttemptedAt = DateTimeOffset.UtcNow - FetchTrackLyricsCommand.RetryInterval - TimeSpan.FromDays(1));

        await _handler.Handle(new FetchTrackLyricsCommand { MediaId = track.Id }, CancellationToken.None);

        await _lyricsProvider.ReceivedWithAnyArgs(1).FindAsync(default!, default);
    }

    [Test]
    public async Task Handle_ShouldNotRecordAMiss_WhenProviderIsUnreachable()
    {
        var track = await LyricsTestData.AddTrackAsync(_context, _libraryId);
        _lyricsProvider.FindAsync(Arg.Any<LyricsSearchQuery>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("down"));

        var result = await _handler.Handle(new FetchTrackLyricsCommand { MediaId = track.Id }, CancellationToken.None);

        result.Lyrics.Should().BeNull();
        var stored = await _context.Medias.OfType<MusicTrack>().AsNoTracking().SingleAsync(t => t.Id == track.Id);
        stored.LyricsFetchAttemptedAt.Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldLeaveALockedFieldEmpty_WhenProviderFindsLyrics()
    {
        var track = await LyricsTestData.AddTrackAsync(
            _context,
            _libraryId,
            configure: t => t.LockField(nameof(MusicTrack.Lyrics)));
        _lyricsProvider.FindAsync(Arg.Any<LyricsSearchQuery>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalLyrics { PlainLyrics = "plain", SyncedLyrics = "[00:01.00]synced" });

        var result = await _handler.Handle(new FetchTrackLyricsCommand { MediaId = track.Id }, CancellationToken.None);

        result.Lyrics.Should().BeNull();
        result.LyricsLrc.Should().Be("[00:01.00]synced");
    }

    [Test]
    public async Task Handle_ShouldCheckUserAccess_WhenAUserAsksForTheLyrics()
    {
        var track = await LyricsTestData.AddTrackAsync(_context, _libraryId, configure: t => t.Lyrics = "from tags");

        await _handler.Handle(
            new FetchTrackLyricsCommand { MediaId = track.Id, EnforceUserAccess = true },
            CancellationToken.None);

        await _accessGuard.Received(1).EnsureAccessAsync(track.Id, Arg.Any<CancellationToken>());
    }
}
