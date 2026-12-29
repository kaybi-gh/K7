using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.Admin.Components;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Pages.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.CustomNav;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class CardPageSettingsTests
{
    private IUserPreferencesService _preferences = null!;
    private ILibraryService _libraries = null!;
    private IK7DialogService _dialogs = null!;

    [Test]
    public void Switch_ShouldSaveTheHiddenCard_AndKeepThePlaceOfTheOnesOutOfReach()
    {
        var films = new LibraryGroupDto { Id = Guid.NewGuid(), Title = "Films", MediaType = LibraryMediaType.Movie };
        var gone = CardPageCards.Group(Guid.NewGuid());
        using var ctx = CreateContext(films);
        _preferences.GetCardPageLayoutAsync(CardPage.Explore, Arg.Any<CancellationToken>()).Returns(new CardPageLayoutDto
        {
            Entries = [new() { Card = gone, Hidden = true }, new() { Card = CardPageCards.Users }]
        });

        var cut = ctx.Render<CardPageSettings>(p => p.Add(c => c.Page, CardPage.Explore));
        // Other users and Films: Discover is off, and the other group is out of reach.
        cut.WaitForAssertion(() => cut.FindAll(".card-page-preview__card").Should().HaveCount(2));

        cut.FindComponents<K7Switch>()[0].Find("input").Change(false);

        cut.WaitForAssertion(() => _preferences.Received().UpdateCardPageLayoutAsync(
            CardPage.Explore,
            Arg.Is<CardPageLayoutDto>(layout =>
                layout.Entries[0].Card == gone && layout.Entries[0].Hidden
                && layout.Entries[1].Card == CardPageCards.Users && layout.Entries[1].Hidden
                && layout.Entries.Any(entry => entry.Card == CardPageCards.Discover)
                && layout.Entries.Any(entry => entry.Card == CardPageCards.Group(films.Id) && !entry.Hidden)),
            Arg.Any<CancellationToken>()), TimeSpan.FromSeconds(5));
        cut.FindAll(".card-page-preview__card").Should().ContainSingle();
    }

    [Test]
    public void Click_ShouldStayAChoice_WhenItEqualsTheServer_AndLeaveTheArrangementToTheServer()
    {
        var films = Group("Films", ExploreTapAction.Browse);
        var gone = Guid.NewGuid();
        using var ctx = CreateContext(films);
        _preferences.GetEffectiveGeneralPreferencesAsync(Arg.Any<CancellationToken>()).Returns(new GeneralPreferencesDto
        {
            ExploreTapActions = { [films.Id] = ExploreTapAction.Suggestions, [gone] = ExploreTapAction.Browse }
        });

        var cut = ctx.Render<CardPageSettings>(p => p.Add(c => c.Page, CardPage.Explore));
        AnswerDialog(ExploreTapAction.Browse);
        cut.WaitForAssertion(() => Pencils(cut).Should().ContainSingle("only a library group has a choice"));
        Pencils(cut)[0].Click();

        cut.WaitForAssertion(() => _preferences.Received(1).UpdateUserGeneralPreferencesAsync(
            Arg.Is<GeneralPreferencesDto>(saved => saved.ExploreTapActions.Count == 2
                && saved.ExploreTapActions[films.Id] == ExploreTapAction.Browse
                && saved.ExploreTapActions[gone] == ExploreTapAction.Browse),
            Arg.Any<CancellationToken>()), TimeSpan.FromSeconds(5));
        _preferences.DidNotReceive().UpdateCardPageLayoutAsync(Arg.Any<CardPage>(), Arg.Any<CardPageLayoutDto>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Click_ShouldFollowTheServerAgain_WhenTheDefaultOfTheGroupIsChosen()
    {
        var films = Group("Films", ExploreTapAction.Browse);
        using var ctx = CreateContext(films);
        _preferences.GetEffectiveGeneralPreferencesAsync(Arg.Any<CancellationToken>())
            .Returns(new GeneralPreferencesDto { ExploreTapActions = { [films.Id] = ExploreTapAction.Suggestions } });

        var cut = ctx.Render<CardPageSettings>(p => p.Add(c => c.Page, CardPage.Explore));
        AnswerDialog(null);
        cut.WaitForAssertion(() => Pencils(cut).Should().ContainSingle());
        Pencils(cut)[0].Click();

        cut.WaitForAssertion(() => _preferences.Received(1).ResetUserGeneralPreferencesAsync(Arg.Any<CancellationToken>()), TimeSpan.FromSeconds(5));
        cut.WaitForAssertion(() => cut.FindComponent<K7SettingsActionBar>().Instance.ResetDisabled.Should().BeTrue());
        _preferences.DidNotReceive().UpdateUserGeneralPreferencesAsync(Arg.Any<GeneralPreferencesDto>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Dialog_ShouldOnlyLetTheClickChange_WhenTheCardIsTheOneOfAGroup()
    {
        var films = Group("Films", ExploreTapAction.Suggestions);
        using var ctx = CreateContext(films);
        var dialog = Substitute.For<IK7DialogInstance>();

        var cut = ctx.Render<CustomNavItemDialog>(p => p
            .AddCascadingValue(dialog)
            .Add(d => d.Groups, [films])
            .Add(d => d.GroupCard, true)
            .Add(d => d.InitialModel, new CustomNavItemEditModel
            {
                Id = films.Id,
                LibraryGroupId = films.Id,
                Title = films.Title,
                TapAction = ExploreTapAction.Browse
            }));

        cut.FindComponent<K7Select<CustomNavItemKind>>().Instance.Disabled.Should().BeTrue();
        cut.FindComponent<K7Select<Guid>>().Instance.Disabled.Should().BeTrue();
        cut.FindComponent<K7TextField<string>>().Instance.Disabled.Should().BeTrue();
        cut.FindComponent<K7Switch>().Instance.Disabled.Should().BeTrue();
        var click = cut.FindComponent<K7Select<int>>();
        click.Instance.Disabled.Should().BeFalse();
        click.FindComponents<K7SelectItem<int>>().Should().HaveCount(3);
        cut.FindAll(".k7-category-card--cover").Should().ContainSingle("the preview is the card of Explore");

        cut.FindAll(".k7-dialog-actions button")[1].Click();

        dialog.Received(1).Close(Arg.Is<K7DialogResult>(result => ((CustomNavItemEditModel)result.Data!).TapAction == ExploreTapAction.Browse));
    }

    [Test]
    public void Reset_ShouldGiveBackTheClickToo()
    {
        var films = Group("Films", ExploreTapAction.Browse);
        using var ctx = CreateContext(films);
        _preferences.GetEffectiveGeneralPreferencesAsync(Arg.Any<CancellationToken>()).Returns(
            new GeneralPreferencesDto { ExploreTapActions = { [films.Id] = ExploreTapAction.Suggestions } },
            new GeneralPreferencesDto());

        var cut = ctx.Render<CardPageSettings>(p => p.Add(c => c.Page, CardPage.Explore));
        cut.WaitForAssertion(() => cut.FindComponent<K7SettingsActionBar>().Instance.ResetDisabled.Should().BeFalse());
        cut.InvokeAsync(() => cut.FindComponent<K7SettingsActionBar>().Instance.OnResetToDefaults.InvokeAsync());

        cut.WaitForAssertion(() => cut.FindComponent<K7SettingsActionBar>().Instance.ResetDisabled.Should().BeTrue());
        _preferences.Received(1).ResetUserGeneralPreferencesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public void AdminCard_ShouldKeepTheArrangementBeingEdited_WhenItsLookIsSaved()
    {
        var films = Group("Films", ExploreTapAction.Suggestions);
        using var ctx = CreateContext(films);
        var server = Substitute.For<IServerPreferencesService>();
        server.GetServerCardPageLayoutAsync(CardPage.Explore, Arg.Any<CancellationToken>()).Returns((CardPageLayoutDto?)null);
        ctx.Services.AddSingleton(server);
        _libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>()).Returns(
            [films], [films with { CardColor = "#2A5BD0", ExploreTapAction = ExploreTapAction.Browse }]);
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(K7DialogResult.Ok(true)));
        _dialogs.ShowAsync<ExploreCardDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters?>(), Arg.Any<K7DialogOptions?>()).Returns(reference);

        var cut = ctx.Render<AdminCardPageSettings>(p => p.Add(c => c.Page, CardPage.Explore));
        cut.WaitForAssertion(() => Pencils(cut).Should().HaveCount(2, "the group and Discover"));
        Pencils(cut)[0].Click();
        cut.WaitForAssertion(() => cut.FindComponent<CardPageFields>().Instance.Groups.Single().CardColor.Should().Be("#2A5BD0"));
        cut.FindComponent<K7SettingsActionBar>().Instance.IsDirty.Should().BeFalse("the dialog saved the card");

        cut.FindComponents<K7Switch>()[0].Find("input").Change(false);
        Pencils(cut)[0].Click();

        cut.WaitForAssertion(() => _libraries.Received(3).GetLibraryGroupsAsync(Arg.Any<CancellationToken>()));
        cut.FindComponent<K7SettingsActionBar>().Instance.IsDirty.Should().BeTrue("the hidden card is not saved yet");
        server.DidNotReceive().UpdateServerCardPageLayoutAsync(Arg.Any<CardPage>(), Arg.Any<CardPageLayoutDto>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Model_ShouldKeepEveryEntry_WhenNothingChanges()
    {
        var item = new CustomNavItemDto { Id = Guid.NewGuid(), Kind = CustomNavItemKind.AppRoute, Route = "/search" };
        var layout = new CardPageLayoutDto
        {
            Entries =
            [
                new() { Card = CardPageCards.Shares },
                new() { Item = item },
                .. CardPageCards.MySpace.Where(card => card != CardPageCards.Shares).Select(card => new CardPageEntryDto { Card = card })
            ]
        };

        var model = CardPageEditModel.From(layout, CardPageCards.MySpace, new HashSet<string> { CardPageCards.Shares, CardPageCards.Reviews });

        model.Entries.Should().HaveCount(8);
        model.ToDto().Entries.Select(entry => entry.Card).Should().Equal(layout.Entries.Select(entry => entry.Card));
        model.ToDto().Entries[1].Item!.Route.Should().Be("/search");

        // Reviews stays behind History, its neighbour, when a card is added on top.
        model.Entries.Insert(0, new CardPageEntryEditModel { Item = CustomNavItemEditModel.FromDto(item with { Id = Guid.NewGuid() }) });
        var cards = model.ToDto().Entries.Select(entry => entry.Card).ToList();
        cards.IndexOf(CardPageCards.Reviews).Should().Be(cards.IndexOf(CardPageCards.History) + 1);
    }

    [TestCase(CardPage.Explore, false, 1)]
    [TestCase(CardPage.Explore, true, 0)]
    [TestCase(CardPage.MySpace, false, 0)]
    public void Fields_ShouldTellWhereToHideALibrary_OnlyForTheExplorePageOfAnAccount(CardPage page, bool admin, int notes)
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<CardPageFields>(p => p
            .Add(c => c.Page, page)
            .Add(c => c.Admin, admin)
            .Add(c => c.Model, new CardPageEditModel())
            .Add(c => c.Groups, []));

        cut.FindAll($".k7-alert a[href='{VisibleContentSplit.LibrariesPath}']").Should().HaveCount(notes);
    }

    private static List<AngleSharp.Dom.IElement> Pencils(IRenderedComponent<IComponent> cut) =>
        [.. cut.FindAll("button").Where(button => button.QuerySelector(".ph-pencil-simple") is not null)];

    private void AnswerDialog(ExploreTapAction? action)
    {
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(K7DialogResult.Ok(new CustomNavItemEditModel { TapAction = action })));
        _dialogs.ShowAsync<CustomNavItemDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters?>(), Arg.Any<K7DialogOptions?>()).Returns(reference);
    }

    private static LibraryGroupDto Group(string title, ExploreTapAction action) =>
        new() { Id = Guid.NewGuid(), Title = title, MediaType = LibraryMediaType.Movie, ExploreTapAction = action };

    private BunitContext CreateContext(params LibraryGroupDto[] groups)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        _preferences = Substitute.For<IUserPreferencesService>();
        _preferences.GetEffectiveGeneralPreferencesAsync(Arg.Any<CancellationToken>()).Returns(new GeneralPreferencesDto());
        _libraries = Substitute.For<ILibraryService>();
        _libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>()).Returns([.. groups]);
        _libraries.GetLibrariesAsync(Arg.Any<CancellationToken>()).Returns([]);
        var discovery = Substitute.For<IDiscoveryService>();
        discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto());
        var social = Substitute.For<ISocialUserService>();
        social.GetSocialDiscoveryStateAsync(Arg.Any<CancellationToken>()).Returns(new SocialDiscoveryStateDto { ShowDirectory = true });
        var store = Substitute.For<ICustomNavStore>();
        store.Collections.Returns([]);
        store.Playlists.Returns([]);
        _dialogs = Substitute.For<IK7DialogService>();

        ctx.Services.AddSingleton(_preferences);
        ctx.Services.AddSingleton(_libraries);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(discovery);
        ctx.Services.AddSingleton(social);
        ctx.Services.AddSingleton(store);
        ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());
        ctx.Services.AddSingleton(Substitute.For<IMediaSharingAccess>());
        ctx.Services.AddSingleton(Substitute.For<IRetrospectiveService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(_dialogs);
        ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IMediaCardContextMenuService>());
        return ctx;
    }
}
