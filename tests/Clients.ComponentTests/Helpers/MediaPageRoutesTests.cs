using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Enums;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class MediaPageRoutesTests
{
    [TestCase("movies/42", MediaPageKind.Movie)]
    [TestCase("/Movies/42/", MediaPageKind.Movie)]
    [TestCase("series/42", MediaPageKind.Series)]
    [TestCase("series/42/seasons/1", MediaPageKind.Season)]
    [TestCase("series/42/seasons/1/episodes/3", MediaPageKind.Episode)]
    [TestCase("persons/42", MediaPageKind.Person)]
    [TestCase("discover/movies/603", MediaPageKind.Movie)]
    [TestCase("discover/Series/95396", MediaPageKind.Series)]
    [TestCase("music/artists/42", MediaPageKind.Artist)]
    [TestCase("Music/Artists/42/", MediaPageKind.Artist)]
    [TestCase("discover/artists/056e4f3e", MediaPageKind.Artist)]
    [TestCase("discover/persons/137427", MediaPageKind.Person)]
    public void KindOf_ShouldTellTheKindOfAMediaPage(string path, MediaPageKind expected)
    {
        MediaPageRoutes.KindOf(path).Should().Be(expected);
    }

    [TestCase("")]
    [TestCase("movies")]
    [TestCase("series/42/seasons")]
    [TestCase("settings/interface/media-pages")]
    [TestCase("movies/42/extra")]
    [TestCase("discover")]
    [TestCase("music/artists")]
    [TestCase("music/albums/42")]
    [TestCase("discover/albums/42")]
    [TestCase("discover/album/1")]
    [TestCase("discover/movie/603")]
    [TestCase("discover/movies/603/extra")]
    public void KindOf_ShouldBeNull_ForAnyOtherPage(string path)
    {
        MediaPageRoutes.KindOf(path).Should().BeNull();
    }
}
