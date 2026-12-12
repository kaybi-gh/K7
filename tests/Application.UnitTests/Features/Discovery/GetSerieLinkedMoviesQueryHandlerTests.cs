using K7.Server.Application.Features.Discovery.Queries.GetSerieLinkedMovies;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.Discovery;

/// <summary>The movies TheTVDB lists among the specials of a series, on its page.</summary>
[TestFixture]
public class GetSerieLinkedMoviesQueryHandlerTests
{
    private DiscoveryTestBed _bed = null!;
    private IPlaybackBookmarkService _bookmarks = null!;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _bookmarks = Substitute.For<IPlaybackBookmarkService>();
        _bookmarks.GetItemBookmarksAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, ItemPlaybackBookmark>());
    }

    [TearDown]
    public void TearDown() => _bed.Dispose();

    private GetSerieLinkedMoviesQueryHandler Create() =>
        new(_bed.Context, _bed.CurrentUser, _bed.AccessFilter, _bed.Access, _bed.ExternalCatalog, _bed.States, _bookmarks);

    [Test]
    public async Task Handle_ShouldGiveTheWatchStateOfTheMoviesTheServerHas()
    {
        var (serieId, _) = _bed.AddCatalogSerie("One Piece", "37854", (1, 3));
        var red = _bed.AddCatalogMovie("One Piece Film Red", "900667");
        _bed.AddTitle(MediaType.Movie, "900667", "One Piece Film Red");
        _bed.AddTitle(MediaType.Movie, "568012", "One Piece Stampede");
        _bed.Context.SerieLinkedMovies.Add(new SerieLinkedMovie { SerieId = serieId, TmdbMovieId = "900667", SpecialEpisodeNumber = 46 });
        _bed.Context.SerieLinkedMovies.Add(new SerieLinkedMovie { SerieId = serieId, TmdbMovieId = "568012", SpecialEpisodeNumber = 38 });
        _bed.Context.UserMediaStates.Add(new UserMediaState { UserId = _bed.UserId, MediaId = red, IsCompleted = true, PlayCount = 1 });
        await _bed.SaveAsync();

        var movies = await Create().Handle(new GetSerieLinkedMoviesQuery(serieId), CancellationToken.None);

        var shown = movies.Single(m => m.ExternalId == "900667");
        shown.CatalogMediaId.Should().Be(red);
        shown.CatalogUserState.Should().NotBeNull();
        shown.CatalogUserState!.IsCompleted.Should().BeTrue();
        movies.Where(m => m.ExternalId == "568012").Should().ContainSingle()
            .Which.CatalogUserState.Should().BeNull();
    }
}
