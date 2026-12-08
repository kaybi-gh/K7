using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;

namespace K7.Clients.ComponentTests.Discovery;

[TestFixture]
public class DiscoveryComponentsTests
{
    private static readonly DateTimeOffset _now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void RowsEditor_ShouldListTheKindsInOrder_AndTellWhenOneIsSwitchedOff()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var rows = DiscoveryPreferencesRules.Normalize(new DiscoveryPreferencesDto
        {
            Rows = [new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.Trakt }]
        }).Rows;
        var changes = 0;

        var cut = ctx.Render<DiscoveryRowsEditor>(parameters => parameters
            .Add(editor => editor.Rows, rows)
            .Add(editor => editor.OnChanged, () => changes++));

        cut.FindAll(".discovery-rows-editor__name").Select(name => name.TextContent)
            .Should().StartWith("KindTrakt").And.HaveCount(DiscoveryPreferencesRules.Kinds.Count);

        cut.FindComponents<K7.Clients.Shared.UI.Components.K7Switch>()[0]
            .InvokeAsync(() => cut.FindComponents<K7.Clients.Shared.UI.Components.K7Switch>()[0].Instance.ValueChanged.InvokeAsync(false));

        rows[0].Enabled.Should().BeFalse();
        changes.Should().Be(1);
        cut.FindAll(".discovery-rows-editor__info--off").Should().ContainSingle();
    }

    private static IReadOnlyList<AngleSharp.Dom.IElement> LanguageOptions(IRenderedComponent<DiscoveryContentEditor> cut) =>
        cut.FindAll(".discovery-content-editor__languages .k7-select-option");

    [Test]
    public void ContentEditor_ShouldTickLanguagesInOneList_AndTellThePage()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var preferences = new DiscoveryPreferencesDto { Languages = ["fr"] };
        var languages = preferences.Languages;
        var changes = 0;
        var cut = ctx.Render<DiscoveryContentEditor>(parameters => parameters
            .Add(editor => editor.Preferences, preferences)
            .Add(editor => editor.OnChanged, () => changes++));

        LanguageOptions(cut).Should().HaveCount(DiscoveryContentEditor.Languages.Count);
        LanguageOptions(cut).Where(option => option.ClassList.Contains("k7-select-option--selected")).Should().ContainSingle()
            .Which.TextContent.Trim().Should().Be("Language_fr");
        cut.Find(".discovery-content-editor__languages .k7-select-text").TextContent.Trim().Should().Be("Language_fr");

        LanguageOptions(cut).Single(option => option.TextContent.Trim() == "Language_en").Click();
        LanguageOptions(cut).Single(option => option.TextContent.Trim() == "Language_fr").Click();

        // The page holds the list: it is changed in place.
        preferences.Languages.Should().BeSameAs(languages).And.Equal("en");
        changes.Should().Be(2);
    }

    [Test]
    public void ContentEditor_ShouldShowAFlag_NextToEachLanguageAndCountry()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var preferences = new DiscoveryPreferencesDto { Languages = ["en", "hi"], Region = "FR" };

        var cut = ctx.Render<DiscoveryContentEditor>(parameters => parameters.Add(editor => editor.Preferences, preferences));

        cut.FindAll(".discovery-content-editor__picked .fi").Select(flag => flag.ClassName).Should().Equal("fi fi-gb", "fi fi-in");
        LanguageOptions(cut).Should().OnlyContain(option => option.QuerySelector(".fi") != null);
        cut.FindAll(".k7-select-text .fi.fi-fr").Should().ContainSingle();
        cut.FindAll(".k7-select-option .fi.fi-us").Should().ContainSingle();
    }

    [Test]
    public void ContentEditor_ShouldSayEveryLanguage_AndClearThem()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var preferences = new DiscoveryPreferencesDto { Languages = ["fr", "en"] };
        var cut = ctx.Render<DiscoveryContentEditor>(parameters => parameters.Add(editor => editor.Preferences, preferences));

        cut.Find(".discovery-content-editor__languages .k7-select-clear").Click();

        preferences.Languages.Should().BeEmpty();
        cut.Find(".discovery-content-editor__languages .k7-select-text").TextContent.Trim().Should().Be("LanguagesAny");
    }

    [Test]
    public void ContentEditor_ShouldKeepShowingACodeItDoesNotOffer_SoItCanBeTakenOut()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var preferences = new DiscoveryPreferencesDto { Languages = ["te"] };
        var cut = ctx.Render<DiscoveryContentEditor>(parameters => parameters.Add(editor => editor.Preferences, preferences));

        LanguageOptions(cut).Single(option => option.ClassList.Contains("k7-select-option--selected")).Click();

        preferences.Languages.Should().BeEmpty();
    }

    [Test]
    public void ContentEditor_ShouldLockItsLists_WhenDisabled()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var cut = ctx.Render<DiscoveryContentEditor>(parameters => parameters
            .Add(editor => editor.Preferences, new DiscoveryPreferencesDto())
            .Add(editor => editor.Disabled, true));

        cut.FindAll("button.k7-select").Should().HaveCount(2).And.OnlyContain(button => button.HasAttribute("disabled"));
    }

    [Test]
    public async Task ContentEditor_ShouldSetTheRegionAndTheHiddenTitles()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var preferences = new DiscoveryPreferencesDto { Region = "FR" };
        var cut = ctx.Render<DiscoveryContentEditor>(parameters => parameters.Add(editor => editor.Preferences, preferences));
        var region = cut.FindComponents<K7.Clients.Shared.UI.Components.K7Select<string>>()[1];
        var switches = cut.FindComponents<K7.Clients.Shared.UI.Components.K7Switch>();

        region.Instance.Value.Should().Be("FR");
        await cut.InvokeAsync(() => region.Instance.ValueChanged.InvokeAsync(string.Empty));
        await cut.InvokeAsync(() => switches[0].Instance.ValueChanged.InvokeAsync(true));
        await cut.InvokeAsync(() => switches[1].Instance.ValueChanged.InvokeAsync(true));

        preferences.Region.Should().BeNull();
        preferences.HideAvailable.Should().BeTrue();
        preferences.HideRequested.Should().BeTrue();
    }

    [Test]
    public void Href_ShouldLeadToTheCatalog_WhenTheServerHasTheTitle()
    {
        var mediaId = Guid.NewGuid();

        ExternalTitleRoutes.Href(MediaType.Movie, "603", mediaId).Should().Be($"/movies/{mediaId}");
        ExternalTitleRoutes.Href(MediaType.Serie, "95396", mediaId).Should().Be($"/series/{mediaId}");
    }

    [Test]
    public void Href_ShouldLeadToThePageOutsideTheCatalog_WhenTheServerDoesNotHaveTheTitle()
    {
        ExternalTitleRoutes.Href(MediaType.Movie, "603").Should().Be("/discover/movies/603");
        ExternalTitleRoutes.Href(MediaType.Serie, "95396").Should().Be("/discover/series/95396");
    }

    [TestCase("movies", MediaType.Movie)]
    [TestCase("Series", MediaType.Serie)]
    public void ParseKind_ShouldReadTheKindOfTheAddress(string kind, MediaType expected)
    {
        ExternalTitleRoutes.ParseKind(kind).Should().Be(expected);
    }

    [TestCase("album")]
    [TestCase("movie")]
    [TestCase("")]
    [TestCase(null)]
    public void ParseKind_ShouldBeNull_WhenTheAddressNamesSomethingElse(string? kind)
    {
        ExternalTitleRoutes.ParseKind(kind).Should().BeNull();
    }

    [Test]
    public void Card_ShouldShowTheRequestStatus_OverTheWishesMark()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.InWishes, true)
            .Add(card => card.RequestStatus, MediaRequestStatus.Pending));

        cut.Markup.Should().Contain("StatusPending").And.NotContain("InWishes");
        cut.Find("a.stub-card").GetAttribute("href").Should().Be("/discover/movies/603");
    }

    [Test]
    public void Card_ShouldShowTheWishesMark_WhenNothingWasRequested()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.InWishes, true));

        cut.Find("[data-testid='external-title-card-in-wishes']").TextContent.Should().Contain("InWishes");
    }

    [Test]
    public void Card_ShouldSayTheServerHasTheTitle_WhenNothingWasRequested()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.MusicAlbum)
            .Add(card => card.ExternalId, "album-1")
            .Add(card => card.Title, "Discovery")
            .Add(card => card.CatalogMediaId, Guid.NewGuid())
            .Add(card => card.InWishes, true));

        cut.Find("[data-testid='external-title-card-on-server']").TextContent.Should().Contain("OnServer");
        cut.FindAll(".external-title-card__badge").Should().ContainSingle();
    }

    [Test]
    public void Card_ShouldKeepTheRequestStatus_WhenTheServerHasTheTitle()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.MusicArtist)
            .Add(card => card.ExternalId, "artist-1")
            .Add(card => card.Title, "Daft Punk")
            .Add(card => card.CatalogMediaId, Guid.NewGuid())
            .Add(card => card.RequestStatus, MediaRequestStatus.Approved));

        cut.Markup.Should().Contain("StatusApproved");
        cut.FindAll("[data-testid='external-title-card-on-server']").Should().BeEmpty();
    }

    [Test]
    public void Card_ShouldShowNoBadge_WhenTheAccountDidNothingWithTheTitle()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Serie)
            .Add(card => card.ExternalId, "95396")
            .Add(card => card.Title, "Severance"));

        cut.FindAll(".external-title-card__badge").Should().BeEmpty();
    }

    private static ICollectionService Collections(BunitContext ctx) =>
        Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<ICollectionService>(ctx.Services);

    [Test]
    public void Card_ShouldSendOneChangeOnly_WhenItsMenuIsClickedTwiceBeforeTheServerAnswers()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var answer = new TaskCompletionSource();
        Collections(ctx).AddWishAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>()).Returns(answer.Task);
        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.WishesMenuEnabled, true));

        cut.ClickMenuItem("AddToWishes");
        cut.ClickMenuItem("AddToWishes");
        answer.SetResult();

        cut.WaitForAssertion(() => cut.MenuItems().Should().Equal("Open", "RemoveFromWishes", "AddToCollection"));
        Collections(ctx).Received(1).AddWishAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>());
        Collections(ctx).DidNotReceive().RemoveWishAsync(Arg.Any<MediaType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Card_ShouldAddTheTitleToTheWishes_FromItsMenu()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        bool? raised = null;
        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.WishesMenuEnabled, true)
            .Add(card => card.OnWishesChanged, (bool inWishes) => raised = inWishes));
        cut.MenuItems().Should().Equal("Open", "AddToWishes", "AddToCollection");

        cut.ClickMenuItem("AddToWishes");

        cut.WaitForAssertion(() => cut.Find("[data-testid='external-title-card-in-wishes']").TextContent.Should().Contain("InWishes"));
        cut.MenuItems().Should().Equal("Open", "RemoveFromWishes", "AddToCollection");
        Collections(ctx).Received(1).AddWishAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>());
        raised.Should().BeTrue();
    }

    [Test]
    public void Card_ShouldRemoveTheTitleFromTheWishes_FromItsMenu()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Serie)
            .Add(card => card.ExternalId, "95396")
            .Add(card => card.Title, "Severance")
            .Add(card => card.InWishes, true)
            .Add(card => card.WishesMenuEnabled, true));

        cut.ClickMenuItem("RemoveFromWishes");

        cut.WaitForAssertion(() => cut.FindAll(".external-title-card__badge").Should().BeEmpty());
        Collections(ctx).Received(1).RemoveWishAsync(MediaType.Serie, "95396", Arg.Any<CancellationToken>());
    }

    [Test]
    public void Card_ShouldKeepItsState_AndSayWhy_WhenTheServerRefuses()
    {
        var snackbar = Substitute.For<IK7Snackbar>();
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService(), snackbar);
        Collections(ctx).AddWishAsync(MediaType.Movie, "603", Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException()));
        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.WishesMenuEnabled, true));

        cut.ClickMenuItem("AddToWishes");

        cut.WaitForAssertion(() => snackbar.Received(1).Add("ActionFailed", K7Severity.Error, Arg.Any<string?>()));
        cut.FindAll(".external-title-card__badge").Should().BeEmpty();
        cut.MenuItems().Should().Contain("AddToWishes");
    }

    [Test]
    public void Card_ShouldOpenThePickerOfTheWishCollections_FromItsMenu()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.WishesMenuEnabled, true));

        cut.ClickMenuItem("AddToCollection");

        var dialogs = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<IK7DialogService>(ctx.Services);
        dialogs.Received(1).ShowAsync<K7.Clients.Shared.UI.Components.Dialogs.AddToCollectionDialog>(
            "AddToCollectionTitle",
            Arg.Is<K7DialogParameters>(p => (string?)p["ExternalId"] == "603" && (MediaType?)p["MediaType"] == MediaType.Movie),
            Arg.Any<K7DialogOptions>());
    }

    [Test]
    public void Card_ShouldStillOfferTheWishes_WhenTheServerHasTheTitle()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.CatalogMediaId, Guid.NewGuid())
            .Add(card => card.WishesMenuEnabled, true));

        // The entry then is the media of the catalog at once.
        cut.MenuItems().Should().Equal("Open", "AddToWishes", "AddToCollection");
    }

    [Test]
    public void Card_ShouldOfferNoWishes_WhenTheMenuIsOff()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix"));

        cut.MenuItems().Should().Equal("Open");
    }

    [Test]
    public void ListItem_ShouldShowTheTitleAndLeadToItsPage()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleListItem>(parameters => parameters
            .Add(item => item.Title, DiscoveryTestSetup.Title("603", "The Matrix", inWishes: true)));

        cut.Find("[data-testid='external-title-list-item']").TextContent.Should().Contain("The Matrix");
        cut.Markup.Should().Contain("/discover/movies/603");
    }

    [Test]
    public void Card_ShouldHaveNoMenuAndNoLink_WhenItIsBeingSelected()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.LinkDisabled, true)
            .Add(card => card.Selected, true));

        cut.FindAll(".stub-menu").Should().BeEmpty();
        cut.Find("a.stub-card--selected").GetAttribute("href").Should().BeNullOrEmpty();
    }

    [Test]
    public void Card_ShouldShowTheGivenLine_InPlaceOfTheYear()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "603")
            .Add(card => card.Title, "The Matrix")
            .Add(card => card.ReleaseYear, 1999)
            .Add(card => card.Subtitle, "Too big"));

        cut.Find(".stub-card-info").TextContent.Should().Be("Too big");
    }

    [Test]
    public void Progress_ShouldGiveThePercentAndTheTimeLeft_WhenDownloading()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<MediaRequestProgress>(parameters => parameters
            .Add(progress => progress.Now, _now)
            .Add(progress => progress.Progress, new MediaRequestProgressDto
            {
                State = MediaRequestProgressStates.Downloading,
                Percent = 41.6,
                EstimatedCompletion = _now.AddMinutes(12)
            }));

        cut.Find(".media-request-progress__state").TextContent.Should().Be("DownloadingPercent(42)");
        cut.Find(".media-request-progress__eta").TextContent.Should().Be("EtaMinutes(12)");
    }

    [Test]
    public void Progress_ShouldCountInHours_WhenTheEndIsFar()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<MediaRequestProgress>(parameters => parameters
            .Add(progress => progress.Now, _now)
            .Add(progress => progress.Progress, new MediaRequestProgressDto
            {
                State = MediaRequestProgressStates.Downloading,
                Percent = 5,
                EstimatedCompletion = _now.AddHours(2).AddMinutes(5)
            }));

        cut.Find(".media-request-progress__eta").TextContent.Should().Be("EtaHours(2,05)");
    }

    [Test]
    public void Progress_ShouldGiveNoTimeLeft_WhenTheEstimateIsBehind()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<MediaRequestProgress>(parameters => parameters
            .Add(progress => progress.Now, _now)
            .Add(progress => progress.Progress, new MediaRequestProgressDto
            {
                State = MediaRequestProgressStates.Downloading,
                Percent = 99,
                EstimatedCompletion = _now.AddMinutes(-3)
            }));

        cut.FindAll(".media-request-progress__eta").Should().BeEmpty();
    }

    [Test]
    public void Progress_ShouldSaySearching_WhenNothingIsDownloading()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<MediaRequestProgress>(parameters => parameters
            .Add(progress => progress.Progress, new MediaRequestProgressDto { State = MediaRequestProgressStates.Searching }));

        cut.Find(".media-request-progress__state").TextContent.Should().Be("Searching");
    }
}
