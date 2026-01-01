using Bunit.TestDoubles;
using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.Collections;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Row = K7.Clients.Shared.UI.Pages.Collections.CollectionDetailPage.CollectionBrowseRow;

namespace K7.Clients.ComponentTests.Pages;

/// <summary>A wish collection: its header, its actions, and the titles outside the catalog among its media.</summary>
[TestFixture]
public class CollectionDetailPageTests
{
    private readonly Guid _id = Guid.NewGuid();
    private ICollectionService _collections = null!;

    private BunitContext CreateContext(CollectionDto collection, params CollectionItemDto[] items)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _collections = Substitute.For<ICollectionService>();
        _collections.GetCollectionAsync(_id, Arg.Any<CancellationToken>()).Returns(collection);
        _collections.GetCollectionItemsAsync(_id, Arg.Any<int>(), Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new PaginatedListDto<CollectionItemDto> { Items = items, PageNumber = 1, TotalPages = 1 });
        ctx.Services.AddSingleton(_collections);
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        ctx.Services.AddSingleton(Substitute.For<IUserAdminService>());
        ctx.Services.AddSingleton(new ThemeService());
        ctx.Services.AddSingleton(Substitute.For<IUserRatingSync>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(Substitute.For<IMediaCardContextMenuService>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceStorageService>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));

        // The rows are read from the page: the browse view has its own tests.
        ctx.ComponentFactories.AddStub<K7CoverMosaic>();
        ctx.ComponentFactories.AddStub<RatingStars>();
        return ctx;
    }

    private CollectionDto Wishes(bool isDefault = true, bool isHidden = false) => new()
    {
        Id = _id,
        Title = WishesDto.DefaultTitle,
        Kind = CollectionKind.Wishes,
        IsDefault = isDefault,
        IsHidden = isHidden,
        ItemCount = 2
    };

    private static IReadOnlyList<Row> Rows(IRenderedComponent<CollectionDetailPage> cut) =>
        (IReadOnlyList<Row>)typeof(CollectionDetailPage)
            .GetField("_displayRows", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(cut.Instance)!;

    private static List<string> MenuClasses(IRenderedComponent<CollectionDetailPage> cut) =>
        [.. cut.FindAll(".k7-menu-item").SelectMany(item => item.ClassList)];

    [Test]
    public void Render_ShouldMixTheTitlesOutsideTheCatalogWithTheMedia_InTheirOrder()
    {
        var media = new LiteMovieDto { Id = Guid.NewGuid(), Title = "Dune" };
        var title = new ExternalTitleDto { MediaType = MediaType.Movie, ExternalId = "603", Title = "The Matrix", ReleaseYear = 1999 };
        using var ctx = CreateContext(
            Wishes(),
            new CollectionItemDto { Id = Guid.NewGuid(), Order = 0, External = title },
            new CollectionItemDto { Id = Guid.NewGuid(), Order = 1, Media = media },
            new CollectionItemDto { Id = Guid.NewGuid(), Order = 2 });

        var cut = ctx.Render<CollectionDetailPage>(p => p.Add(page => page.Id, _id.ToString()));

        cut.WaitForAssertion(() => Rows(cut).Should().HaveCount(2, "an entry with nothing to show is left out"));
        Rows(cut)[0].External.Should().Be(title);
        Rows(cut)[0].Title.Should().Be("The Matrix");
        Rows(cut)[0].ReleaseDate.Should().Be(new DateOnly(1999, 1, 1));
        Rows(cut)[1].Media.Should().Be(media);
    }

    [Test]
    public void Render_ShouldKeepTheCoverOfTheCollection_WhenItsEntriesAreNotListed()
    {
        using var ctx = CreateContext(Wishes() with { PreviewImageUrls = ["https://image.example/603.jpg"] });

        var cut = ctx.Render<CollectionDetailPage>(p => p.Add(page => page.Id, _id.ToString()));

        cut.WaitForAssertion(() => cut.FindComponents<Stub<K7CoverMosaic>>()[0].Instance.Parameters
            .Get(c => c.ImageUrls).Should().Equal("https://image.example/603.jpg"));
    }

    [Test]
    public void Render_ShouldNameTheDefault_AndOfferToHideItButNotToDeleteIt()
    {
        using var ctx = CreateContext(Wishes());

        var cut = ctx.Render<CollectionDetailPage>(p => p.Add(page => page.Id, _id.ToString()));

        cut.WaitForAssertion(() => cut.Find("h1").TextContent.Should().Be("DefaultWishesTitle"));
        cut.Find("[data-testid='list-page-facts']").TextContent.Should().Contain("WishesHeader");
        cut.Find("[data-testid='collection-default-chip']").TextContent.Should().Contain("DefaultWishes");
        cut.FindAll(".collection-delete").Should().BeEmpty();
        MenuClasses(cut).Should().Contain("collection-toggle-hidden").And.NotContain("collection-set-default");
    }

    [Test]
    public void ToggleHidden_ShouldShowTheDefaultAgain_WhenItIsHidden()
    {
        using var ctx = CreateContext(Wishes(isHidden: true));
        var cut = ctx.Render<CollectionDetailPage>(p => p.Add(page => page.Id, _id.ToString()));
        cut.WaitForAssertion(() => cut.Find("[data-testid='collection-hidden-chip']").Should().NotBeNull());

        cut.Find(".collection-toggle-hidden").Click();

        cut.WaitForAssertion(() => _collections.Received(1).SetCollectionHiddenAsync(_id, false, Arg.Any<CancellationToken>()));
    }

    [Test]
    public void SetDefault_ShouldBeOffered_ForAnotherWishCollection()
    {
        using var ctx = CreateContext(Wishes(isDefault: false) with { Title = "Films" });
        var cut = ctx.Render<CollectionDetailPage>(p => p.Add(page => page.Id, _id.ToString()));
        cut.WaitForAssertion(() => cut.Find("h1").TextContent.Should().Be("Films"));
        MenuClasses(cut).Should().Contain("collection-delete");
        MenuClasses(cut).Should().NotContain("collection-toggle-hidden");

        cut.Find(".collection-set-default").Click();

        cut.WaitForAssertion(() => _collections.Received(1).SetDefaultWishCollectionAsync(_id, Arg.Any<CancellationToken>()));
    }
}
