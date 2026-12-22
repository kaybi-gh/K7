using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class InterfaceSettingsSplitTests
{
    [Test]
    public void Index_ShouldListTheSameSubPagesInTheSameOrder_ForPersonalSettingsAndServerDefaults()
    {
        var personal = SubPages(admin: false, InterfaceSettingsSections.SettingsBasePath);
        var server = SubPages(admin: true, InterfaceSettingsSections.AdminBasePath);

        server.Should().Equal(personal);
        personal.Should().Equal(
            InterfaceSettingsSections.Appearance,
            InterfaceSettingsSections.Home,
            InterfaceSettingsSections.Discover,
            InterfaceSettingsSections.MediaPages,
            InterfaceSettingsSections.Cards,
            InterfaceSettingsSections.AudioPlayer,
            InterfaceSettingsSections.VideoPlayer);
    }

    [Test]
    public void Index_ShouldHaveNoEntryForThemeSongs()
    {
        // They are a second panel of the media pages, on both sides.
        SubPages(admin: true, InterfaceSettingsSections.AdminBasePath)
            .Should().NotContain(InterfaceSettingsSections.ThemeSongs);
    }

    [Test]
    public void Index_ShouldHaveNoDiscoverEntry_WhenThePageIsOffForTheAccount()
    {
        SubPages(admin: false, InterfaceSettingsSections.SettingsBasePath, discover: false)
            .Should().NotContain(InterfaceSettingsSections.Discover).And.Contain(InterfaceSettingsSections.Home);

        // The default of the server can be prepared before the page is turned on.
        SubPages(admin: true, InterfaceSettingsSections.AdminBasePath, discover: false)
            .Should().Contain(InterfaceSettingsSections.Discover);
    }

    [Test]
    public void Index_ShouldOnlyOfferTheLook_WhenTheAccountIsAGuest()
    {
        SubPages(admin: false, InterfaceSettingsSections.SettingsBasePath, role: Roles.Guest).Should().Equal(
            InterfaceSettingsSections.Appearance,
            InterfaceSettingsSections.MediaPages,
            InterfaceSettingsSections.Cards,
            InterfaceSettingsSections.AudioPlayer,
            InterfaceSettingsSections.VideoPlayer);
    }

    private static List<string> SubPages(bool admin, string basePath, bool discover = true, string role = Roles.User)
    {
        using var ctx = new BunitContext();
        ctx.Services.AddLocalization();
        var access = Substitute.For<IFeatureAccessService>();
        access.GetRoleAsync().Returns(role);
        ctx.Services.AddSingleton(access);
        var discovery = Substitute.For<IDiscoveryService>();
        discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns(new DiscoveryAvailabilityDto { DiscoverEnabled = discover, DiscoverAllowed = discover });
        ctx.Services.AddSingleton(discovery);
        var cut = ctx.Render<InterfaceSettingsSplit>(p => p
            .Add(c => c.Section, InterfaceSettingsSections.Appearance)
            .Add(c => c.Admin, admin)
            .AddChildContent("<span>form</span>"));

        return [.. cut.FindAll(".k7-settings-nav-item")
            .Select(item => item.GetAttribute("href")!)
            .Select(href => href[(basePath.Length + 1)..])];
    }
}
