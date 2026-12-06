using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.LinkPreview.Queries.GetLinkPreview;
using K7.Server.Application.Features.MediaShares.Services;
using K7.Server.Application.UnitTests.Features.MediaShares;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using Microsoft.EntityFrameworkCore;
using LinkPreviewResult = K7.Server.Application.Features.LinkPreview.Queries.GetLinkPreview.LinkPreview;

namespace K7.Server.Application.UnitTests.Features.LinkPreview;

[TestFixture]
public class GetShareLinkPreviewTests
{
    private MediaShareTestDatabase _database = null!;
    private IMediaShareManager _shareManager = null!;
    private IServerSettingsService _serverSettings = null!;
    private GetLinkPreviewQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _database = new MediaShareTestDatabase();
        _shareManager = Substitute.For<IMediaShareManager>();
        _shareManager.IsEnabledAsync(Arg.Any<CancellationToken>()).Returns(true);
        _shareManager.CanUserShareAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        _serverSettings = Substitute.For<IServerSettingsService>();
        _handler = new GetLinkPreviewQueryHandler(
            _database.Context,
            _shareManager,
            _serverSettings,
            Substitute.For<K7.Server.Application.Features.Retrospectives.Services.IRetrospectivePolicy>(),
            TimeProvider.System);
    }

    [TearDown]
    public void TearDown() => _database.Dispose();

    private Task<LinkPreviewResult?> PreviewAsync(string path) =>
        _handler.Handle(new GetLinkPreviewQuery(path), CancellationToken.None);

    private void UseFlags(ServerFeatureFlagsDto flags) =>
        _serverSettings.GetAsync(ApplicationSettingKeys.FeatureFlags, Arg.Any<CancellationToken>())
            .Returns(flags);

    /// <summary>Gives the shared movie an overview and a poster, and returns the poster id.</summary>
    private async Task<Guid> DescribeMovieAsync()
    {
        var posterId = Guid.NewGuid();
        var movie = await _database.Context.Medias.OfType<Movie>().SingleAsync(m => m.Id == _database.MovieId);
        movie.Overview = "An overview.";
        var poster = new MetadataPicture
        {
            Id = posterId,
            Type = MetadataPictureType.Poster,
            LocalPath = "/tmp/movie.jpg"
        };
        movie.Pictures.Add(poster);
        // Its key is already set: without this, the context takes it for an existing row.
        _database.Context.Entry(poster).State = EntityState.Added;
        await _database.Context.SaveChangesAsync();
        return posterId;
    }

    [Test]
    public async Task Handle_ShouldShowTitleOverviewAndArtwork_WhenNothingIsWithheld()
    {
        var posterId = await DescribeMovieAsync();
        var share = _database.AddShare(_database.MovieId, "token");

        var result = await PreviewAsync($"/share/{share.Id}");

        result.Should().Be(new LinkPreviewResult("Movie", "An overview.", posterId));
    }

    [Test]
    public async Task Handle_ShouldReturnNull_WhenSharePreviewsAreOff()
    {
        var share = _database.AddShare(_database.MovieId, "token");
        UseFlags(new ServerFeatureFlagsDto { ShareLinkPreviewsEnabled = false });

        (await PreviewAsync($"/share/{share.Id}")).Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldNameOnlyTheType_WhenTheTitleIsWithheld()
    {
        var posterId = await DescribeMovieAsync();
        var share = _database.AddShare(_database.MovieId, "token");
        UseFlags(new ServerFeatureFlagsDto { LinkPreviewShowsTitle = false });

        var result = await PreviewAsync($"/share/{share.Id}");

        result.Should().Be(new LinkPreviewResult(string.Empty, "An overview.", posterId, MediaType.Movie));
    }

    [Test]
    public async Task Handle_ShouldLeaveOutTheOverview_WhenTheDescriptionIsWithheld()
    {
        var posterId = await DescribeMovieAsync();
        var share = _database.AddShare(_database.MovieId, "token");
        UseFlags(new ServerFeatureFlagsDto { LinkPreviewShowsDescription = false });

        var result = await PreviewAsync($"/share/{share.Id}");

        result.Should().Be(new LinkPreviewResult("Movie", null, posterId));
    }

    [Test]
    public async Task Handle_ShouldLeaveOutTheArtwork_WhenTheArtworkIsWithheld()
    {
        await DescribeMovieAsync();
        var share = _database.AddShare(_database.MovieId, "token");
        UseFlags(new ServerFeatureFlagsDto { LinkPreviewShowsArtwork = false });

        var result = await PreviewAsync($"/share/{share.Id}");

        result.Should().Be(new LinkPreviewResult("Movie", "An overview.", null));
    }

    [Test]
    public async Task Handle_ShouldGiveOnlyTheType_WhenEverythingIsWithheld()
    {
        var share = _database.AddShare(_database.TrackId, "token");
        UseFlags(new ServerFeatureFlagsDto
        {
            LinkPreviewShowsTitle = false,
            LinkPreviewShowsDescription = false,
            LinkPreviewShowsArtwork = false
        });

        var result = await PreviewAsync($"/share/{share.Id}");

        result.Should().Be(new LinkPreviewResult(string.Empty, null, null, MediaType.MusicTrack));
    }

    [Test]
    public async Task Handle_ShouldDescribeTheRootMedia_WhenPathIsAShareLink()
    {
        var share = _database.AddShare(_database.MovieId, "token");

        var result = await PreviewAsync($"/share/{share.Id}");

        result.Should().NotBeNull();
        result!.Title.Should().Be("Movie");
    }

    [Test]
    public async Task Handle_ShouldDescribeTheRootMedia_WhenPathIsAPageInsideTheShare()
    {
        var share = _database.AddShare(_database.SerieId, "token");

        var result = await PreviewAsync($"/share/{share.Id}/m/{_database.Episode1Id}");

        result.Should().NotBeNull();
        result!.Title.Should().Be("Serie");
    }

    [Test]
    public async Task Handle_ShouldNameTheArtistAndTheAlbum_WhenATrackIsShared()
    {
        var share = _database.AddShare(_database.TrackId, "token");

        var result = await PreviewAsync($"/share/{share.Id}");

        result.Should().NotBeNull();
        result!.Title.Should().Be("Track");
        result.Description.Should().Be("Artist - Album");
    }

    [Test]
    public async Task Handle_ShouldDescribeTheSeason_WhenASeasonIsShared()
    {
        var share = _database.AddShare(_database.Season2Id, "token");

        var result = await PreviewAsync($"/share/{share.Id}");

        result.Should().NotBeNull();
        result!.Title.Should().Be("Serie S2");
    }

    [Test]
    public async Task Handle_ShouldReturnNull_WhenShareHasAPassword()
    {
        var share = _database.AddShare(_database.MovieId, "token", s => s.PasswordHash = PinHashHelper.Hash("secret"));

        (await PreviewAsync($"/share/{share.Id}")).Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldReturnNull_WhenShareNoLongerOpens()
    {
        var revoked = _database.AddShare(_database.MovieId, "revoked", s => s.RevokedAt = DateTimeOffset.UtcNow);
        var expired = _database.AddShare(_database.MovieId, "expired", s => s.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1));

        (await PreviewAsync($"/share/{revoked.Id}")).Should().BeNull();
        (await PreviewAsync($"/share/{expired.Id}")).Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldReturnNull_WhenPublicSharesAreDisabled()
    {
        var share = _database.AddShare(_database.MovieId, "token");
        _shareManager.IsEnabledAsync(Arg.Any<CancellationToken>()).Returns(false);

        (await PreviewAsync($"/share/{share.Id}")).Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldReturnNull_WhenCreatorMayNoLongerShare()
    {
        var share = _database.AddShare(_database.MovieId, "token");
        _shareManager.CanUserShareAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);

        (await PreviewAsync($"/share/{share.Id}")).Should().BeNull();
    }

    [Test]
    public async Task Handle_ShouldReturnNull_WhenShareIsUnknown()
    {
        (await PreviewAsync($"/share/{Guid.NewGuid()}")).Should().BeNull();
    }
}
