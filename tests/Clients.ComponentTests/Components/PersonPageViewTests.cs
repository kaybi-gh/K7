using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class PersonPageViewTests
{
    private static BunitContext CreateContext() => DiscoveryTestSetup.CreateContext(Substitute.For<IDiscoveryService>());

    [Test]
    public void View_ShouldShowTheSkeleton_WhileThePersonIsRead()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<PersonPageView>(parameters => parameters.Add(view => view.Loading, true).Add(view => view.Name, "Agnes Varda"));

        cut.FindAll(".person-name").Should().BeEmpty();
        cut.FindAll("[data-testid='person-missing']").Should().BeEmpty();
    }

    [Test]
    public void View_ShouldShowWhatThePageGives_WhenThereIsNoSuchPerson()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<PersonPageView>(parameters => parameters
            .Add(view => view.Missing, true)
            .Add(view => view.MissingContent, "<p class=\"nobody\">Nobody</p>"));

        cut.Find("[data-testid='person-missing'] .nobody").TextContent.Should().Be("Nobody");
        cut.FindAll(".person-name").Should().BeEmpty();
    }

    [Test]
    public void View_ShouldNameThePersonInTheHeadingOfThePage_WithTheirFacts()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<PersonPageView>(parameters => parameters
            .Add(view => view.Name, "Agnes Varda")
            .Add(view => view.Birthday, new DateOnly(1928, 5, 30))
            .Add(view => view.BirthPlace, "Ixelles")
            .Add(view => view.Note, "Not here")
            .Add(view => view.NoteTestId, "note"));

        cut.Find("h1.person-name").TextContent.Should().Be("Agnes Varda");
        cut.Markup.Should().Contain("Ixelles").And.Contain("YearsOld");
        cut.Find("[data-testid='note']").TextContent.Should().Contain("Not here");
    }

    [Test]
    public void View_ShouldNotGiveAnAge_WhenThePersonDied()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<PersonPageView>(parameters => parameters
            .Add(view => view.Name, "Agnes Varda")
            .Add(view => view.Birthday, new DateOnly(1928, 5, 30))
            .Add(view => view.Deathday, new DateOnly(2019, 3, 29)));

        cut.Markup.Should().NotContain("YearsOld");
        cut.FindAll(".person-meta-item").Should().HaveCount(2);
    }

    [Test]
    public void View_ShouldOpenTheWholeBiography_WhenItIsClickedOrEntered()
    {
        using var ctx = CreateContext();
        var dialogs = ctx.Services.GetRequiredService<IK7DialogService>();

        var cut = ctx.Render<PersonPageView>(parameters => parameters
            .Add(view => view.Name, "Agnes Varda")
            .Add(view => view.Biography, "A long life of films."));

        cut.Find("[data-testid='person-bio']").Click();
        cut.Find("[data-testid='person-bio']").KeyDown("Enter");
        cut.Find("[data-testid='person-bio']").KeyDown("Tab");

        dialogs.Received(2).ShowAsync<OverviewDialog>(
            "Agnes Varda",
            Arg.Is<K7DialogParameters>(given => (string?)given["ContentText"] == "A long life of films."),
            Arg.Any<K7DialogOptions>());
    }

    [Test]
    public void View_ShouldGiveTheFocusToTheButtonsOfThePage_WhenThereIsNoBiography()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<PersonPageView>(parameters => parameters
            .Add(view => view.Name, "Agnes Varda")
            .Add(view => view.HasHeroActions, true)
            .Add(view => view.HeroActions, "<button class=\"go\" data-initial-focus>Go</button>")
            .Add(view => view.HasBelowContent, true)
            .Add(view => view.ChildContent, "<div class=\"rows\">Rows</div>"));

        cut.Find("[data-tv-scroll-zone='actions'] .go").Should().NotBeNull();
        cut.FindAll(".person-hero-actions").Should().BeEmpty("the back button does not take the focus when the page has its own buttons");
        cut.Find("[data-tv-scroll-zone='below'] .rows").TextContent.Should().Be("Rows");
        ctx.Services.GetRequiredService<ISpatialNavService>().Received(1).FocusFirstAsync("[data-initial-focus]");
    }
}
