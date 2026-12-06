using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Medias.Queries.GetSimilarMusicArtists;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities.Notifications;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.Recommendations;

[TestFixture]
public class ExternalSourcesTests
{
    private RecommendationTestBed _bed = null!;
    private TraktClient _trakt = null!;
    private LastFmClient _lastFm = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new RecommendationTestBed();
        _trakt = Substitute.For<TraktClient>(Substitute.For<IHttpClientFactory>(), Substitute.For<IServerSettingsService>());
        _trakt.IsConfiguredAsync(Arg.Any<CancellationToken>()).Returns(true);
        _lastFm = Substitute.For<LastFmClient>(Substitute.For<IHttpClientFactory>(), Substitute.For<IServerSettingsService>());
        _lastFm.IsConfiguredAsync(Arg.Any<CancellationToken>()).Returns(true);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task TraktGetCandidatesAsync_ShouldReturnNothingAndCallNobody_WhenUserHasNoTraktAccount()
    {
        var result = await CreateTraktSource().GetCandidatesAsync(_bed.UserId);

        result.Should().BeEmpty();
        await _trakt.DidNotReceiveWithAnyArgs().GetRecommendationsAsync(default!, default, default);
    }

    [Test]
    public async Task TraktGetCandidatesAsync_ShouldReturnNothingAndCallNobody_WhenAccountIsDisabled()
    {
        AddTraktAccount(isEnabled: false);
        await _bed.SaveAsync();

        var result = await CreateTraktSource().GetCandidatesAsync(_bed.UserId);

        result.Should().BeEmpty();
        await _trakt.DidNotReceiveWithAnyArgs().GetRecommendationsAsync(default!, default, default);
    }

    [Test]
    public async Task TraktGetCandidatesAsync_ShouldReturnNothingAndCallNobody_WhenTraktIsNotConfigured()
    {
        AddTraktAccount();
        await _bed.SaveAsync();
        _trakt.IsConfiguredAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await CreateTraktSource().GetCandidatesAsync(_bed.UserId);

        result.Should().BeEmpty();
        await _trakt.DidNotReceiveWithAnyArgs().GetRecommendationsAsync(default!, default, default);
    }

    [Test]
    public async Task TraktGetCandidatesAsync_ShouldMatchCatalogByIdAndKind_WhenAccountIsLinked()
    {
        AddTraktAccount();
        var movie = _bed.AddMovie("Movie");
        var (serie, _) = _bed.AddSerie("Serie");
        var sameNumberSerie = _bed.AddSerie("Other serie").SerieId;
        _bed.AddExternalId(movie, "tmdb", "100");
        _bed.AddExternalId(sameNumberSerie, "tmdb", "100");
        _bed.AddExternalId(serie, "imdb", "tt200");
        await _bed.SaveAsync();
        _trakt.GetRecommendationsAsync("token", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
            [
                new TraktRecommendation(IsShow: false, Tmdb: "100", Imdb: null, Tvdb: null),
                new TraktRecommendation(IsShow: true, Tmdb: "999", Imdb: "tt200", Tvdb: null),
                new TraktRecommendation(IsShow: false, Tmdb: "404", Imdb: null, Tvdb: null)
            ]);

        var result = await CreateTraktSource().GetCandidatesAsync(_bed.UserId);

        result.Select(c => c.MediaId).Should().Equal(movie, serie);
    }

    [Test]
    public async Task GetTrendingWorldwideMediaIdsAsync_ShouldFollowProviderOrderAndKeepPlayedTitles()
    {
        var first = _bed.AddMovie("First");
        var second = _bed.AddSerie("Second").SerieId;
        var played = _bed.AddMovie("Played");
        _bed.AddMovie("Not trending");
        _bed.AddExternalId(first, "tmdb", "1");
        _bed.AddExternalId(second, "tmdb", "1");
        _bed.AddExternalId(played, "tmdb", "3");
        _bed.AddCompletedState(played);
        await _bed.SaveAsync();
        _bed.TrendingProvider.GetTrendingAsync(Arg.Any<CancellationToken>())
            .Returns(
            [
                new ExternalTrendingItem("3", IsShow: false),
                new ExternalTrendingItem("1", IsShow: true),
                new ExternalTrendingItem("42", IsShow: false),
                new ExternalTrendingItem("1", IsShow: false)
            ]);

        var result = await _bed.HomeService.GetTrendingWorldwideMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().Equal(played, second, first);
    }

    [Test]
    public async Task GetTrendingWorldwideMediaIdsAsync_ShouldReturnNothing_WhenProviderFails()
    {
        _bed.TrendingProvider.GetTrendingAsync(Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<ExternalTrendingItem>>(_ => throw new HttpRequestException("down"));

        var result = await _bed.HomeService.GetTrendingWorldwideMediaIdsAsync(_bed.UserId, null, null, 1, 20);

        result.Should().BeEmpty();
    }

    [Test]
    public async Task SimilarArtistsHandle_ShouldUseLastFm_WhenMusicIntelligenceIsUnavailable()
    {
        var artist = _bed.AddArtist("Seed");
        var close = _bed.AddArtist("Close");
        var closer = _bed.AddArtist("Closer");
        await _bed.SaveAsync();
        _lastFm.GetSimilarArtistNamesAsync("Seed", Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(["closer", "Absent", "Close"]);

        var result = await CreateSimilarArtistsHandler().Handle(
            new GetSimilarMusicArtistsQuery { ArtistId = artist }, CancellationToken.None);

        result.Select(a => a.Id).Should().Equal(closer, close);
    }

    [Test]
    public async Task SimilarArtistsHandle_ShouldReturnNothingAndCallNobody_WhenLastFmIsNotConfigured()
    {
        var artist = _bed.AddArtist("Seed");
        await _bed.SaveAsync();
        _lastFm.IsConfiguredAsync(Arg.Any<CancellationToken>()).Returns(false);

        var result = await CreateSimilarArtistsHandler().Handle(
            new GetSimilarMusicArtistsQuery { ArtistId = artist }, CancellationToken.None);

        result.Should().BeEmpty();
        await _lastFm.DidNotReceiveWithAnyArgs().GetSimilarArtistNamesAsync(default!, default, default);
    }

    [Test]
    public void MergeRecommendedIds_ShouldPutRecommendationsFirstAndDropDuplicates()
    {
        var result = TmdbLibCompat.MergeRecommendedIds([3, 1], [1, 2]);

        result.Should().Equal("3", "1", "2");
    }

    [Test]
    public void MergeRecommendedIds_ShouldAcceptMissingLists()
    {
        TmdbLibCompat.MergeRecommendedIds(null, [7]).Should().Equal("7");
        TmdbLibCompat.MergeRecommendedIds(null, null).Should().BeEmpty();
    }

    private TraktRecommendationSource CreateTraktSource()
    {
        var protector = Substitute.For<IScrobbleConfigProtector>();
        protector.Unprotect(Arg.Any<string>()).Returns(call => call.Arg<string>());
        return new TraktRecommendationSource(_bed.Context, _trakt, protector, _bed.Cache);
    }

    private GetSimilarMusicArtistsQueryHandler CreateSimilarArtistsHandler()
    {
        var user = Substitute.For<IUser>();
        user.Id.Returns(_bed.UserId);
        var musicIntelligence = Substitute.For<IMusicIntelligenceService>();
        musicIntelligence.IsAvailableAsync(Arg.Any<CancellationToken>()).Returns(false);
        return new GetSimilarMusicArtistsQueryHandler(
            _bed.Context,
            user,
            Substitute.For<IMediaAccessGuard>(),
            musicIntelligence,
            _lastFm,
            _bed.Cache,
            NullLogger<GetSimilarMusicArtistsQueryHandler>.Instance);
    }

    private void AddTraktAccount(bool isEnabled = true) =>
        _bed.Context.UserScrobblerAccounts.Add(new UserScrobblerAccount
        {
            Id = Guid.NewGuid(),
            UserId = _bed.UserId,
            Provider = ScrobblerProvider.Trakt,
            IsEnabled = isEnabled,
            ConfigJson = "{\"accessToken\":\"token\"}"
        });
}
