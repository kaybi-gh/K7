using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Pages;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>The rows of the Discover page of the account, at <c>/settings/interface/discover</c>.</summary>
[TestFixture]
public class SettingsDiscoverPageTests
{
    private IDiscoveryService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService();
        _service.GetDiscoveryPreferencesAsync(Arg.Any<CancellationToken>()).Returns(_ => DiscoveryPreferencesRules.Normalize(null));
    }

    private BunitContext CreateContext()
    {
        var ctx = DiscoveryTestSetup.CreateContext(_service);
        ctx.Services.AddSingleton(Substitute.For<IUserAdminService>());
        return ctx;
    }

    [Test]
    public void Rows_ShouldOfferATabPerKindTheServerSuggestsToTheAccount()
    {
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            SerieDiscoverEnabled = true,
            MusicDiscoverEnabled = true
        });
        using var ctx = CreateContext();

        var cut = ctx.Render<SettingsDiscoverPage>();

        cut.WaitForAssertion(() => cut.FindAll(".discovery-rows-editor .k7-button-group-item")
            .Select(item => item.TextContent.Trim()).Should().Equal("Series", "Music"));
        cut.Find("[data-testid='discovery-rows-series']");
    }

    [Test]
    public void Rows_ShouldOfferNoTabs_WhenTheAccountIsSuggestedOneKind()
    {
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = true,
            MusicDiscoverEnabled = true
        });
        using var ctx = CreateContext();

        var cut = ctx.Render<SettingsDiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discovery-rows-music']"));
        cut.FindAll(".discovery-rows-editor .k7-button-group").Should().BeEmpty();
        cut.FindAll(".discovery-content-editor").Should().ContainSingle("the languages and the hidden titles stay global");
    }
}
