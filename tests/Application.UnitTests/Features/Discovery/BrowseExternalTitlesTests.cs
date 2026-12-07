using System.Text.Json;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.BrowseExternalTitles;
using K7.Server.Application.Features.Discovery.Queries.GetExternalGenres;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class BrowseExternalTitlesTests
{
    private DiscoveryTestBed _bed = null!;
    private IUserSettingsService _userSettings = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _userSettings = Substitute.For<IUserSettingsService>();
    }

    private DiscoveryPreferencesService Preferences =>
        new(_userSettings, Substitute.For<IServerSettingsService>());

    private void SetPreferences(DiscoveryPreferencesDto preferences) =>
        _userSettings.GetAsync(_bed.UserId, UserSettingKeys.DiscoveryPreferences, Arg.Any<CancellationToken>())
            .Returns(JsonSerializer.Serialize(preferences));

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private BrowseExternalTitlesQueryHandler CreateHandler() =>
        new(_bed.CurrentUser, _bed.Access, _bed.ExternalCatalog, _bed.States, Preferences, _bed.Time);

    private IReadOnlyList<ExternalTitle> Titles(string prefix, int count, MediaType mediaType = MediaType.Movie) =>
        Enumerable.Range(1, count).Select(i => _bed.AddTitle(mediaType, $"{prefix}{i}", $"Title {prefix}{i}")).ToList();

    private void SetPage(IReadOnlyList<ExternalTitle> titles, bool hasMore = false) =>
        _bed.Provider.BrowseAsync(Arg.Any<ExternalBrowseRequest>(), Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new ExternalTitlePage(titles, hasMore));

    private Task<ExternalBrowsePageDto> BrowseAsync(ExternalBrowseRequest? request = null) =>
        CreateHandler().Handle(new BrowseExternalTitlesQuery(request ?? new ExternalBrowseRequest()), CancellationToken.None);

    [Test]
    public async Task Handle_ShouldReturnThePageOfTheProvider_WithWhatTheAccountDidWithEachTitle()
    {
        SetPage(Titles("", 3), hasMore: true);
        _bed.AddWatchlistItem(MediaType.Movie, "1");
        _bed.AddRequest(MediaType.Movie, "2");
        await _bed.SaveAsync();

        var page = await BrowseAsync();

        page.Page.Should().Be(1);
        page.HasMore.Should().BeTrue();
        page.Items.Select(i => i.ExternalId).Should().Equal("1", "2", "3");
        page.Items[0].InWatchlist.Should().BeTrue();
        page.Items[1].RequestStatus.Should().Be(MediaRequestStatus.Pending);
    }

    [Test]
    public async Task Handle_ShouldKeepTheTitlesTheServerHas_WithTheMediaToOpen()
    {
        SetPage(Titles("", 3));
        var mediaId = _bed.AddCatalogMovie("Title 2", "2");
        await _bed.SaveAsync();

        var page = await BrowseAsync();

        // Unlike the rows of the page, the view lists everything: the card then leads to the catalog.
        page.Items.Should().HaveCount(3);
        page.Items.Single(i => i.ExternalId == "2").CatalogMediaId.Should().Be(mediaId);
    }

    [Test]
    public async Task Handle_ShouldHandTheFiltersAndTheDayToTheProvider()
    {
        SetPage([]);
        var request = new ExternalBrowseRequest
        {
            MediaType = MediaType.Serie,
            GenreId = " 18 ",
            Period = ExternalBrowsePeriod.Upcoming,
            Year = 2027,
            Sort = ExternalBrowseSort.Rating,
            Descending = false,
            Page = 4
        };

        await BrowseAsync(request);

        await _bed.Provider.Received(1).BrowseAsync(
            Arg.Is<ExternalBrowseRequest>(r =>
                r.MediaType == MediaType.Serie
                && r.GenreId == "18"
                && r.Period == ExternalBrowsePeriod.Upcoming
                && r.Year == 2027
                && r.Sort == ExternalBrowseSort.Rating
                && !r.Descending
                && r.Page == 4),
            Arg.Is<ExternalBrowseScope>(s => s.Today == new DateOnly(2026, 6, 1)),
            "fr",
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldAskTheProviderOnce_ForTheSamePage()
    {
        SetPage(Titles("", 3));

        await BrowseAsync();
        await BrowseAsync();
        await BrowseAsync(new ExternalBrowseRequest { Page = 2 });

        await _bed.Provider.Received(2).BrowseAsync(
            Arg.Any<ExternalBrowseRequest>(), Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldReadUpcomingTitlesAgain_WhenTheDayChanges()
    {
        SetPage(Titles("", 3));
        var upcoming = new ExternalBrowseRequest { Period = ExternalBrowsePeriod.Upcoming };

        await BrowseAsync(upcoming);
        _bed.Time.Advance(TimeSpan.FromDays(1));
        await BrowseAsync(upcoming);

        await _bed.Provider.Received(1).BrowseAsync(
            Arg.Any<ExternalBrowseRequest>(), Arg.Is<ExternalBrowseScope>(s => s.Today == new DateOnly(2026, 6, 1)), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _bed.Provider.Received(1).BrowseAsync(
            Arg.Any<ExternalBrowseRequest>(), Arg.Is<ExternalBrowseScope>(s => s.Today == new DateOnly(2026, 6, 2)), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldNarrowToTheLanguagesAndTheCountryTheAccountChose()
    {
        SetPage([]);
        SetPreferences(new DiscoveryPreferencesDto { Languages = [" FR ", "en", "en", "not a code"], Region = "fr" });

        await BrowseAsync();

        await _bed.Provider.Received(1).BrowseAsync(
            Arg.Any<ExternalBrowseRequest>(),
            Arg.Is<ExternalBrowseScope>(s => s.OriginalLanguages.SequenceEqual(new[] { "fr", "en" }) && s.Region == "FR"),
            Arg.Any<string>(),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldNotServeOneAccountThePageNarrowedForAnother()
    {
        SetPage(Titles("", 3));
        await BrowseAsync();

        SetPreferences(new DiscoveryPreferencesDto { Languages = ["fr"] });
        await BrowseAsync();

        await _bed.Provider.Received(2).BrowseAsync(
            Arg.Any<ExternalBrowseRequest>(), Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldLeaveOutAvailableAndRequestedTitles_WhenTheAccountHidesThem()
    {
        SetPage(Titles("", 3), hasMore: true);
        _bed.AddCatalogMovie("Title 1", "1");
        _bed.AddRequest(MediaType.Movie, "2");
        await _bed.SaveAsync();
        SetPreferences(new DiscoveryPreferencesDto { HideAvailable = true, HideRequested = true });

        var page = await BrowseAsync();

        page.Items.Select(i => i.ExternalId).Should().Equal("3");
        page.Hidden.Should().Be(2);
        page.HasMore.Should().BeTrue();
    }

    [TestCase(1)]
    [TestCase(168)]
    public async Task Browse_ShouldKeepAPageForTheDurationTheAdministratorChose(int hours)
    {
        var entry = Substitute.For<ICacheEntry>();
        var cache = Substitute.For<IBoundedMemoryCache>();
        cache.CreateEntry(Arg.Any<object>()).Returns(entry);
        var serverSettings = Substitute.For<IServerSettingsService>();
        _bed.Settings = new DiscoverySettingsDto { CatalogCacheHours = hours };
        var service = new ExternalCatalogService(
            _bed.Provider, _bed.Music, serverSettings, _bed.SettingsService, cache, _bed.Time, NullLogger<ExternalCatalogService>.Instance);

        await service.BrowseAsync(new ExternalBrowseRequest());

        entry.Received(1).AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(hours);
    }

    [Test]
    public async Task Handle_ShouldAnswerAnEmptyPage_WhenTheProviderFails()
    {
        _bed.Provider.BrowseAsync(Arg.Any<ExternalBrowseRequest>(), Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns<ExternalTitlePage>(_ => throw new HttpRequestException("down"));

        var page = await BrowseAsync();

        page.Items.Should().BeEmpty();
        page.HasMore.Should().BeFalse();
    }

    [Test]
    public async Task Handle_ShouldDropAdultTitles_AndTheOnesAboveTheAgeOfTheViewer()
    {
        var adult = _bed.AddTitle(MediaType.Movie, "1", "Adult", adult: true);
        var mature = _bed.AddTitle(MediaType.Movie, "2", "Mature", contentRating: "R");
        var family = _bed.AddTitle(MediaType.Movie, "3", "Family", contentRating: "G");
        SetPage([adult, mature, family], hasMore: true);

        var user = await _bed.Context.Users.FindAsync(_bed.UserId);
        user!.DateOfBirth = new DateOnly(2016, 1, 1);
        user.AgeRestrictionEnabled = true;
        await _bed.SaveAsync();

        var page = await BrowseAsync();

        page.Items.Select(i => i.ExternalId).Should().Equal("3");

        // A shorter page still says the provider has more.
        page.HasMore.Should().BeTrue();
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenThePageIsTurnedOff()
    {
        _bed.Settings = new DiscoverySettingsDto { DiscoverEnabled = false };

        var act = () => BrowseAsync();

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [TestCase(0)]
    [TestCase(ExternalBrowseRules.MaxPage + 1)]
    public async Task Handle_ShouldAnswerNothing_WhenThePageIsOutOfRange(int pageNumber)
    {
        SetPage(Titles("", 3), hasMore: true);

        var page = await BrowseAsync(new ExternalBrowseRequest { Page = pageNumber });

        page.Items.Should().BeEmpty();
        page.HasMore.Should().BeFalse();
        await _bed.Provider.DidNotReceive().BrowseAsync(
            Arg.Any<ExternalBrowseRequest>(), Arg.Any<ExternalBrowseScope>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldStopAtTheLastPageTheProviderServes()
    {
        SetPage(Titles("", 3), hasMore: true);

        var page = await BrowseAsync(new ExternalBrowseRequest { Page = ExternalBrowseRules.MaxPage });

        page.HasMore.Should().BeFalse();
    }

    [Test]
    public void Normalize_ShouldBringEveryValueInRange()
    {
        var asked = new ExternalBrowseRequest
        {
            GenreId = "  ",
            Period = (ExternalBrowsePeriod)42,
            Sort = (ExternalBrowseSort)42,
            Year = 1200
        };

        var normalized = BrowseExternalTitlesQueryHandler.Normalize(asked, currentYear: 2026)!;

        normalized.GenreId.Should().BeNull();
        normalized.Period.Should().Be(ExternalBrowsePeriod.Any);
        normalized.Sort.Should().Be(ExternalBrowseSort.Popularity);
        normalized.Year.Should().Be(ExternalBrowseRules.MinYear);
        BrowseExternalTitlesQueryHandler.Normalize(asked with { Year = 2999 }, 2026)!.Year
            .Should().Be(2026 + ExternalBrowseRules.YearsAhead);
    }

    [Test]
    public void Normalize_ShouldRefuseAKindThatIsNotAMovieOrASeries()
    {
        BrowseExternalTitlesQueryHandler.Normalize(new ExternalBrowseRequest { MediaType = MediaType.MusicAlbum }, 2026)
            .Should().BeNull();
    }

    [Test]
    public async Task GetGenres_ShouldListTheGenresOfTheProvider_AndAskOnce()
    {
        _bed.Provider.GetGenresAsync(MediaType.Serie, "fr", Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ExternalGenre>)[new ExternalGenre("18", "Drame"), new ExternalGenre("35", "Comedie")]);
        var handler = new GetExternalGenresQueryHandler(_bed.Access, _bed.ExternalCatalog);

        var genres = await handler.Handle(new GetExternalGenresQuery(MediaType.Serie), CancellationToken.None);
        await handler.Handle(new GetExternalGenresQuery(MediaType.Serie), CancellationToken.None);

        genres.Select(g => (g.Id, g.Name)).Should().Equal(("18", "Drame"), ("35", "Comedie"));
        await _bed.Provider.Received(1).GetGenresAsync(MediaType.Serie, "fr", Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetGenres_ShouldRefuse_WhenThePageIsTurnedOff()
    {
        _bed.Settings = new DiscoverySettingsDto { DiscoverEnabled = false };
        var handler = new GetExternalGenresQueryHandler(_bed.Access, _bed.ExternalCatalog);

        var act = () => handler.Handle(new GetExternalGenresQuery(MediaType.Movie), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }
}
