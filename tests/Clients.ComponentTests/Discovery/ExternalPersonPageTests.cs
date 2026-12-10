using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Pages.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

[TestFixture]
public class ExternalPersonPageTests
{
    private const string PersonId = "137427";

    private IDiscoveryService _service = null!;

    [SetUp]
    public void SetUp() => _service = DiscoveryTestSetup.CreateService();

    private BunitContext CreateContext() => DiscoveryTestSetup.CreateContext(_service);

    private static ExternalPersonDto Person(
        string? biography = "Born in Quebec.", Guid? catalogPersonId = null, params ExternalTitleDto[] titles) =>
        new()
        {
            ExternalId = PersonId,
            Name = "Denis Villeneuve",
            Biography = biography,
            Birthday = new DateOnly(1967, 10, 3),
            BirthPlace = "Becancour, Quebec",
            CatalogPersonId = catalogPersonId,
            Titles = titles
        };

    private void SetPerson(ExternalPersonDto? person) =>
        _service.GetExternalPersonAsync(PersonId, Arg.Any<CancellationToken>()).Returns(person);

    private static IRenderedComponent<ExternalPersonPage> RenderPage(BunitContext ctx) =>
        ctx.Render<ExternalPersonPage>(parameters => parameters.Add(page => page.ExternalId, PersonId));

    [Test]
    public void Page_ShouldSayWhoThePersonIs_AndThatTheServerDoesNotHaveThem()
    {
        SetPerson(Person());
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Find(".person-name").TextContent.Should().Be("Denis Villeneuve"));
        cut.Find(".person-bio-text").TextContent.Should().Be("Born in Quebec.");
        cut.Markup.Should().Contain("Becancour, Quebec");
        cut.Find("[data-testid='external-person-not-on-server']").TextContent.Should().Contain("NotOnServer");
        cut.FindAll("[data-testid='external-person-open-in-catalog']").Should().BeEmpty();
    }

    [Test]
    public void Page_ShouldListTheTitlesOfThePerson_EachWithWhatTheServerKnows()
    {
        var mediaId = Guid.NewGuid();
        SetPerson(Person(titles:
        [
            DiscoveryTestSetup.Title("10", "Dune") with { CatalogMediaId = mediaId },
            DiscoveryTestSetup.Title("11", "Arrival", MediaRequestStatus.Approved),
            DiscoveryTestSetup.Title("12", "Sicario")
        ]));
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.FindAll("[data-testid='external-person-titles'] .stub-card").Should().HaveCount(3));
        var titles = cut.Find("[data-testid='external-person-titles']");
        titles.TextContent.Should().Contain("Dune").And.Contain("Arrival").And.Contain("Sicario");
        titles.QuerySelectorAll("[data-testid='external-title-card-on-server']").Should().ContainSingle();

        // A title the server has opens in the catalog, the others on their page outside it.
        titles.InnerHtml.Should().Contain($"/movies/{mediaId}").And.Contain("/discover/movies/12");
    }

    [Test]
    public void Page_ShouldScrollLikeAMediaPage_AndPointAtTheTitlesUnderTheHero()
    {
        SetPerson(Person(titles: [DiscoveryTestSetup.Title("10", "Dune")]));
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Find(".media-page-scroll").HasAttribute("data-tv-scroll").Should().BeTrue());
        cut.Find("[data-tv-scroll-zone='main'] .media-hero-scroll-hint").Should().NotBeNull();
        cut.Find("[data-tv-scroll-zone='actions'] .person-bio").HasAttribute("data-initial-focus").Should().BeTrue();
        cut.Find("[data-tv-scroll-zone='below']").Should().NotBeNull();
        ctx.Services.GetRequiredService<ISpatialNavService>().Received(1).FocusFirstAsync("[data-initial-focus]");
    }

    [Test]
    public void Page_ShouldHaveNoScrollZoneBelow_AndFocusTheWayBack_WhenThePersonHasNothingToShow()
    {
        SetPerson(Person(biography: null));
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Find(".person-name").Should().NotBeNull());
        cut.Find(".media-page-scroll").HasAttribute("data-tv-scroll").Should().BeFalse();
        cut.FindAll(".media-hero-scroll-hint").Should().BeEmpty();
        cut.FindAll("[data-tv-scroll-zone='below']").Should().BeEmpty();
        cut.Find(".person-hero-actions").HasAttribute("data-initial-focus").Should().BeTrue();
    }

    [Test]
    public void Page_ShouldLeadToThePageOfTheCatalog_WhenTheServerHasThePerson()
    {
        var catalogPersonId = Guid.NewGuid();
        SetPerson(Person(biography: null, catalogPersonId: catalogPersonId));
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() =>
            cut.Find("[data-testid='external-person-open-in-catalog']").GetAttribute("href").Should().Be($"/persons/{catalogPersonId}"));
        cut.FindAll("[data-testid='external-person-not-on-server']").Should().BeEmpty();
    }

    [Test]
    public void Page_ShouldSayNotFound_WhenTheServerDoesNotGiveThePerson()
    {
        SetPerson(null);
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("NotFoundTitle"));
    }

    [Test]
    public void Page_ShouldSayNotFound_WhenTheServerCannotBeReached()
    {
        _service.GetExternalPersonAsync(PersonId, Arg.Any<CancellationToken>())
            .Returns<ExternalPersonDto?>(_ => throw new HttpRequestException("down"));
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("NotFoundTitle"));
    }

    [Test]
    public void Page_ShouldShowTheLatestPersonAskedFor_WhenAnEarlierAnswerComesLate()
    {
        var first = new TaskCompletionSource<ExternalPersonDto?>();
        _service.GetExternalPersonAsync(PersonId, Arg.Any<CancellationToken>()).Returns(first.Task);
        _service.GetExternalPersonAsync("2", Arg.Any<CancellationToken>())
            .Returns(Person() with { ExternalId = "2", Name = "Agnes Varda" });
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);
        cut.Render(parameters => parameters.Add(page => page.ExternalId, "2"));
        cut.WaitForAssertion(() => cut.Find(".person-name").TextContent.Should().Be("Agnes Varda"));

        first.SetResult(Person());

        cut.WaitForAssertion(() => cut.Find(".person-name").TextContent.Should().Be("Agnes Varda"));
    }

    [Test]
    public void Page_ShouldSayDiscoverIsOff_WhenMoviesAndSeriesAreNotSuggested()
    {
        _service = DiscoveryTestSetup.CreateService(discover: false);
        SetPerson(Person());
        using var ctx = CreateContext();

        var cut = RenderPage(ctx);

        cut.WaitForAssertion(() => cut.Find("[data-testid='external-person-disabled']").TextContent.Should().Contain("DisabledTitle"));
        _service.DidNotReceive().GetExternalPersonAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
