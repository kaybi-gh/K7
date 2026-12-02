using K7.Clients.Shared.Helpers;
using K7.Shared.Interfaces;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class SharePathsTests
{
    private static readonly Guid ShareId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid MediaId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    [Test]
    public void Link_ShouldPutTheShareIdInThePathAndTheTokenInTheFragment()
    {
        SharePaths.Link(ShareId, "token").Should().Be($"/share/{ShareId}#token");
    }

    [Test]
    public void Media_ShouldKeepTheTokenInTheFragment_WhenOneIsKnown()
    {
        SharePaths.Media(ShareId, MediaId, "token").Should().Be($"/share/{ShareId}/m/{MediaId}#token");
    }

    [Test]
    public void Media_ShouldHaveNoFragment_WhenTokenIsUnknown()
    {
        SharePaths.Media(ShareId, MediaId).Should().Be($"/share/{ShareId}/m/{MediaId}");
        SharePaths.Media(ShareId, MediaId, "").Should().Be($"/share/{ShareId}/m/{MediaId}");
    }

    [Test]
    public void Build_ShouldPointAtTheServer_WhenItsAddressIsKnown()
    {
        var server = Substitute.For<IK7ServerService>();
        server.GetAbsoluteUri(Arg.Any<string?>())
            .Returns(call => new Uri(new Uri("https://k7.example.org/"), call.Arg<string?>()!));

        ShareLinkBuilder.Build(server, ShareId, "token")
            .Should().Be($"https://k7.example.org/share/{ShareId}#token");
    }
}
