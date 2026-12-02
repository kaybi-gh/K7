using System.Text.Json;
using K7.Shared.Dtos;

namespace K7.Server.Application.UnitTests.Json;

[TestFixture]
public class ServerFeatureFlagsDtoSerializationTests
{
    [Test]
    public void Deserialize_ShouldEnableMediaLinkPreviews_WhenStoredJsonOmitsProperty()
    {
        var flags = JsonSerializer.Deserialize<ServerFeatureFlagsDto>(
            """{"FederationEnabled":true,"FederationInvitationsEnabled":false}""");

        flags.Should().NotBeNull();
        flags!.MediaLinkPreviewsEnabled.Should().BeTrue();
        flags.FederationEnabled.Should().BeTrue();
        flags.FederationInvitationsEnabled.Should().BeFalse();
    }

    [Test]
    public void Deserialize_ShouldKeepMediaLinkPreviewsOff_WhenStoredFalse()
    {
        var flags = JsonSerializer.Deserialize<ServerFeatureFlagsDto>(
            """{"FederationEnabled":false,"FederationInvitationsEnabled":true,"MediaLinkPreviewsEnabled":false}""");

        flags.Should().NotBeNull();
        flags!.MediaLinkPreviewsEnabled.Should().BeFalse();
    }

    [Test]
    public void WithFederationFields_ShouldPreserveMediaLinkPreviews_WhenTheyWereOptedOut()
    {
        var current = new ServerFeatureFlagsDto
        {
            FederationEnabled = false,
            FederationInvitationsEnabled = true,
            MediaLinkPreviewsEnabled = false
        };

        var saved = current with
        {
            FederationEnabled = true,
            FederationInvitationsEnabled = false
        };

        saved.MediaLinkPreviewsEnabled.Should().BeFalse();
        saved.FederationEnabled.Should().BeTrue();
        saved.FederationInvitationsEnabled.Should().BeFalse();
    }

    [Test]
    public void WithMediaLinkPreviews_ShouldPreserveFederationFields()
    {
        var current = new ServerFeatureFlagsDto
        {
            FederationEnabled = true,
            FederationInvitationsEnabled = false,
            MediaLinkPreviewsEnabled = true
        };

        var saved = current with { MediaLinkPreviewsEnabled = false };

        saved.MediaLinkPreviewsEnabled.Should().BeFalse();
        saved.FederationEnabled.Should().BeTrue();
        saved.FederationInvitationsEnabled.Should().BeFalse();
    }

    [Test]
    public void Deserialize_ShouldShowEverythingInLinkPreviews_WhenStoredBeforeTheSettingsExisted()
    {
        var flags = JsonSerializer.Deserialize<ServerFeatureFlagsDto>(
            """{"FederationEnabled":false,"MediaLinkPreviewsEnabled":true,"PublicSharesEnabled":true}""");

        flags.Should().NotBeNull();
        flags!.ShareLinkPreviewsEnabled.Should().BeTrue();
        flags.LinkPreviewShowsArtwork.Should().BeTrue();
        flags.LinkPreviewShowsTitle.Should().BeTrue();
        flags.LinkPreviewShowsDescription.Should().BeTrue();
    }

    [Test]
    public void WithLinkPreviewContentSettings_ShouldWithholdEverything_WhenLinkPreviewsWereOff()
    {
        var flags = new ServerFeatureFlagsDto { MediaLinkPreviewsEnabled = false, PublicSharesEnabled = true }
            .WithLinkPreviewContentSettings();

        flags.Should().Be(new ServerFeatureFlagsDto
        {
            PublicSharesEnabled = true,
            LinkPreviewShowsArtwork = false,
            LinkPreviewShowsTitle = false,
            LinkPreviewShowsDescription = false
        });
    }

    [Test]
    public void WithLinkPreviewContentSettings_ShouldChangeNothing_WhenLinkPreviewsAreOn()
    {
        var flags = new ServerFeatureFlagsDto { LinkPreviewShowsTitle = false };

        flags.WithLinkPreviewContentSettings().Should().Be(flags);
    }

    [Test]
    public void NewDto_ShouldEnableMediaLinkPreviews_ByDefault()
    {
        new ServerFeatureFlagsDto().MediaLinkPreviewsEnabled.Should().BeTrue();
    }
}
