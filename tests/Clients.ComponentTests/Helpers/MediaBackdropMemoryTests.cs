using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class MediaBackdropMemoryTests
{
    [Test]
    public void RememberEpisodePage_ShouldKeepThePictureOfTheEpisode_FromTheAddressOfItsPage()
    {
        var serieId = Guid.NewGuid().ToString();

        MediaBackdropMemory.RememberEpisodePage($"/series/{serieId}/seasons/2/episodes/5?from=home#top", "https://k7.test/still.jpg", "#123456");

        MediaBackdropMemory.FindEpisode(serieId, 2, 5).Should().Be("https://k7.test/still.jpg");
        MediaBackdropMemory.FindEpisodeColor(serieId, 2, 5).Should().Be("#123456");
        MediaBackdropMemory.FindEpisode(serieId, 2, 6).Should().BeNull();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("/movies/1")]
    [TestCase("/series/x/seasons/one/episodes/two")]
    public void RememberEpisodePage_ShouldDoNothing_WhenTheAddressIsNotAnEpisode(string? href)
    {
        var act = () => MediaBackdropMemory.RememberEpisodePage(href, "https://k7.test/still.jpg");

        act.Should().NotThrow();
    }
}
