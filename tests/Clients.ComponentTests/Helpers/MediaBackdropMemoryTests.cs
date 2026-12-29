using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class MediaBackdropMemoryTests
{
    [Test]
    public void FindEpisode_ShouldReturnThePictureOfThatEpisodeOnly()
    {
        var serie = Guid.NewGuid().ToString();
        MediaBackdropMemory.RememberEpisode(serie, 1, 2, "https://img.test/s1e2.jpg");

        MediaBackdropMemory.FindEpisode(serie, 1, 2).Should().Be("https://img.test/s1e2.jpg");
        MediaBackdropMemory.FindEpisode(serie, 1, 3).Should().BeNull();
        MediaBackdropMemory.Find(serie).Should().BeNull();
        MediaBackdropMemory.Contains("https://img.test/s1e2.jpg").Should().BeTrue();
        MediaBackdropMemory.Contains(null).Should().BeFalse();
    }

    [Test]
    public void Find_ShouldReturnTheLastUrl_WhenAMediaWasRemembered()
    {
        var id = Guid.NewGuid();

        MediaBackdropMemory.Remember(id.ToString(), "https://img.test/old.jpg");
        MediaBackdropMemory.Remember(id.ToString("N"), "https://img.test/new.jpg");

        MediaBackdropMemory.Find(id.ToString()).Should().Be("https://img.test/new.jpg");
    }

    [Test]
    public void Find_ShouldReturnNull_WhenTheMediaIsUnknownOrHasNoBackdrop()
    {
        var id = Guid.NewGuid().ToString();
        MediaBackdropMemory.Remember(id, null);

        MediaBackdropMemory.Find(id).Should().BeNull();
        MediaBackdropMemory.Find("not-an-id").Should().BeNull();
    }

    [Test]
    public void FindColor_ShouldReturnTheColorOfTheLastPicture()
    {
        var id = Guid.NewGuid().ToString();
        MediaBackdropMemory.Remember(id, "https://img.test/old.jpg", "1,2,3");
        MediaBackdropMemory.Remember(id, "https://img.test/new.jpg", "120,40,20");
        MediaBackdropMemory.RememberEpisode(id, 1, 2, "https://img.test/s1e2.jpg", "4,5,6");

        MediaBackdropMemory.FindColor(id).Should().Be("120,40,20");
        MediaBackdropMemory.FindEpisodeColor(id, 1, 2).Should().Be("4,5,6");
        MediaBackdropMemory.FindEpisodeColor(id, 1, 3).Should().BeNull();
        MediaBackdropMemory.FindColor(Guid.NewGuid().ToString()).Should().BeNull();
    }

    [Test]
    public void Remember_ShouldForgetTheOldest_WhenFull()
    {
        var first = Guid.NewGuid().ToString();
        MediaBackdropMemory.Remember(first, "https://img.test/first.jpg");

        for (var i = 0; i < MediaBackdropMemory.Capacity; i++)
            MediaBackdropMemory.Remember(Guid.NewGuid().ToString(), "https://img.test/other.jpg");

        MediaBackdropMemory.Find(first).Should().BeNull();
    }
}
