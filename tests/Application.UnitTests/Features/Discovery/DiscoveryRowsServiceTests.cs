using System.Text.Json;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryRows;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.Recommendations.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class DiscoveryRowsServiceTests
{
    private DiscoveryTestBed _bed = null!;
    private ITasteProfileService _taste = null!;
    private ITraktRecommendationReader _trakt = null!;
    private DiscoveryRowsService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _taste = Substitute.For<ITasteProfileService>();
        _taste.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(TasteProfile.Empty);
        _trakt = Substitute.For<ITraktRecommendationReader>();
        _trakt.GetUserRecommendationsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<TraktRecommendation>)[]);

        _bed.Provider.GetTrendingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ExternalTitle>)[]);

        _service = new DiscoveryRowsService(
            _bed.Context, _bed.Catalog.SeedProvider, _taste, _trakt, _bed.ExternalCatalog, _bed.States, _bed.GenreRows);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private IReadOnlyList<ExternalTitle> Titles(string prefix, int count, MediaType mediaType = MediaType.Movie) =>
        Enumerable.Range(1, count).Select(i => _bed.AddTitle(mediaType, $"{prefix}{i}", $"Title {prefix}{i}")).ToList();

    private void SetTrending(IReadOnlyList<ExternalTitle> titles) =>
        _bed.Provider.GetTrendingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(titles);

    private void SetAffinities(params TasteAffinity[] affinities) =>
        _taste.GetAsync(_bed.UserId, Arg.Any<CancellationToken>())
            .Returns(new TasteProfile(affinities, new HashSet<Guid>(), affinities.Length, DateTimeOffset.UtcNow));

    private Task<IReadOnlyList<DiscoveryRowDto>> GetRowsAsync(
        AgeRestrictionGate? ageGate = null, DiscoveryPreferencesDto? preferences = null, MediaType? mediaType = null) =>
        _service.GetRowsAsync(_bed.UserId, null, ageGate, preferences, mediaType);

    private static DiscoveryPreferencesDto Preferences(params (string Kind, bool Enabled)[] rows) =>
        new() { Rows = [.. rows.Select(r => new DiscoveryRowPreferenceDto { Kind = r.Kind, Enabled = r.Enabled })] };

    private GetDiscoveryRowsQueryHandler CreateHandler(DiscoveryPreferencesDto? own = null)
    {
        var userSettings = Substitute.For<IUserSettingsService>();
        if (own is not null)
        {
            userSettings.GetAsync(_bed.UserId, UserSettingKeys.DiscoveryPreferences, Arg.Any<CancellationToken>())
                .Returns(JsonSerializer.Serialize(own));
        }

        var preferences = new DiscoveryPreferencesService(userSettings, Substitute.For<IServerSettingsService>());
        return new GetDiscoveryRowsQueryHandler(_bed.CurrentUser, _bed.Access, _service, preferences);
    }

    [Test]
    public async Task GetRows_ShouldReturnNothing_WhenNoSourceHasTitles()
    {
        (await GetRowsAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task GetRows_ShouldExplainARowByTheTitleTheAccountWatched()
    {
        var watched = _bed.AddCatalogMovie("Dune", "438631");
        _bed.Catalog.AddCompletedSession(watched, DateTime.UtcNow.AddDays(-1));
        await _bed.SaveAsync();
        var recommended = Titles("90", 4);
        _bed.Provider.GetRecommendationsAsync(MediaType.Movie, "438631", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(recommended);

        var rows = await GetRowsAsync();

        var row = rows.Should().ContainSingle().Subject;
        row.Kind.Should().Be(DiscoveryRowKinds.BecauseYouWatched);
        row.Subject.Should().Be("Dune");
        row.Items.Select(i => i.ExternalId).Should().Equal("901", "902", "903", "904");
    }

    [Test]
    public async Task GetRows_ShouldKeepTheOrderOfTheReasons_WhenTheFirstRowOfAReasonIsTooShort()
    {
        // The latest series watched brings two titles only: its row goes, and the row of the
        // series watched before still comes after the trends, as on the movies tab.
        var (lostId, lostEpisodes) = _bed.Catalog.AddSerie("Lost");
        _bed.Catalog.AddExternalId(lostId, "tmdb", "4607");
        _bed.Catalog.AddCompletedSession(lostEpisodes[0], DateTime.UtcNow.AddDays(-1));
        var (severanceId, severanceEpisodes) = _bed.Catalog.AddSerie("Severance");
        _bed.Catalog.AddExternalId(severanceId, "tmdb", "95396");
        _bed.Catalog.AddCompletedSession(severanceEpisodes[0], DateTime.UtcNow.AddDays(-2));
        await _bed.SaveAsync();
        var fromLost = Titles("60", 2, MediaType.Serie);
        var fromSeverance = Titles("70", 4, MediaType.Serie);
        _bed.Provider.GetRecommendationsAsync(MediaType.Serie, "4607", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(fromLost);
        _bed.Provider.GetRecommendationsAsync(MediaType.Serie, "95396", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(fromSeverance);
        SetTrending(Titles("80", 4, MediaType.Serie));

        var rows = await GetRowsAsync(mediaType: MediaType.Serie);

        rows.Select(r => (r.Kind, r.Subject)).Should().Equal(
            (DiscoveryRowKinds.Trending, null),
            (DiscoveryRowKinds.BecauseYouWatched, "Severance"));
    }

    [Test]
    public async Task GetRows_ShouldAskTheSerie_WhenTheAccountWatchedAnEpisode()
    {
        var (serieId, episodeIds) = _bed.Catalog.AddSerie("Severance");
        _bed.Catalog.AddExternalId(serieId, "tmdb", "95396");
        _bed.Catalog.AddCompletedSession(episodeIds[0], DateTime.UtcNow.AddDays(-1));
        await _bed.SaveAsync();
        var recommended = Titles("70", 3, MediaType.Serie);
        _bed.Provider.GetRecommendationsAsync(MediaType.Serie, "95396", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(recommended);

        var rows = await GetRowsAsync();

        rows.Should().ContainSingle().Which.Subject.Should().Be("Severance");
    }

    [Test]
    public async Task GetRows_ShouldLeaveOutTitlesTheServerAlreadyHas()
    {
        _bed.AddCatalogMovie("Already here", "2");
        await _bed.SaveAsync();
        SetTrending(Titles("", 5));

        var rows = await GetRowsAsync();

        rows.Single().Items.Select(i => i.ExternalId).Should().Equal("1", "3", "4", "5");
    }

    [Test]
    public async Task GetRows_ShouldLeaveOutASeriesTheServerHas_WhenOnlyItsLastSeasonsArePlayable()
    {
        _bed.AddCatalogSerie("The Simpsons", "2", (34, 22), (35, 18));
        await _bed.SaveAsync();
        SetTrending(Titles("", 5, MediaType.Serie));

        var rows = await GetRowsAsync(mediaType: MediaType.Serie);

        rows.Single().Items.Select(i => i.ExternalId).Should().Equal("1", "3", "4", "5");
    }

    [Test]
    public async Task GetRows_ShouldDropARowTooShortForACarousel()
    {
        SetTrending(Titles("", 2));

        (await GetRowsAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task GetRows_ShouldShowATitleOnlyOnce()
    {
        var shared = Titles("", 4);
        SetAffinities(new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "drama", "Drama", 2, 5));
        IReadOnlyList<ExternalTitle> drama = [.. shared, .. Titles("6", 3)];
        _bed.Provider.GetGenreTitlesAsync("Drama", Arg.Any<MediaType?>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(drama);
        SetTrending([.. shared, .. Titles("5", 3)]);

        var rows = await GetRowsAsync();

        rows.Select(r => r.Kind).Should().Equal(DiscoveryRowKinds.Trending, DiscoveryRowKinds.BecauseYouLike);
        rows[0].Items.Select(i => i.ExternalId).Should().Equal("1", "2", "3", "4", "51", "52", "53");
        rows[1].Subject.Should().Be("Drama");
        rows[1].Items.Select(i => i.ExternalId).Should().Equal("61", "62", "63");
    }

    [Test]
    public async Task GetRows_ShouldAskTheGenreOfTheTabInTheLanguagesChosen()
    {
        // Asked without them, the row was what was left of one page of every kind and every
        // language once the tab, the languages and the catalog had taken their share.
        SetAffinities(new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "drama", "Drama", 2, 5));
        IReadOnlyList<ExternalTitle> drama = Titles("6", 3);
        _bed.Provider.GetGenreTitlesAsync("Drama", Arg.Any<MediaType?>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(drama);

        await GetRowsAsync(preferences: new DiscoveryPreferencesDto { Languages = ["FR", "en"] }, mediaType: MediaType.Serie);

        await _bed.Provider.Received(1).GetGenreTitlesAsync(
            "Drama",
            MediaType.Serie,
            Arg.Is<IReadOnlyList<string>>(l => l.SequenceEqual(new[] { "fr", "en" })),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetRows_ShouldIgnoreDislikedAndMusicAffinities()
    {
        SetAffinities(
            new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "horror", "Horror", -3, 5),
            new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "rock", "Rock", 4, 5, TasteDomain.Music));

        await GetRowsAsync();

        await _bed.Provider.DidNotReceive().GetGenreTitlesAsync(Arg.Any<string>(), Arg.Any<MediaType?>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetRows_ShouldProposeMoreFromAPersonTheAccountFollows()
    {
        var personId = _bed.Catalog.AddPerson("Denis Villeneuve");
        _bed.Context.ExternalIds.Add(new ExternalId { Id = Guid.NewGuid(), PersonId = personId, ProviderName = "tmdb", Value = "137427" });
        var unknownPerson = _bed.Catalog.AddPerson("No identifier");
        await _bed.SaveAsync();
        SetAffinities(
            new TasteAffinity(TasteAffinityKind.Director, unknownPerson, unknownPerson.ToString(), "No identifier", 9, 3),
            new TasteAffinity(TasteAffinityKind.Director, personId, personId.ToString(), "Denis Villeneuve", 5, 3));
        var directed = Titles("30", 3);
        _bed.Provider.GetPersonTitlesAsync("137427", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(directed);

        var rows = await GetRowsAsync();

        var row = rows.Should().ContainSingle().Subject;
        row.Kind.Should().Be(DiscoveryRowKinds.MoreFromPerson);
        row.Subject.Should().Be("Denis Villeneuve");
    }

    [Test]
    public async Task GetRows_ShouldAddATraktRow_WhenTheAccountLinkedTrakt()
    {
        Titles("80", 3);
        _bed.AddTitle(MediaType.Serie, "804", "A show");
        _trakt.GetUserRecommendationsAsync(_bed.UserId, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<TraktRecommendation>)
        [
            new TraktRecommendation(false, "801", null, null),
            new TraktRecommendation(false, null, "tt1", null),
            new TraktRecommendation(false, "802", null, null),
            new TraktRecommendation(true, "804", null, null),
            new TraktRecommendation(false, "999", null, null)
        ]);

        var rows = await GetRowsAsync();

        var row = rows.Should().ContainSingle().Subject;
        row.Kind.Should().Be(DiscoveryRowKinds.Trakt);
        row.Items.Select(i => (i.MediaType, i.ExternalId)).Should().Equal(
            (MediaType.Movie, "801"), (MediaType.Movie, "802"), (MediaType.Serie, "804"));
    }

    [Test]
    public async Task GetRows_ShouldAddARowOfUpcomingTitles_MoviesAndSeriesInTurn()
    {
        var movies = Titles("60", 3);
        var shows = Titles("61", 3, MediaType.Serie);
        _bed.Provider.BrowseAsync(
                Arg.Is<ExternalBrowseRequest>(r => r.MediaType == MediaType.Movie && r.Period == ExternalBrowsePeriod.Upcoming),
                Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalTitlePage(movies, true));
        _bed.Provider.BrowseAsync(
                Arg.Is<ExternalBrowseRequest>(r => r.MediaType == MediaType.Serie && r.Period == ExternalBrowsePeriod.Upcoming),
                Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalTitlePage(shows, true));

        var rows = await GetRowsAsync();

        var row = rows.Single();
        row.Kind.Should().Be(DiscoveryRowKinds.Upcoming);
        row.Items.Select(i => (i.MediaType, i.ExternalId)).Should().Equal(
            (MediaType.Movie, "601"), (MediaType.Serie, "611"),
            (MediaType.Movie, "602"), (MediaType.Serie, "612"),
            (MediaType.Movie, "603"), (MediaType.Serie, "613"));
    }

    [Test]
    public async Task GetRows_ShouldKeepTheLanguagesTheAccountChose_InGeneralSuggestions()
    {
        SetTrending(
        [
            _bed.AddTitle(MediaType.Movie, "1", "French") with { OriginalLanguage = "fr" },
            _bed.AddTitle(MediaType.Movie, "2", "Hindi") with { OriginalLanguage = "hi" },
            _bed.AddTitle(MediaType.Movie, "3", "English") with { OriginalLanguage = "en" },
            _bed.AddTitle(MediaType.Movie, "4", "Unknown"),
            _bed.AddTitle(MediaType.Movie, "5", "Telugu") with { OriginalLanguage = "te" }
        ]);

        var rows = await GetRowsAsync(preferences: new DiscoveryPreferencesDto { Languages = ["fr", "en"] });

        rows.Single().Items.Select(i => i.ExternalId).Should().Equal("1", "3", "4");
    }

    [Test]
    public async Task GetRows_ShouldCompleteTrending_WithPopularTitlesInTheChosenLanguages()
    {
        SetTrending(
        [
            _bed.AddTitle(MediaType.Movie, "1", "French") with { OriginalLanguage = "fr" },
            _bed.AddTitle(MediaType.Movie, "2", "Hindi") with { OriginalLanguage = "hi" }
        ]);
        var popular = new ExternalTitlePage(
            [
                _bed.AddTitle(MediaType.Movie, "1", "French") with { OriginalLanguage = "fr" },
                _bed.AddTitle(MediaType.Movie, "30", "Popular A") with { OriginalLanguage = "fr" },
                _bed.AddTitle(MediaType.Movie, "31", "Popular B") with { OriginalLanguage = "fr" }
            ],
            true);
        _bed.Provider.BrowseAsync(
                Arg.Is<ExternalBrowseRequest>(r => r.MediaType == MediaType.Movie && r.Period == ExternalBrowsePeriod.Any),
                Arg.Is<ExternalBrowseScope>(s => s.OriginalLanguages.SequenceEqual(new[] { "fr" })),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>())
            .Returns(popular);

        var rows = await GetRowsAsync(preferences: new DiscoveryPreferencesDto
        {
            Rows = [new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.Trending }],
            Languages = ["fr"]
        });

        rows.Single(r => r.Kind == DiscoveryRowKinds.Trending).Items.Select(i => i.ExternalId).Should().Equal("1", "30", "31");
    }

    [Test]
    public async Task GetRows_ShouldLeaveOutRequestedTitles_WhenTheAccountHidesThem()
    {
        SetTrending(Titles("", 4));
        _bed.AddRequest(MediaType.Movie, "2");
        await _bed.SaveAsync();

        var rows = await GetRowsAsync(preferences: new DiscoveryPreferencesDto { HideRequested = true });

        rows.Single().Items.Select(i => i.ExternalId).Should().Equal("1", "3", "4");
    }

    [Test]
    public async Task GetRows_ShouldHideTitlesAboveTheAgeOfTheViewer()
    {
        SetTrending(
        [
            _bed.AddTitle(MediaType.Movie, "1", "For all", "G"),
            _bed.AddTitle(MediaType.Movie, "2", "Adults", "R"),
            _bed.AddTitle(MediaType.Movie, "3", "Kids", "G"),
            _bed.AddTitle(MediaType.Movie, "4", "Family", "PG"),
            _bed.AddTitle(MediaType.Movie, "5", "Unrated")
        ]);
        var tenYearsOld = new AgeRestrictionGate(DateOnly.FromDateTime(_bed.Time.GetUtcNow().UtcDateTime).AddYears(-10), true);

        var rows = await GetRowsAsync(tenYearsOld);

        rows.Single().Items.Select(i => i.ExternalId).Should().Equal("1", "3", "4");
    }

    [Test]
    public async Task GetRows_ShouldCarryWishAndRequestState()
    {
        SetTrending(Titles("", 3));
        _bed.AddWish(MediaType.Movie, "1");
        _bed.AddRequest(MediaType.Movie, "2", MediaRequestStatus.Approved);
        await _bed.SaveAsync();

        var items = (await GetRowsAsync()).Single().Items;

        items[0].InWishes.Should().BeTrue();
        items[1].RequestStatus.Should().Be(MediaRequestStatus.Approved);
        items[2].InWishes.Should().BeFalse();
        items[2].RequestStatus.Should().BeNull();
    }

    [Test]
    public async Task GetRows_ShouldFollowTheOrderTheAccountChose()
    {
        SetAffinities(new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "drama", "Drama", 2, 5));
        var drama = Titles("4", 3);
        _bed.Provider.GetGenreTitlesAsync("Drama", Arg.Any<MediaType?>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(drama);
        SetTrending(Titles("5", 3));

        var rows = await GetRowsAsync(preferences: Preferences(
            (DiscoveryRowKinds.Trending, true), (DiscoveryRowKinds.BecauseYouLike, true)));

        rows.Select(r => r.Kind).Should().Equal(DiscoveryRowKinds.Trending, DiscoveryRowKinds.BecauseYouLike);
    }

    [Test]
    public async Task GetRows_ShouldNotAskTheProvider_ForAKindTheAccountTurnedOff()
    {
        SetAffinities(new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "drama", "Drama", 2, 5));
        var drama = Titles("4", 3);
        _bed.Provider.GetGenreTitlesAsync("Drama", Arg.Any<MediaType?>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(drama);
        SetTrending(Titles("5", 3));

        var rows = await GetRowsAsync(preferences: Preferences(
            (DiscoveryRowKinds.Trending, false), (DiscoveryRowKinds.Trakt, false)));

        rows.Should().ContainSingle().Which.Kind.Should().Be(DiscoveryRowKinds.BecauseYouLike);
        await _bed.Provider.DidNotReceive().GetTrendingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _trakt.DidNotReceive().GetUserRecommendationsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetRows_ShouldReturnNothing_WhenEveryKindIsTurnedOff()
    {
        SetTrending(Titles("5", 3));

        var rows = await GetRowsAsync(preferences: Preferences(
            [.. DiscoveryPreferencesRules.Kinds.Select(kind => (kind, false))]));

        rows.Should().BeEmpty();
    }

    [TestCase(MediaType.Movie, "70")]
    [TestCase(MediaType.Serie, "71")]
    public async Task GetRows_ShouldOnlyGiveTitlesOfTheKindAsked(MediaType mediaType, string prefix)
    {
        SetTrending([.. Titles("70", 3), .. Titles("71", 3, MediaType.Serie)]);

        var rows = await GetRowsAsync(mediaType: mediaType);

        rows.Should().ContainSingle().Which.Items.Should()
            .OnlyContain(item => item.MediaType == mediaType && item.ExternalId.StartsWith(prefix, StringComparison.Ordinal))
            .And.HaveCount(3);
    }

    [Test]
    public async Task GetRows_ShouldOnlyAskTheUpcomingTitlesOfTheKindAsked()
    {
        var shows = Titles("61", 3, MediaType.Serie);
        _bed.Provider.BrowseAsync(
                Arg.Is<ExternalBrowseRequest>(r => r.MediaType == MediaType.Serie && r.Period == ExternalBrowsePeriod.Upcoming),
                Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalTitlePage(shows, true));

        var rows = await GetRowsAsync(mediaType: MediaType.Serie);

        rows.Should().ContainSingle().Which.Items.Select(i => i.ExternalId).Should().Equal("611", "612", "613");
        await _bed.Provider.DidNotReceive().BrowseAsync(
            Arg.Is<ExternalBrowseRequest>(r => r.MediaType == MediaType.Movie),
            Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetRows_ShouldFollowTheRowsChosenForTheKindAsked()
    {
        SetTrending([.. Titles("70", 3), .. Titles("71", 3, MediaType.Serie)]);
        var preferences = new DiscoveryPreferencesDto
        {
            MovieRows = [new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.Trending, Enabled = true }],
            SerieRows = [new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.Trending, Enabled = false }]
        };

        (await GetRowsAsync(preferences: preferences, mediaType: MediaType.Movie)).Should().ContainSingle();
        (await GetRowsAsync(preferences: preferences, mediaType: MediaType.Serie)).Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldGiveTheRowsOfOneKind_WhenTheAppAsksForOne()
    {
        SetTrending([.. Titles("70", 3), .. Titles("71", 3, MediaType.Serie)]);
        var handler = CreateHandler();

        var rows = await handler.Handle(new GetDiscoveryRowsQuery(MediaType.Serie), CancellationToken.None);

        rows.Should().ContainSingle().Which.Items.Should().OnlyContain(item => item.MediaType == MediaType.Serie);
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenTheKindAskedIsNotSuggested()
    {
        _bed.Settings = _bed.Settings with { SerieDiscoverEnabled = false };
        var handler = CreateHandler();

        var act = () => handler.Handle(new GetDiscoveryRowsQuery(MediaType.Serie), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [TestCase(null, true)]
    [TestCase(MediaType.Movie, true)]
    [TestCase(MediaType.Serie, true)]
    [TestCase(MediaType.MusicAlbum, false)]
    [TestCase(MediaType.MusicArtist, false)]
    public void Validator_ShouldOnlyTakeMoviesOrSeries(MediaType? mediaType, bool valid) =>
        new GetDiscoveryRowsQueryValidator().Validate(new GetDiscoveryRowsQuery(mediaType)).IsValid.Should().Be(valid);

    [Test]
    public async Task Handle_ShouldApplyTheChoiceOfTheAccount()
    {
        SetTrending(Titles("", 3));
        var handler = CreateHandler(Preferences((DiscoveryRowKinds.Trending, false)));

        var rows = await handler.Handle(new GetDiscoveryRowsQuery(), CancellationToken.None);

        rows.Should().BeEmpty();
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenThePageIsTurnedOff()
    {
        _bed.Settings = new DiscoverySettingsDto { DiscoverEnabled = false };
        var handler = CreateHandler();

        var act = () => handler.Handle(new GetDiscoveryRowsQuery(), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Handle_ShouldReturnTheRowsOfTheAccount()
    {
        SetTrending(Titles("", 3));
        var handler = CreateHandler();

        var rows = await handler.Handle(new GetDiscoveryRowsQuery(), CancellationToken.None);

        rows.Should().ContainSingle().Which.Kind.Should().Be(DiscoveryRowKinds.Trending);
    }

    private void SetGenres(MediaType mediaType, params (string Id, string Name)[] genres) =>
        _bed.Provider.GetGenresAsync(mediaType, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalGenre>>([.. genres.Select(g => new ExternalGenre(g.Id, g.Name))]));

    [Test]
    public async Task GetRows_ShouldStartTheTabWithItsGenres_WhenNothingWasChosen()
    {
        SetGenres(MediaType.Serie, ("18", "Drame"), ("10765", "Science-Fiction & Fantastique"));
        SetTrending(Titles("71", 3, MediaType.Serie));

        var rows = await GetRowsAsync(mediaType: MediaType.Serie);

        rows.Select(r => r.Kind).Should().Equal(DiscoveryRowKinds.GenreShortcuts, DiscoveryRowKinds.Trending);
        rows[0].Genres.Select(g => g.Id).Should().Equal("18", "10765");
    }

    [Test]
    public async Task GetRows_ShouldPutTheGenresWhereTheAccountOrderedThem_OrLeaveThemOut()
    {
        SetGenres(MediaType.Movie, ("28", "Action"));
        SetTrending(Titles("70", 3));
        var after = new DiscoveryPreferencesDto
        {
            MovieRows =
            [
                new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.Trending },
                new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.GenreShortcuts }
            ]
        };
        var off = new DiscoveryPreferencesDto
        {
            MovieRows = [new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.GenreShortcuts, Enabled = false }]
        };

        (await GetRowsAsync(preferences: after, mediaType: MediaType.Movie)).Select(r => r.Kind)
            .Should().Equal(DiscoveryRowKinds.Trending, DiscoveryRowKinds.GenreShortcuts);
        (await GetRowsAsync(preferences: off, mediaType: MediaType.Movie)).Select(r => r.Kind)
            .Should().Equal(DiscoveryRowKinds.Trending);
    }

    [Test]
    public async Task GetRows_ShouldGiveNoGenres_ToAnAppOfBeforeTheTabs()
    {
        SetGenres(MediaType.Movie, ("28", "Action"));
        SetTrending(Titles("70", 3));

        var rows = await GetRowsAsync();

        rows.Select(r => r.Kind).Should().Equal(DiscoveryRowKinds.Trending);
        await _bed.Provider.DidNotReceive().GetGenresAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // Two movies watched (Dune the latest) and two genres liked, each with titles of its own.
    private async Task SetWatchedAndLikedAsync(int duneTitles = 4)
    {
        var dune = _bed.AddCatalogMovie("Dune", "438631");
        _bed.Catalog.AddCompletedSession(dune, DateTime.UtcNow.AddDays(-1));
        var alien = _bed.AddCatalogMovie("Alien", "348");
        _bed.Catalog.AddCompletedSession(alien, DateTime.UtcNow.AddDays(-2));
        await _bed.SaveAsync();
        var fromDune = Titles("61", duneTitles);
        var fromAlien = Titles("62", 4);
        _bed.Provider.GetRecommendationsAsync(MediaType.Movie, "438631", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(fromDune);
        _bed.Provider.GetRecommendationsAsync(MediaType.Movie, "348", Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(fromAlien);
        SetAffinities(
            new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "drama", "Drama", 5, 5),
            new TasteAffinity(TasteAffinityKind.Genre, Guid.NewGuid(), "comedy", "Comedy", 3, 5));
        var drama = Titles("63", 4);
        var comedy = Titles("64", 4);
        _bed.Provider.GetGenreTitlesAsync("Drama", Arg.Any<MediaType?>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(drama);
        _bed.Provider.GetGenreTitlesAsync("Comedy", Arg.Any<MediaType?>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(comedy);
        SetTrending(Titles("65", 4));
    }

    [Test]
    public async Task GetRows_ShouldShowTheGeneralRowsThenThePersonalOnesInTurn_WhenNothingWasChosen()
    {
        await SetWatchedAndLikedAsync();

        var rows = await GetRowsAsync(mediaType: MediaType.Movie);

        rows.Select(r => (r.Kind, r.Subject)).Should().Equal(
            (DiscoveryRowKinds.Trending, null),
            (DiscoveryRowKinds.BecauseYouWatched, "Dune"),
            (DiscoveryRowKinds.BecauseYouLike, "Drama"),
            (DiscoveryRowKinds.BecauseYouWatched, "Alien"),
            (DiscoveryRowKinds.BecauseYouLike, "Comedy"));
    }

    [Test]
    public async Task GetRows_ShouldTakeTheTurnAgain_WhenAPersonalRowIsTooShort()
    {
        await SetWatchedAndLikedAsync(duneTitles: 2);

        var rows = await GetRowsAsync(mediaType: MediaType.Movie);

        rows.Select(r => (r.Kind, r.Subject)).Should().Equal(
            (DiscoveryRowKinds.Trending, null),
            (DiscoveryRowKinds.BecauseYouWatched, "Alien"),
            (DiscoveryRowKinds.BecauseYouLike, "Drama"),
            (DiscoveryRowKinds.BecauseYouLike, "Comedy"));
    }

    [Test]
    public async Task GetRows_ShouldFollowTheChosenOrder_WhenAGeneralKindSplitsThePersonalOnes()
    {
        await SetWatchedAndLikedAsync();
        var preferences = new DiscoveryPreferencesDto
        {
            MovieRows =
            [
                new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.BecauseYouWatched },
                new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.Trending },
                new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.BecauseYouLike }
            ]
        };

        var rows = await GetRowsAsync(preferences: preferences, mediaType: MediaType.Movie);

        rows.Select(r => (r.Kind, r.Subject)).Should().Equal(
            (DiscoveryRowKinds.BecauseYouWatched, "Dune"),
            (DiscoveryRowKinds.BecauseYouWatched, "Alien"),
            (DiscoveryRowKinds.Trending, null),
            (DiscoveryRowKinds.BecauseYouLike, "Drama"),
            (DiscoveryRowKinds.BecauseYouLike, "Comedy"));
    }

    [Test]
    public async Task GetRows_ShouldPutThePersonalRowsFirstInTurn_WhenTheAccountOrderedThemFirst()
    {
        await SetWatchedAndLikedAsync();
        var preferences = new DiscoveryPreferencesDto
        {
            MovieRows =
            [
                new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.BecauseYouLike },
                new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.BecauseYouWatched },
                new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.Trending }
            ]
        };

        var rows = await GetRowsAsync(preferences: preferences, mediaType: MediaType.Movie);

        rows.Select(r => (r.Kind, r.Subject)).Should().Equal(
            (DiscoveryRowKinds.BecauseYouLike, "Drama"),
            (DiscoveryRowKinds.BecauseYouWatched, "Dune"),
            (DiscoveryRowKinds.BecauseYouLike, "Comedy"),
            (DiscoveryRowKinds.BecauseYouWatched, "Alien"),
            (DiscoveryRowKinds.Trending, null));
    }

    [Test]
    public void Arrange_ShouldAlternateOnlyThePersonalKindsNextToEachOther_InTheChosenOrder()
    {
        string[] rows =
        [
            DiscoveryRowKinds.BecauseYouWatched + "1", DiscoveryRowKinds.BecauseYouWatched + "2", DiscoveryRowKinds.BecauseYouWatched + "3",
            DiscoveryRowKinds.MoreFromPerson + "1", DiscoveryRowKinds.MoreFromPerson + "2",
            DiscoveryRowKinds.BecauseYouLike + "1", DiscoveryRowKinds.BecauseYouLike + "2",
            DiscoveryRowKinds.Trakt + "1", DiscoveryRowKinds.Upcoming + "1", DiscoveryRowKinds.Trending + "1"
        ];
        static string KindOf(string row) => row[..^1];

        DiscoveryRowsService.Arrange(rows, KindOf, DiscoveryPreferencesRules.VideoKinds).Should().Equal(
            "Trending1", "Upcoming1", "Trakt1",
            "BecauseYouWatched1", "MoreFromPerson1", "BecauseYouLike1",
            "BecauseYouWatched2", "MoreFromPerson2", "BecauseYouLike2",
            "BecauseYouWatched3");

        string[] split =
        [
            DiscoveryRowKinds.MoreFromPerson, DiscoveryRowKinds.Upcoming, DiscoveryRowKinds.BecauseYouWatched,
            DiscoveryRowKinds.BecauseYouLike, DiscoveryRowKinds.Trending, DiscoveryRowKinds.Trakt
        ];
        DiscoveryRowsService.Arrange(rows, KindOf, split).Should().Equal(
            "MoreFromPerson1", "MoreFromPerson2", "Upcoming1",
            "BecauseYouWatched1", "BecauseYouLike1", "BecauseYouWatched2", "BecauseYouLike2", "BecauseYouWatched3",
            "Trending1", "Trakt1");
    }

    [Test]
    public void IsPersonal_ShouldTellTheRowsAboutTheAccount_FromTheGeneralOnes()
    {
        DiscoveryPreferencesRules.Kinds.Where(DiscoveryRowKinds.IsPersonal).Should().BeEquivalentTo(
        [
            DiscoveryRowKinds.BecauseYouWatched, DiscoveryRowKinds.MoreFromPerson, DiscoveryRowKinds.BecauseYouLike,
            DiscoveryRowKinds.MusicFromYourArtists, DiscoveryRowKinds.MusicSimilarArtists, DiscoveryRowKinds.MusicGaps
        ]);
        DiscoveryPreferencesRules.VideoKinds.Should().Equal(
            DiscoveryRowKinds.GenreShortcuts, DiscoveryRowKinds.Trending, DiscoveryRowKinds.Upcoming, DiscoveryRowKinds.Trakt,
            DiscoveryRowKinds.BecauseYouWatched, DiscoveryRowKinds.MoreFromPerson, DiscoveryRowKinds.BecauseYouLike);
    }
}
