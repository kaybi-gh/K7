namespace K7.Server.Application.UnitTests.Features.Recommendations;

[TestFixture]
public class TasteProfileRecommendationSourceTests
{
    private RecommendationTestBed _bed = null!;

    [SetUp]
    public void SetUp() => _bed = new RecommendationTestBed();

    [TearDown]
    public void TearDown() => _bed.Dispose();

    [Test]
    public async Task GetCandidatesAsync_ShouldNotProposeMovies_WhenTheGenreIsOnlyPlayedInMusic()
    {
        var (_, trackIds) = _bed.AddAlbum("Played album", genres: ["Rock"]);
        _bed.AddCompletedState(trackIds[0], playCount: 5);
        var (otherAlbumId, _) = _bed.AddAlbum("Other album", genres: ["Rock"]);
        var movieId = _bed.AddMovie("Rock movie", ["Rock"]);
        await _bed.SaveAsync();

        var candidates = await _bed.TasteSource.GetCandidatesAsync(_bed.UserId);

        candidates.Select(c => c.MediaId).Should().Contain(otherAlbumId).And.NotContain(movieId);
    }

    [Test]
    public async Task GetSignatureGenreAsync_ShouldSumVideoAndMusic_WhenAGenreIsFollowedInBoth()
    {
        // Two movies and one album: neither side alone reaches the three titles a row needs.
        _bed.AddCompletedState(_bed.AddMovie("First", ["Rock"]));
        _bed.AddCompletedState(_bed.AddMovie("Second", ["Rock"]));
        var (_, trackIds) = _bed.AddAlbum("Album", genres: ["Rock"]);
        _bed.AddCompletedState(trackIds[0], playCount: 3);
        _bed.AddMovie("Unrelated", ["Drama"]);
        await _bed.SaveAsync();

        var genre = await _bed.TasteSource.GetSignatureGenreAsync(_bed.UserId);

        genre.Should().NotBeNull();
        genre!.DisplayName.Should().Be("Rock");
        genre.TagId.Should().Be(_bed.TagId(K7.Server.Domain.Enums.MetadataTagKind.Genre, "Rock"));
    }

    [Test]
    public async Task GetCandidatesAsync_ShouldNotProposeAlbums_WhenTheGenreIsOnlyWatchedInVideo()
    {
        _bed.AddCompletedState(_bed.AddMovie("Watched movie", ["Rock"]));
        var otherMovieId = _bed.AddMovie("Other movie", ["Rock"]);
        var (albumId, _) = _bed.AddAlbum("Rock album", genres: ["Rock"]);
        await _bed.SaveAsync();

        var candidates = await _bed.TasteSource.GetCandidatesAsync(_bed.UserId);

        candidates.Select(c => c.MediaId).Should().Contain(otherMovieId).And.NotContain(albumId);
    }
}
