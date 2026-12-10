using System.Text.Json;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Queries.GetMusicDiscoveryRows;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class MusicDiscoveryRowsServiceTests
{
    private DiscoveryTestBed _bed = null!;
    private ITasteProfileService _taste = null!;
    private MusicDiscoveryRowsService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _taste = Substitute.For<ITasteProfileService>();
        _taste.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(TasteProfile.Empty);
        foreach (var list in new[] { ListKind.Fresh, ListKind.TrendingAlbums, ListKind.TrendingArtists })
            SetList(list);

        _bed.MusicProvider.GetSimilarArtistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([]));

        // The artists everybody listens to, the most listened first.
        _bed.MusicProvider.GetPopularArtistsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([.. Enumerable.Range(90, 10).Select(Artist)]));

        _service = new MusicDiscoveryRowsService(_bed.Context, _taste, _bed.ExternalCatalog, _bed.Music, _bed.States, _bed.GenreRows, _bed.Time);
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private enum ListKind
    {
        Fresh,
        TrendingAlbums,
        TrendingArtists
    }

    private static string Id(int number) => $"00000000-0000-4000-8000-{number:000000000000}";

    private void SetList(ListKind list, params ExternalTitle[] titles)
    {
        var answer = Task.FromResult<IReadOnlyList<ExternalTitle>>(titles);
        switch (list)
        {
            case ListKind.Fresh:
                _bed.MusicProvider.GetFreshReleasesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(answer);
                break;
            case ListKind.TrendingAlbums:
                _bed.MusicProvider.GetTrendingAlbumsAsync(Arg.Any<CancellationToken>()).Returns(answer);
                break;
            default:
                _bed.MusicProvider.GetTrendingArtistsAsync(Arg.Any<CancellationToken>()).Returns(answer);
                break;
        }
    }

    private static ExternalTitle Artist(int number) =>
        new(MediaType.MusicArtist, Id(number), $"Artist {number}", null, null, null, null, null);

    private static ExternalTitle Album(int number, int artist, string kind = MusicReleaseKinds.Album, int year = 2020) =>
        new(
            MediaType.MusicAlbum,
            Id(number),
            $"Album {number}",
            year,
            null,
            null,
            null,
            null,
            ReleaseKind: kind,
            ParentExternalId: Id(artist));

    /// <summary>An artist of the catalog the account listens to, with the albums the server has of it.</summary>
    private Guid AddListenedArtist(int number, string name, int ownedAlbums, double weight = 1)
    {
        var artistId = _bed.Catalog.AddArtist(name);
        _bed.Catalog.AddExternalId(artistId, DiscoveryTestBed.MusicProviderName, Id(number));
        for (var i = 0; i < ownedAlbums; i++)
            _bed.AddCatalogAlbum($"{name} owned {i}", Id((number * 1000) + i), artistId);

        _liked.Add(new TasteAffinity(TasteAffinityKind.Artist, artistId, artistId.ToString(), name, weight, ownedAlbums, TasteDomain.Music));
        _taste.GetAsync(_bed.UserId, Arg.Any<CancellationToken>())
            .Returns(new TasteProfile([.. _liked], new HashSet<Guid>(), _liked.Count, DateTimeOffset.UtcNow));
        return artistId;
    }

    private readonly List<TasteAffinity> _liked = [];

    private Task<IReadOnlyList<DiscoveryRowDto>> GetRowsAsync(
        AgeRestrictionGate? ageGate = null, DiscoveryPreferencesDto? preferences = null) =>
        _service.GetRowsAsync(_bed.UserId, null, ageGate, preferences);

    private static DiscoveryPreferencesDto Only(params string[] kinds) => Only(false, kinds);

    private static DiscoveryPreferencesDto Only(bool hideRequested, params string[] kinds) =>
        new()
        {
            HideRequested = hideRequested,
            Rows =
            [
                .. kinds.Select(k => new DiscoveryRowPreferenceDto { Kind = k }),
                .. DiscoveryPreferencesRules.Kinds.Except(kinds).Select(k => new DiscoveryRowPreferenceDto { Kind = k, Enabled = false })
            ]
        };

    [Test]
    public async Task GetRows_ShouldShowWhatEverybodyListensTo_WhenTheAccountListensToNothing()
    {
        SetList(ListKind.TrendingAlbums, Album(1, 90), Album(2, 90), Album(3, 91));
        SetList(ListKind.TrendingArtists, Artist(90), Artist(91), Artist(92));
        SetList(ListKind.Fresh, Album(4, 92), Album(5, 92, MusicReleaseKinds.Ep), Album(6, 93), Album(7, 93, MusicReleaseKinds.Single));

        var rows = await GetRowsAsync();

        rows.Select(r => r.Kind).Should().Equal(
            DiscoveryRowKinds.GenreShortcuts,
            DiscoveryRowKinds.MusicNewReleases,
            DiscoveryRowKinds.MusicTrendingAlbums,
            DiscoveryRowKinds.MusicTrendingArtists);
        rows[1].Items.Select(i => i.ExternalId).Should().Equal([Id(4), Id(5), Id(6)], "a single is not a new release worth a card");
        rows[3].Items.Should().OnlyContain(i => i.MediaType == MediaType.MusicArtist);
        await _bed.MusicProvider.DidNotReceive().GetSimilarArtistsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetRows_ShouldOnlyShowTheNewReleasesOfArtistsPeopleListenTo_TheMostListenedFirst()
    {
        SetList(ListKind.Fresh, Album(1, 50), Album(2, 93), Album(3, 91), Album(4, 51), Album(5, 90), Album(6, 91));

        var rows = await GetRowsAsync(preferences: Only(DiscoveryRowKinds.MusicNewReleases));

        rows.Single().Items.Select(i => i.ExternalId).Should().Equal(
            [Id(5), Id(3), Id(6), Id(2)], "artists 50 and 51 are among the thousands nobody heard of");
    }

    [Test]
    public async Task GetRows_ShouldLeaveOutWhatTheServerHas_AndShowATitleOnce()
    {
        SetList(ListKind.TrendingAlbums, Album(1, 90), Album(2, 90), Album(3, 91), Album(4, 91), Album(8, 91));
        SetList(ListKind.Fresh, Album(1, 90), Album(5, 92), Album(6, 93), Album(7, 93));
        _bed.AddCatalogAlbum("Owned", Id(2));
        await _bed.SaveAsync();

        var rows = await GetRowsAsync(preferences: Only(DiscoveryRowKinds.MusicNewReleases, DiscoveryRowKinds.MusicTrendingAlbums));

        rows[0].Items.Select(i => i.ExternalId).Should().Equal(Id(1), Id(5), Id(6), Id(7));
        rows[1].Items.Select(i => i.ExternalId).Should().Equal([Id(3), Id(4), Id(8)], "album 1 already shows above, album 2 is on the server");
    }

    [Test]
    public async Task GetRows_ShouldDropARowTooShortToShow()
    {
        SetList(ListKind.TrendingAlbums, Album(1, 90), Album(2, 90));

        var rows = await GetRowsAsync();

        rows.Should().ContainSingle().Which.Kind.Should().Be(DiscoveryRowKinds.GenreShortcuts, "the genres hold no title");
    }

    [Test]
    public async Task GetRows_ShouldSuggestArtistsCloseToTheOnesTheAccountListensToTheMost()
    {
        AddListenedArtist(10, "Second", ownedAlbums: 1, weight: 0.4);
        AddListenedArtist(11, "First", ownedAlbums: 1, weight: 0.9);
        AddListenedArtist(12, "Third", ownedAlbums: 1, weight: 0.1);
        await _bed.SaveAsync();
        _bed.MusicProvider.GetSimilarArtistsAsync(Id(11), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([Artist(20), Artist(10), Artist(21), Artist(22)]));
        _bed.MusicProvider.GetSimilarArtistsAsync(Id(10), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([Artist(20), Artist(23), Artist(24), Artist(25)]));

        var rows = await GetRowsAsync(preferences: Only(DiscoveryRowKinds.MusicSimilarArtists));

        rows.Select(r => r.Subject).Should().Equal("First", "Second");
        rows[0].Items.Select(i => i.ExternalId).Should().Equal([Id(20), Id(21), Id(22)], "the server has artist 10");
        rows[1].Items.Select(i => i.ExternalId).Should().Equal(Id(23), Id(24), Id(25));
        await _bed.MusicProvider.DidNotReceive().GetSimilarArtistsAsync(Id(12), Arg.Any<CancellationToken>());
    }

    // Two artists listened to, each with artists close to it, a release of the first, and albums everybody listens to.
    private async Task SetListenedAndTrendingAsync()
    {
        AddListenedArtist(10, "First", ownedAlbums: 1, weight: 0.9);
        AddListenedArtist(11, "Second", ownedAlbums: 1, weight: 0.4);
        await _bed.SaveAsync();
        _bed.MusicProvider.GetSimilarArtistsAsync(Id(10), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([Artist(20), Artist(21), Artist(22)]));
        _bed.MusicProvider.GetSimilarArtistsAsync(Id(11), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalTitle>>([Artist(23), Artist(24), Artist(25)]));
        SetList(ListKind.Fresh, Album(1, 10), Album(2, 10), Album(3, 10));
        SetList(ListKind.TrendingAlbums, Album(4, 90), Album(5, 90), Album(6, 91));
    }

    [Test]
    public async Task GetRows_ShouldShowTheGeneralRowsBeforeTheOnesAboutTheAccount_WhenNothingWasChosen()
    {
        await SetListenedAndTrendingAsync();

        var rows = await GetRowsAsync();

        rows.Select(r => (r.Kind, r.Subject)).Should().Equal(
            (DiscoveryRowKinds.GenreShortcuts, null),
            (DiscoveryRowKinds.MusicTrendingAlbums, null),
            (DiscoveryRowKinds.MusicFromYourArtists, null),
            (DiscoveryRowKinds.MusicSimilarArtists, "First"),
            (DiscoveryRowKinds.MusicSimilarArtists, "Second"));
    }

    [Test]
    public async Task GetRows_ShouldAlternateThePersonalRowsNextToEachOther_InTheChosenOrder()
    {
        await SetListenedAndTrendingAsync();

        var rows = await GetRowsAsync(preferences: Only(
            DiscoveryRowKinds.MusicSimilarArtists, DiscoveryRowKinds.MusicFromYourArtists, DiscoveryRowKinds.MusicTrendingAlbums));

        rows.Select(r => (r.Kind, r.Subject)).Should().Equal(
            (DiscoveryRowKinds.MusicSimilarArtists, "First"),
            (DiscoveryRowKinds.MusicFromYourArtists, null),
            (DiscoveryRowKinds.MusicSimilarArtists, "Second"),
            (DiscoveryRowKinds.MusicTrendingAlbums, null));
    }

    [Test]
    public async Task GetRows_ShouldShowWhatTheArtistsOfTheAccountReleasedLately()
    {
        AddListenedArtist(10, "Mine", ownedAlbums: 1);
        await _bed.SaveAsync();
        SetList(
            ListKind.Fresh,
            Album(1, 10), Album(2, 99), Album(3, 10, MusicReleaseKinds.Single), Album(4, 10, MusicReleaseKinds.Ep), Album(5, 98));

        var rows = await GetRowsAsync(preferences: Only(DiscoveryRowKinds.MusicFromYourArtists));

        rows.Should().ContainSingle().Which.Items.Select(i => i.ExternalId).Should().Equal(Id(1), Id(3), Id(4));
    }

    [Test]
    public async Task GetRows_ShouldSuggestTheMissingStudioAlbums_OfArtistsTheServerHasSeveralAlbumsOf()
    {
        AddListenedArtist(10, "Complete me", ownedAlbums: 3, weight: 0.9);
        AddListenedArtist(11, "Too few", ownedAlbums: 2, weight: 0.8);
        AddListenedArtist(12, "Me too", ownedAlbums: 4, weight: 0.5);
        await _bed.SaveAsync();
        _bed.SetReleases(
            Id(10),
            Album(1, 10), Album(2, 10), Album(10000, 10), Album(3, 10, MusicReleaseKinds.Other), Album(4, 10, year: 2027));
        _bed.SetReleases(Id(12), Album(5, 12), Album(6, 12, MusicReleaseKinds.Single));

        var rows = await GetRowsAsync(preferences: Only(DiscoveryRowKinds.MusicGaps));

        var row = rows.Should().ContainSingle().Subject;
        row.Items.Select(i => i.ExternalId).Should().Equal(
            [Id(1), Id(5), Id(2)], "the first missing album of each artist, then the second; owned, live and announced albums are left out");
        row.Items.Select(i => i.Subtitle).Should().Equal("Complete me", "Me too", "Complete me");
        await _bed.MusicProvider.DidNotReceive().GetArtistReleasesAsync(Id(11), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetRows_ShouldAskNothing_WhenEveryMusicRowIsTurnedOff()
    {
        var rows = await GetRowsAsync(preferences: Only(DiscoveryRowKinds.Trending));

        rows.Should().BeEmpty();
        await _bed.MusicProvider.DidNotReceive().GetTrendingAlbumsAsync(Arg.Any<CancellationToken>());
        await _bed.MusicProvider.DidNotReceive().GetFreshReleasesAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task GetRows_ShouldHideWhatWasAskedFor_WhenTheAccountChoseSo()
    {
        SetList(ListKind.TrendingAlbums, Album(1, 90), Album(2, 90), Album(3, 91), Album(4, 91));
        _bed.AddRequest(MediaType.MusicAlbum, Id(1));
        await _bed.SaveAsync();

        var shown = await GetRowsAsync(preferences: Only(DiscoveryRowKinds.MusicTrendingAlbums));
        var hidden = await GetRowsAsync(preferences: Only(true, DiscoveryRowKinds.MusicTrendingAlbums));

        shown[0].Items.First().RequestStatus.Should().Be(MediaRequestStatus.Pending);
        hidden[0].Items.Select(i => i.ExternalId).Should().Equal(Id(2), Id(3), Id(4));
    }

    [Test]
    public async Task GetRows_ShouldShowNoMusic_WhenTheAccountOnlySeesRatedTitles()
    {
        SetList(ListKind.TrendingAlbums, Album(1, 90), Album(2, 90), Album(3, 91));

        var rows = await GetRowsAsync(new AgeRestrictionGate(new DateOnly(2015, 1, 1), HideUnratedTitles: true));

        rows.Should().BeEmpty("music has no certification, so even its genres would lead to an empty list");
    }

    [Test]
    public async Task Handle_ShouldRefuse_WhenDiscoverIsOff()
    {
        _bed.Settings = _bed.Settings with { DiscoverEnabled = false };
        var preferences = new DiscoveryPreferencesService(Substitute.For<IUserSettingsService>(), Substitute.For<IServerSettingsService>());
        var handler = new GetMusicDiscoveryRowsQueryHandler(_bed.CurrentUser, _bed.Access, _service, preferences);

        var act = () => handler.Handle(new GetMusicDiscoveryRowsQuery(), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Handle_ShouldFollowTheRowsTheAccountChose()
    {
        SetList(ListKind.TrendingAlbums, Album(1, 90), Album(2, 90), Album(3, 91));
        SetList(ListKind.TrendingArtists, Artist(90), Artist(91), Artist(92));
        var userSettings = Substitute.For<IUserSettingsService>();
        userSettings.GetAsync(_bed.UserId, UserSettingKeys.DiscoveryPreferences, Arg.Any<CancellationToken>())
            .Returns(JsonSerializer.Serialize(Only(DiscoveryRowKinds.MusicTrendingArtists, DiscoveryRowKinds.MusicTrendingAlbums)));
        var preferences = new DiscoveryPreferencesService(userSettings, Substitute.For<IServerSettingsService>());
        var handler = new GetMusicDiscoveryRowsQueryHandler(_bed.CurrentUser, _bed.Access, _service, preferences);

        var rows = await handler.Handle(new GetMusicDiscoveryRowsQuery(), CancellationToken.None);

        rows.Select(r => r.Kind).Should().Equal(DiscoveryRowKinds.MusicTrendingArtists, DiscoveryRowKinds.MusicTrendingAlbums);
    }

    [Test]
    public async Task GetRows_ShouldStartWithTheGenresOfTheProvider_TheOnesTheAccountListensToFirst()
    {
        var (_, trackIds) = _bed.Catalog.AddAlbum("Kind of Blue", genres: ["Jazz"]);
        _bed.Catalog.AddCompletedState(trackIds[0]);
        await _bed.SaveAsync();
        SetList(ListKind.TrendingAlbums, Album(1, 90), Album(2, 90), Album(3, 91));

        var rows = await GetRowsAsync(preferences: Only(DiscoveryRowKinds.GenreShortcuts, DiscoveryRowKinds.MusicTrendingAlbums));

        rows.Select(r => r.Kind).Should().Equal(DiscoveryRowKinds.GenreShortcuts, DiscoveryRowKinds.MusicTrendingAlbums);
        var genres = rows[0].Genres;
        genres.Should().HaveCount(DiscoveryGenreRowService.MaxGenres);
        genres[0].Should().Be(new ExternalGenreDto { Id = "jazz", Name = "Jazz" });
        genres.Skip(1).Select(g => g.Id).Should().Equal(
            MusicBrowseGenres.For("fr").Select(g => g.Id).Where(id => id != "jazz").Take(DiscoveryGenreRowService.MaxGenres - 1),
            "the other genres follow in the order of the list");
        rows[0].Items.Should().BeEmpty();
    }

    [Test]
    public async Task GetRows_ShouldPutTheGenresWhereTheAccountOrderedThem()
    {
        SetList(ListKind.TrendingAlbums, Album(1, 90), Album(2, 90), Album(3, 91));

        var rows = await GetRowsAsync(preferences: Only(DiscoveryRowKinds.MusicTrendingAlbums, DiscoveryRowKinds.GenreShortcuts));

        rows.Select(r => r.Kind).Should().Equal(DiscoveryRowKinds.MusicTrendingAlbums, DiscoveryRowKinds.GenreShortcuts);
    }
}
