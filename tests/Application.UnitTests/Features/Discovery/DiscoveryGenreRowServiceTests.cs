using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class DiscoveryGenreRowServiceTests
{
    private static readonly IReadOnlyList<ExternalGenre> _movieGenres =
    [
        new("28", "Action"),
        new("12", "Aventure"),
        new("16", "Animation"),
        new("35", "Comédie"),
        new("80", "Crime"),
        new("99", "Documentaire"),
        new("18", "Drame"),
        new("10751", "Familial"),
        new("14", "Fantastique"),
        new("36", "Histoire"),
        new("27", "Horreur"),
        new("10402", "Musique"),
        new("9648", "Mystère"),
        new("878", "Science-Fiction")
    ];

    private DiscoveryTestBed _bed = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _bed.Provider.GetGenresAsync(MediaType.Movie, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(_movieGenres));
        _bed.Provider.GetGenresAsync(MediaType.Serie, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalGenre>>(
            [
                new("10759", "Action & Adventure"),
                new("18", "Drame"),
                new("10765", "Science-Fiction & Fantastique")
            ]));
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private Task<DiscoveryRowDto?> GetRowAsync(MediaType mediaType, AgeRestrictionGate? ageGate = null) =>
        _bed.GenreRows.GetRowAsync(_bed.UserId, mediaType, ageGate);

    private void Watch(Guid mediaId, int daysAgo) =>
        _bed.Catalog.AddCompletedState(mediaId, lastInteractedAt: DateTime.UtcNow.AddDays(-daysAgo));

    [Test]
    public async Task GetRow_ShouldListTheGenresOfTheProvider_InItsOrder_WhenTheAccountWatchedNothing()
    {
        var row = await GetRowAsync(MediaType.Movie);

        row!.Kind.Should().Be(DiscoveryRowKinds.GenreShortcuts);
        row.Items.Should().BeEmpty();
        row.Genres.Select(g => g.Id).Should().Equal(_movieGenres.Take(DiscoveryGenreRowService.MaxGenres).Select(g => g.Id));
    }

    [Test]
    public async Task GetRow_ShouldPutTheGenresTheAccountWatchedLatelyFirst_TheMostWatchedFirst()
    {
        Watch(_bed.Catalog.AddMovie("Alien", ["Horreur", "Science-Fiction"]), daysAgo: 1);
        Watch(_bed.Catalog.AddMovie("The Thing", ["Horreur"]), daysAgo: 3);
        Watch(_bed.Catalog.AddMovie("Heat", ["Crime"]), daysAgo: 2);
        _bed.Catalog.AddMovie("Never played", ["Documentaire"]);
        await _bed.SaveAsync();

        var row = await GetRowAsync(MediaType.Movie);

        row!.Genres.Select(g => g.Name).Should().StartWith(["Horreur", "Science-Fiction", "Crime", "Action", "Aventure"]);
        row.Genres.Should().HaveCount(DiscoveryGenreRowService.MaxGenres);
        row.Genres.Select(g => g.Id).Should().OnlyHaveUniqueItems();
    }

    [Test]
    public async Task GetRow_ShouldCountTheEpisodesForTheirSeries_AndLeaveTheMoviesOut()
    {
        var (_, episodes) = _bed.Catalog.AddSerie("Severance", episodes: 2, genres: ["Science-Fiction & Fantastique"]);
        Watch(episodes[0], daysAgo: 2);
        Watch(episodes[1], daysAgo: 1);
        Watch(_bed.Catalog.AddMovie("Heat", ["Drame"]), daysAgo: 1);
        await _bed.SaveAsync();

        var row = await GetRowAsync(MediaType.Serie);

        row!.Genres.Select(g => g.Id).Should().Equal("10765", "10759", "18");
    }

    [Test]
    public async Task GetRow_ShouldBeLeftOut_WhenTheProviderGivesNoGenre()
    {
        _bed.Provider.GetGenresAsync(MediaType.Movie, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<IReadOnlyList<ExternalGenre>>(new HttpRequestException("unreachable")));

        (await GetRowAsync(MediaType.Movie)).Should().BeNull();
    }

    [Test]
    public async Task GetRow_ShouldGiveNoAlbumGenre_WhenTheAccountOnlySeesRatedTitles()
    {
        (await GetRowAsync(MediaType.MusicAlbum, new AgeRestrictionGate(new DateOnly(2015, 1, 1), HideUnratedTitles: true)))
            .Should().BeNull("an album has no certification: the Browse view would list nothing");
        (await GetRowAsync(MediaType.MusicAlbum, new AgeRestrictionGate(new DateOnly(2015, 1, 1), HideUnratedTitles: false)))
            .Should().NotBeNull();
    }

    [Test]
    public void Order_ShouldMatchACatalogGenre_WhateverTheCaseTheAccentsAndTheDashes()
    {
        IReadOnlyList<ExternalGenre> genres =
        [
            new("rock", "Rock"),
            new("hip hop", "Hip-hop"),
            new("electronic", "Électronique")
        ];

        var ordered = DiscoveryGenreRowService.Order(["electronique", "Hip Hop", "Unknown", "ELECTRONIC"], genres, 12);

        ordered.Select(g => g.Id).Should().Equal("electronic", "hip hop", "rock");
    }

    [Test]
    public void Order_ShouldStopAtTheMaximum()
    {
        DiscoveryGenreRowService.Order(["Horreur"], _movieGenres, 3).Select(g => g.Name)
            .Should().Equal("Horreur", "Action", "Aventure");
    }
}
