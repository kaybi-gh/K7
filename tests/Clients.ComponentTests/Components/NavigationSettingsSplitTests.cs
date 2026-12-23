using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class NavigationSettingsSplitTests
{
    [Test]
    public void Index_ShouldListTheSameSubPagesInTheSameOrder_ForPersonalSettingsAndServerDefaults()
    {
        var personal = SubPages(admin: false);

        SubPages(admin: true).Should().Equal(personal);
        personal.Should().Equal(
            NavigationSettingsSections.Explore,
            NavigationSettingsSections.MySpace,
            NavigationSettingsSections.Shortcuts);
    }

    private static List<string> SubPages(bool admin)
    {
        using var ctx = new BunitContext();
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());

        var cut = ctx.Render<NavigationSettingsSplit>(p => p
            .Add(c => c.Section, NavigationSettingsSections.Explore)
            .Add(c => c.Admin, admin)
            .AddChildContent("<span>form</span>"));

        var basePath = admin ? NavigationSettingsSections.AdminBasePath : NavigationSettingsSections.SettingsBasePath;
        return [.. cut.FindAll(".k7-settings-nav-item")
            .Select(item => item.GetAttribute("href")!)
            .Select(href => href[(basePath.Length + 1)..])];
    }
}
