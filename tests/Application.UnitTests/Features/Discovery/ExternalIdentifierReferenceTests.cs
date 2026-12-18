using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class ExternalIdentifierReferenceTests
{
    private const string Mbid = "801b4b13-24d8-4293-94bd-21c5b4bc420e";

    [TestCase("tmdb:603", ExternalIdentifierSource.Tmdb, "603")]
    [TestCase(" TMDB: 0603 ", ExternalIdentifierSource.Tmdb, "603")]
    [TestCase("imdb:TT0133093", ExternalIdentifierSource.Imdb, "tt0133093")]
    [TestCase("https://www.imdb.com/title/tt0133093/?ref_=x", ExternalIdentifierSource.Imdb, "tt0133093")]
    [TestCase("https://m.imdb.com/fr/title/tt0133093", ExternalIdentifierSource.Imdb, "tt0133093")]
    public void TryParse_ShouldGiveMoviesAndSeries_WhenTheKindIsNotNamed(string query, ExternalIdentifierSource source, string id)
    {
        ExternalIdentifierReference.TryParse(query, out var reference).Should().BeTrue();

        reference.Source.Should().Be(source);
        reference.Id.Should().Be(id);
        reference.MediaTypes.Should().Equal(MediaType.Movie, MediaType.Serie);
    }

    [TestCase("https://www.themoviedb.org/movie/603-the-matrix?language=fr", "603", MediaType.Movie)]
    [TestCase("themoviedb.org/tv/1396", "1396", MediaType.Serie)]
    [TestCase("tvdb:81189", "81189", MediaType.Serie)]
    [TestCase($"https://musicbrainz.org/artist/{Mbid}", Mbid, MediaType.MusicArtist)]
    [TestCase($"https://beta.musicbrainz.org/artist/{Mbid}/relationships", Mbid, MediaType.MusicArtist)]
    [TestCase($"https://musicbrainz.org/release-group/{Mbid}", Mbid, MediaType.MusicAlbum)]
    public void TryParse_ShouldGiveOneKind_WhenTheQueryNamesIt(string query, string id, MediaType mediaType)
    {
        ExternalIdentifierReference.TryParse(query, out var reference).Should().BeTrue();

        reference.Id.Should().Be(id);
        reference.MediaTypes.Should().Equal(mediaType);
    }

    [TestCase("mbid")]
    [TestCase("musicbrainz")]
    [TestCase("lidarr")]
    public void TryParse_ShouldGiveArtistsAndAlbums_WhenTheIdentifierIsFromMusicBrainz(string prefix)
    {
        ExternalIdentifierReference.TryParse($"{prefix}:{Mbid.ToUpperInvariant()}", out var reference).Should().BeTrue();

        reference.IsMusic.Should().BeTrue();
        reference.Id.Should().Be(Mbid);
        reference.MediaTypes.Should().Equal(MediaType.MusicArtist, MediaType.MusicAlbum);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("1917")]
    [TestCase("tt0133093")]
    [TestCase(Mbid)]
    [TestCase("tmdb:")]
    [TestCase("tmdb:matrix")]
    [TestCase("tmdb:0")]
    [TestCase("mbid:603")]
    [TestCase("Mission: Impossible")]
    [TestCase("https://www.themoviedb.org/person/6384-keanu-reeves")]
    [TestCase("https://example.org/movie/603")]
    [TestCase("https://notthemoviedb.org/movie/603")]
    [TestCase($"https://musicbrainz.org/release/{Mbid}")]
    public void TryParse_ShouldBeFalse_WhenTheQueryIsAName(string? query) =>
        ExternalIdentifierReference.TryParse(query, out _).Should().BeFalse();
}
