using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.Interfaces;
using K7.Shared.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class CustomNavLayoutFieldsTests
{
    private const int Pages = 0;
    private const int Devices = 1;

    [Test]
    public void Pages_ShouldBeAddedAndRemoved_WhenTicked()
    {
        var model = new CustomNavLayoutEditModel { Enabled = true, Placement = CustomNavPlacement.Bar };
        using var ctx = Context();
        var cut = Render(ctx, model);

        Tick(cut, Pages, 2);
        Tick(cut, Pages, 0);

        model.ShowBarOnMySpace.Should().BeTrue();
        model.ShowBarOnHome.Should().BeFalse();
        model.ShowBarOnExplore.Should().BeTrue();
    }

    [Test]
    public void LastPage_ShouldStay_WhenUnticked()
    {
        var model = new CustomNavLayoutEditModel { Enabled = true, Placement = CustomNavPlacement.FeedRow };
        using var ctx = Context();
        var cut = Render(ctx, model);

        Tick(cut, Pages, 0);

        model.ShowRowOnHome.Should().BeTrue();
    }

    [TestCase(CustomNavPlacement.FeedRow, 3)]
    [TestCase(CustomNavPlacement.Bar, 2)]
    public void Devices_ShouldOfferThePhone_OnlyForTheRow(CustomNavPlacement placement, int expected)
    {
        using var ctx = Context();
        var cut = Render(ctx, new CustomNavLayoutEditModel { Enabled = true, Placement = placement });

        cut.FindAll("[role=listbox]")[Devices].QuerySelectorAll("[role=option]").Should().HaveCount(expected);
    }

    private static void Tick(IRenderedComponent<CustomNavLayoutFields> cut, int list, int option) =>
        cut.FindAll("[role=listbox]")[list].QuerySelectorAll("[role=option]")[option].Click();

    private static IRenderedComponent<CustomNavLayoutFields> Render(BunitContext ctx, CustomNavLayoutEditModel model) =>
        ctx.Render<CustomNavLayoutFields>(p => p
            .Add(c => c.Model, model)
            .Add(c => c.Groups, [])
            .Add(c => c.Description, "Description")
            .Add(c => c.EnabledLabel, "Enabled")
            .Add(c => c.ItemsEmpty, "Empty"));

    private static BunitContext Context()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        return ctx;
    }
}
