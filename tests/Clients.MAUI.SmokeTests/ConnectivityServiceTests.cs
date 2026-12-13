using K7.Clients.MAUI.Services;
using Microsoft.Maui.Networking;

namespace K7.Clients.MAUI.SmokeTests;

[TestFixture]
public class ConnectivityServiceTests
{
    [TestCase(NetworkAccess.Internet)]
    [TestCase(NetworkAccess.Local)]
    [TestCase(NetworkAccess.ConstrainedInternet)]
    [TestCase(NetworkAccess.Unknown)]
    public void IsOnlineAccess_ShouldReturnTrue_WhenNetworkIsAvailable(NetworkAccess access)
    {
        ConnectivityService.IsOnlineAccess(access).Should().BeTrue();
    }

    [Test]
    public void IsOnlineAccess_ShouldReturnFalse_WhenNetworkIsNone()
    {
        ConnectivityService.IsOnlineAccess(NetworkAccess.None).Should().BeFalse();
    }
}
