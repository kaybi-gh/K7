using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

/// <summary>The entries that keep a media or a title in the wishes, and the picker of the collections.</summary>
[TestFixture]
public class WishCollectionComponentsTests
{
    private ICollectionService _collections = null!;
    private IK7DialogService _dialogs = null!;
    private IK7Snackbar _snackbar = null!;
    private IK7DialogInstance _dialog = null!;

    private BunitContext CreateContext(bool canCollect = true)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _collections = Substitute.For<ICollectionService>();
        _dialogs = Substitute.For<IK7DialogService>();
        _snackbar = Substitute.For<IK7Snackbar>();
        _dialog = Substitute.For<IK7DialogInstance>();
        var access = Substitute.For<IFeatureAccessService>();
        access.HasCapabilityAsync(Capability.CanCreatePlaylist).Returns(canCollect);
        ctx.Services.AddSingleton(_collections);
        ctx.Services.AddSingleton(_dialogs);
        ctx.Services.AddSingleton(_snackbar);
        ctx.Services.AddSingleton(access);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        return ctx;
    }

    private void SetCollections(params LiteCollectionDto[] collections) =>
        _collections.GetCollectionsAsync(
                Arg.Any<int>(), Arg.Any<int>(), Arg.Any<MediaType?>(), Arg.Any<bool?>(), Arg.Any<LibraryItemOrderingOption?>(),
                Arg.Any<CollectionKind?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(new PaginatedListDto<LiteCollectionDto> { Items = collections });

    private static LiteCollectionDto Collection(string title, CollectionKind kind = CollectionKind.Standard, bool isDefault = false, MediaType? mediaType = null) =>
        new() { Id = Guid.NewGuid(), Title = title, Kind = kind, IsDefault = isDefault, MediaType = mediaType };

    private static List<string> Tiles(IRenderedComponent<AddToCollectionDialog> cut) =>
        [.. cut.FindAll(".collection-tile .k7-entity-row__title").Select(t => t.TextContent.Trim())];

    [Test]
    public void Picker_ShouldOfferOnlyTheWishCollectionsOfTheType_DefaultFirst_ForATitleOutsideTheCatalog()
    {
        using var ctx = CreateContext();
        SetCollections(
            Collection("Series", CollectionKind.Wishes, mediaType: MediaType.Serie),
            Collection("Films", CollectionKind.Wishes, mediaType: MediaType.Movie),
            Collection(WishesDto.DefaultTitle, CollectionKind.Wishes, isDefault: true));

        var cut = ctx.Render<AddToCollectionDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.MediaType, MediaType.Movie)
            .Add(d => d.ExternalId, "603"));

        cut.WaitForAssertion(() => Tiles(cut).Should().Equal("DefaultWishesTitle", "Films"));
        _collections.Received(1).GetCollectionsAsync(1, 100, null, null, null, CollectionKind.Wishes, false, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Picker_ShouldAddTheTitle_ToTheChosenWishCollection()
    {
        using var ctx = CreateContext();
        var films = Collection("Films", CollectionKind.Wishes);
        SetCollections(films);
        var cut = ctx.Render<AddToCollectionDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.MediaType, MediaType.Movie)
            .Add(d => d.ExternalId, "603"));
        cut.WaitForAssertion(() => Tiles(cut).Should().Equal("Films"));

        cut.Find(".collection-tile").Click();

        cut.WaitForAssertion(() => _collections.Received(1).AddCollectionTitleAsync(films.Id, MediaType.Movie, "603", Arg.Any<CancellationToken>()));
        _collections.DidNotReceive().AddCollectionItemAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Picker_ShouldMakeOnlyAWishCollection_ForATitleOutsideTheCatalog()
    {
        using var ctx = CreateContext();
        SetCollections();
        var cut = ctx.Render<AddToCollectionDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.MediaType, MediaType.Movie)
            .Add(d => d.ExternalId, "603"));
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("EmptyWishes"));

        cut.FindAll("button").First(b => b.TextContent.Trim() == "CreateCollection").Click();

        _dialogs.Received(1).ShowAsync<CreateCollectionDialog>(
            Arg.Any<string>(),
            Arg.Is<K7DialogParameters>(p => (CollectionKind?)p["DefaultKind"] == CollectionKind.Wishes && (bool?)p["KindLocked"] == true),
            Arg.Any<K7DialogOptions>());
    }

    [Test]
    public void Picker_ShouldAddAMediaOfTheCatalog_ToAnyCollection()
    {
        using var ctx = CreateContext();
        var mediaId = Guid.NewGuid();
        var classics = Collection("Classics");
        SetCollections(classics, Collection(WishesDto.DefaultTitle, CollectionKind.Wishes, isDefault: true));
        var cut = ctx.Render<AddToCollectionDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.MediaId, mediaId)
            .Add(d => d.MediaType, MediaType.Movie));
        cut.WaitForAssertion(() => Tiles(cut).Should().Equal("DefaultWishesTitle", "Classics"));

        cut.FindAll(".collection-tile")[1].Click();

        cut.WaitForAssertion(() => _collections.Received(1).AddCollectionItemAsync(classics.Id, mediaId, Arg.Any<CancellationToken>()));
    }

    private static MediaWishListDto WishList(string title, bool isDefault = false, Guid? itemId = null) =>
        new() { Id = Guid.NewGuid(), Title = title, IsDefault = isDefault, ItemId = itemId };

    private void SetWishLists(Guid mediaId, params MediaWishListDto[] lists) =>
        _collections.GetMediaWishListsAsync(mediaId, Arg.Any<CancellationToken>()).Returns(lists);

    private static IRenderedComponent<MediaAddToMenu> OpenAddTo(BunitContext ctx, Guid mediaId)
    {
        var cut = ctx.Render<MediaAddToMenu>(p => p
            .Add(m => m.MediaId, mediaId)
            .Add(m => m.MediaType, MediaType.Movie));
        cut.WaitForElement(".media-add-to-menu").Click();
        return cut;
    }

    [Test]
    public void AddTo_ShouldTickEachWishListInPlace()
    {
        using var ctx = CreateContext();
        var mediaId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var main = WishList(WishesDto.DefaultTitle, isDefault: true, itemId: itemId);
        var christmas = WishList("Christmas");
        SetWishLists(mediaId, main, christmas);
        _collections.AddCollectionItemAsync(christmas.Id!.Value, mediaId, Arg.Any<CancellationToken>()).Returns(Guid.NewGuid());

        var cut = OpenAddTo(ctx, mediaId);
        cut.FindAll(".media-wish-menu-item").Select(i => i.GetAttribute("aria-checked")).Should().Equal("true", "false");
        cut.Find(".k7-menu-section__title").TextContent.Trim().Should().Be("Wishes");

        cut.FindAll(".media-wish-menu-item")[1].Click();
        cut.WaitForAssertion(() => cut.FindAll(".media-wish-menu-item")[1].GetAttribute("aria-checked").Should().Be("true"));
        cut.FindAll(".media-wish-menu-item")[0].Click();

        cut.WaitForAssertion(() => cut.FindAll(".media-wish-menu-item")[0].GetAttribute("aria-checked").Should().Be("false"));
        _collections.Received(1).RemoveCollectionItemAsync(main.Id!.Value, itemId, Arg.Any<CancellationToken>());
    }

    [Test]
    public void AddTo_ShouldMakeTheDefaultList_WhenTheAccountHasNone()
    {
        using var ctx = CreateContext();
        var mediaId = Guid.NewGuid();
        SetWishLists(mediaId, new MediaWishListDto { Title = WishesDto.DefaultTitle, IsDefault = true });
        var cut = OpenAddTo(ctx, mediaId);
        cut.FindAll(".k7-menu-section__title").Should().BeEmpty("a single list needs no heading");
        SetWishLists(mediaId, WishList(WishesDto.DefaultTitle, isDefault: true, itemId: Guid.NewGuid()));

        cut.Find(".media-wish-menu-item").Click();

        cut.WaitForAssertion(() => cut.Find(".media-wish-menu-item").GetAttribute("aria-checked").Should().Be("true"));
        _collections.Received(1).AddMediaWishAsync(mediaId, Arg.Any<CancellationToken>());
    }

    [Test]
    public void AddTo_ShouldKeepTheTickAndSaySo_WhenTheServerFails()
    {
        using var ctx = CreateContext();
        var mediaId = Guid.NewGuid();
        SetWishLists(mediaId, WishList("Films"));
        _collections.AddCollectionItemAsync(Arg.Any<Guid>(), mediaId, Arg.Any<CancellationToken>())
            .Returns<Guid>(_ => throw new HttpRequestException("down"));
        var cut = OpenAddTo(ctx, mediaId);

        cut.Find(".media-wish-menu-item").Click();

        cut.WaitForAssertion(() => _snackbar.Received(1).Add("ActionFailed", K7Severity.Error, Arg.Any<string?>()));
        cut.Find(".media-wish-menu-item").GetAttribute("aria-checked").Should().Be("false");
    }

    [Test]
    public void AddTo_ShouldKeepThePickers_WhenTheServerCannotSayWhereTheMediaStands()
    {
        using var ctx = CreateContext();
        var mediaId = Guid.NewGuid();
        _collections.GetMediaWishListsAsync(mediaId, Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<MediaWishListDto>?>(_ => throw new HttpRequestException("down"));

        var cut = OpenAddTo(ctx, mediaId);

        cut.FindAll(".media-wish-menu-item").Should().BeEmpty();
        cut.Find(".collection-menu-add").Click();
        _dialogs.Received(1).ShowAsync<AddToCollectionDialog>(
            "AddToCollectionTitle",
            Arg.Is<K7DialogParameters>(p => (Guid?)p["MediaId"] == mediaId && (MediaType?)p["MediaType"] == MediaType.Movie),
            Arg.Any<K7DialogOptions>());
    }

    [Test]
    public void AddTo_ShouldShowNothing_ToAnAccountThatKeepsNoCollection()
    {
        using var ctx = CreateContext(canCollect: false);

        var cut = ctx.Render<MediaAddToMenu>(p => p
            .Add(m => m.MediaId, Guid.NewGuid())
            .Add(m => m.MediaType, MediaType.Movie));

        cut.Markup.Trim().Should().BeEmpty();
        _collections.DidNotReceive().GetMediaWishListsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void CreateDialog_ShouldSendTheKind_AndHideTheVisibilityOfAWishCollection()
    {
        using var ctx = CreateContext();
        var cut = ctx.Render<CreateCollectionDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.DefaultKind, CollectionKind.Wishes)
            .Add(d => d.KindLocked, true));

        cut.FindAll(".create-collection-kind").Should().BeEmpty("the kind is locked");
        cut.Markup.Should().NotContain("VisibilityScope");
        cut.Find(".k7-dialog-content input").Change("Films");
        cut.FindAll(".k7-dialog-actions button").Last().Click();

        cut.WaitForAssertion(() => _collections.Received(1).CreateCollectionAsync(
            Arg.Is<CreateCollectionRequest>(r => r.Title == "Films" && r.Kind == CollectionKind.Wishes && !r.IsPublic),
            Arg.Any<CancellationToken>()));
    }

    [Test]
    public void CreateDialog_ShouldOfferTheKind_WhenItIsNotLocked()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<CreateCollectionDialog>(p => p.AddCascadingValue(_dialog));

        cut.Find(".create-collection-kind").Should().NotBeNull();
        cut.Markup.Should().Contain("VisibilityScope");
    }

    [Test]
    public void Redirect_ShouldLeadToTheDefaultWishCollection()
    {
        using var ctx = CreateContext();
        var id = Guid.NewGuid();
        _collections.GetWishesAsync(Arg.Any<CancellationToken>()).Returns(new WishesDto { CollectionId = id, Title = WishesDto.DefaultTitle });
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(MySpaceWishesRedirect.WishesPath);

        ctx.Render<MySpaceWishesRedirect>();

        navigation.Uri.Should().EndWith($"/collections/{id}");
    }

    [Test]
    public void Redirect_ShouldLeadToTheCollections_WhenTheServerFails()
    {
        using var ctx = CreateContext();
        _collections.GetWishesAsync(Arg.Any<CancellationToken>()).Returns<WishesDto?>(_ => throw new HttpRequestException("down"));
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();

        ctx.Render<MySpaceWishesRedirect>();

        navigation.Uri.Should().EndWith("/my-space/collections");
    }
}
