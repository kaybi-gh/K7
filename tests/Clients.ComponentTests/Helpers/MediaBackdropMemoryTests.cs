using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class MediaBackdropMemoryTests
{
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
    public void Remember_ShouldForgetTheOldest_WhenFull()
    {
        var first = Guid.NewGuid().ToString();
        MediaBackdropMemory.Remember(first, "https://img.test/first.jpg");

        for (var i = 0; i < MediaBackdropMemory.Capacity; i++)
            MediaBackdropMemory.Remember(Guid.NewGuid().ToString(), "https://img.test/other.jpg");

        MediaBackdropMemory.Find(first).Should().BeNull();
    }
}
