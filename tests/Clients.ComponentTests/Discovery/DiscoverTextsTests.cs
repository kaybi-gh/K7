using System.Globalization;
using System.Resources;
using K7.Clients.Shared.UI.Pages.Discovery;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>
/// The texts of Discover that every account reads whatever kinds are suggested to it do not
/// name the kinds: a server can leave movies, series or music out of Discover.
/// </summary>
[TestFixture]
public class DiscoverTextsTests
{
    private static readonly string[] _kindWords = ["film", "série", "serie", "musique", "artiste", "album", "movie", "music", "artist"];

    private static string Read(Type page, string key, string culture)
    {
        var name = page.Assembly.GetManifestResourceNames()
            .Single(n => n.EndsWith($".Pages.Discovery.{page.Name}.resources", StringComparison.Ordinal));
        var manager = new ResourceManager(name[..^".resources".Length], page.Assembly);
        return manager.GetString(key, CultureInfo.GetCultureInfo(culture)) ?? throw new AssertionException($"{key} is missing");
    }

    [TestCase(typeof(DiscoverPage), "Subtitle", "fr")]
    [TestCase(typeof(DiscoverPage), "Subtitle", "en")]
    [TestCase(typeof(DiscoverPage), "SearchHint", "fr")]
    [TestCase(typeof(DiscoverPage), "SearchHint", "en")]
    public void Text_ShouldNotNameTheKindsOfMedia(Type page, string key, string culture)
    {
        var text = Read(page, key, culture).ToLowerInvariant();

        _kindWords.Should().NotContain(word => text.Contains(word, StringComparison.Ordinal), $"\"{text}\" must stay true with a kind left out");
    }

    /// <summary>
    /// The titles of a person read like on the page of a person of the catalog: the word covers
    /// their movies and their series alike.
    /// </summary>
    [TestCase("fr", "Filmographie")]
    [TestCase("en", "Filmography")]
    public void PersonTitles_ShouldBeCalledAFilmography(string culture, string expected) =>
        Read(typeof(ExternalPersonPage), "Filmography", culture).Should().Be(expected);
}
