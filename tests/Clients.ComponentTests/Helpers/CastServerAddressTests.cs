using K7.Clients.Shared.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class CastServerAddressTests
{
    [TestCase("http://localhost:5000/")]
    [TestCase("https://LOCALHOST/")]
    [TestCase("http://127.0.0.1:5000/")]
    [TestCase("http://[::1]:5000/")]
    [TestCase("https://k7.localhost/")]
    [TestCase("file:///data/k7/")]
    public void IsReachableByReceiver_ShouldBeFalse_WhenAddressIsLoopbackOrNotHttp(string url)
    {
        CastServerAddress.IsReachableByReceiver(new Uri(url)).Should().BeFalse();
    }

    [TestCase("http://192.168.1.20:5000/")]
    [TestCase("https://k7.example.com/")]
    [TestCase("http://nas.local:8080/")]
    public void IsReachableByReceiver_ShouldBeTrue_WhenAddressIsOnTheNetwork(string url)
    {
        CastServerAddress.IsReachableByReceiver(new Uri(url)).Should().BeTrue();
    }

    [Test]
    public void IsReachableByReceiver_ShouldBeFalse_WhenServerAddressIsUnknown()
    {
        CastServerAddress.IsReachableByReceiver((Uri?)null).Should().BeFalse();
    }
}
