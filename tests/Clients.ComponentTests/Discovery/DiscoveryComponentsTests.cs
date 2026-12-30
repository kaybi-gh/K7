using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Discovery;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

[TestFixture]
public class DiscoveryComponentsTests
{
    private static readonly DateTimeOffset _now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void RowsEditor_ShouldListTheRowsOfTheFirstKindInOrder_AndTellWhenOneIsSwitchedOff()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var preferences = DiscoveryPreferencesRules.Normalize(new DiscoveryPreferencesDto
        {
            MovieRows = [new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.Trakt }]
        });
        var changes = 0;

        var cut = ctx.Render<DiscoveryRowsEditor>(parameters => parameters
            .Add(editor => editor.Preferences, preferences)
            .Add(editor => editor.Kinds, DiscoverKinds.Available(true, true, true))
            .Add(editor => editor.OnChanged, () => changes++));

        cut.Find("[data-testid='discovery-rows-movies']");
        cut.Find("[data-testid='discovery-rows-note']").TextContent.Should().Be("PersonalRowsInTurn");
        cut.FindAll(".discovery-rows-editor__name").Select(name => name.TextContent)
            .Should().StartWith(["KindTrakt", "KindGenreShortcuts"], "a kind the choice does not name comes after it")
            .And.HaveCount(DiscoveryPreferencesRules.VideoKinds.Count);

        // The first switch is the one of the links to the full lists.
        cut.FindComponents<K7.Clients.Shared.UI.Components.K7Switch>()[2]
            .InvokeAsync(() => cut.FindComponents<K7.Clients.Shared.UI.Components.K7Switch>()[2].Instance.ValueChanged.InvokeAsync(false));

        preferences.MovieRows[1].Enabled.Should().BeFalse();
        preferences.SerieRows.Should().OnlyContain(row => row.Enabled, "each kind has rows of its own");
        changes.Should().Be(1);
        cut.FindAll(".discovery-rows-editor__info--off").Should().ContainSingle();
    }

    [Test]
    public void RowsEditor_ShouldShowTheRowsOfTheKindPicked_WhenAnotherTabIsChosen()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());
        var preferences = DiscoveryPreferencesRules.Normalize(new DiscoveryPreferencesDto
        {
            SerieRows = [new DiscoveryRowPreferenceDto { Kind = DiscoveryRowKinds.Upcoming }]
        });

        var cut = ctx.Render<DiscoveryRowsEditor>(parameters => parameters
            .Add(editor => editor.Preferences, preferences)
            .Add(editor => editor.Kinds, DiscoverKinds.Available(true, true, true)));

        cut.FindAll(".k7-button-group-item").Select(item => item.TextContent.Trim())
            .Should().Equal("Movies", "Series", "Music");
        cut.FindAll(".k7-button-group-item")[1].Click();

        cut.Find("[data-testid='discovery-rows-series']");
        cut.FindAll(".discovery-rows-editor__name")[0].TextContent.Should().Be("KindUpcoming");

        cut.FindAll(".k7-button-group-item")[2].Click();

        cut.Find("[data-testid='discovery-rows-music']");
        cut.FindAll(".discovery-rows-editor__name").Select(name => name.TextContent)
            .Should().HaveCount(DiscoveryRowKinds.Music.Count)
            .And.OnlyContain(name => name.StartsWith("KindMusic", StringComparison.Ordinal) || name == "KindGenreShortcuts");
    }

    [Test]
    public void RowsEditor_ShouldOfferNoTabs_WhenOneKindIsOn()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<DiscoveryRowsEditor>(parameters => parameters
            .Add(editor => editor.Preferences, DiscoveryPreferencesRules.Normalize(null))
            .Add(editor => editor.Kinds, DiscoverKinds.Available(false, true, false)));

        cut.FindAll(".k7-button-group").Should().BeEmpty();
        cut.Find("[data-testid='discovery-rows-series']");
    }

    [Test]
    public void RowsEditor_ShouldShowNothing_WhenNoKindIsOn()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<DiscoveryRowsEditor>(parameters => parameters
            .Add(editor => editor.Preferences, DiscoveryPreferencesRules.Normalize(null))
            .Add(editor => editor.Kinds, []));

        cut.FindAll(".discovery-rows-editor__name").Should().BeEmpty();
    }

    [TestCase(true, true, true, new[] { MediaType.Movie, MediaType.Serie, MediaType.MusicAlbum })]
    [TestCase(false, true, true, new[] { MediaType.Serie, MediaType.MusicAlbum })]
    [TestCase(false, false, false, new MediaType[0])]
    public void Kinds_ShouldListTheTabsThatAreOn_InTheirUsualOrder(bool movies, bool series, bool music, MediaType[] expected)
    {
        DiscoverKinds.Available(movies, series, music).Should().Equal(expected);
    }

    [Test]
    public void Kinds_ShouldPickTheFirstCandidateOffered_ElseTheFirstTab()
    {
        IReadOnlyList<MediaType> offered = [MediaType.Serie, MediaType.MusicAlbum];

        DiscoverKinds.Resolve(offered, MediaType.Movie, MediaType.MusicAlbum).Should().Be(MediaType.MusicAlbum);
        DiscoverKinds.Resolve(offered, null, null).Should().Be(MediaType.Serie);
        DiscoverKinds.Resolve([], MediaType.Movie).Should().BeNull();
        DiscoverKinds.Parse("Music").Should().Be(MediaType.MusicAlbum);
        DiscoverKinds.Parse("albums").Should().BeNull();
        DiscoverKinds.ToSegment(MediaType.Serie).Should().Be("series");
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

        cut.FindAll(".k7-select-segments .k7-select-segment .fi").Select(flag => flag.ClassName)
            .Should().Equal("fi fi-gb discovery-content-editor__flag", "fi fi-in discovery-content-editor__flag");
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

        cut.Find("[data-testid='external-title-card-on-server']").TextContent.Should().Contain("StatusAvailable");
        cut.FindAll(".external-title-card__badge").Should().ContainSingle();
    }

    [Test]
    public void Card_ShouldShowNoBadge_WhenTheServerHasTheTitle_InTheLibrary()
    {
        // The related movies of a series, the known-for of a person: most are on the server.
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "900667")
            .Add(card => card.Title, "One Piece Film Red")
            .Add(card => card.CatalogMediaId, Guid.NewGuid())
            .Add(card => card.InWishes, true)
            .Add(card => card.Placement, ExternalTitleCardPlacement.Library));

        cut.FindAll(".external-title-card__badge").Should().BeEmpty();
    }

    [Test]
    public void Card_ShouldSayTheTitleIsMissing_WhenTheServerLacksIt_InTheLibrary()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "41498")
            .Add(card => card.Title, "One Piece Film Strong World")
            .Add(card => card.InWishes, true)
            .Add(card => card.Placement, ExternalTitleCardPlacement.Library));

        cut.Find("[data-testid='external-title-card-not-on-server']").TextContent.Should().Contain("NotOnServerBadge");
        cut.FindAll("[data-testid='external-title-card-in-wishes']").Should().BeEmpty();
    }

    [Test]
    public void Card_ShouldShowTheRequest_WhenAMissingTitleWasAskedFor_InTheLibrary()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "41498")
            .Add(card => card.Title, "One Piece Film Strong World")
            .Add(card => card.RequestStatus, MediaRequestStatus.Pending)
            .Add(card => card.Placement, ExternalTitleCardPlacement.Library));

        cut.FindAll("[data-testid='external-title-card-not-on-server']").Should().BeEmpty();
        cut.Find(".external-title-card__badge").TextContent.Should().Contain("StatusPending");
    }

    [Test]
    public void Card_ShouldNeverSayTheTitleIsMissing_OnDiscover()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "41498")
            .Add(card => card.Title, "One Piece Film Strong World"));

        cut.FindAll(".external-title-card__badge").Should().BeEmpty();
    }

    [Test]
    public void Card_ShouldShowTheWatchedMark_WhenTheAccountWatchedTheCopyOfTheServer()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "900667")
            .Add(card => card.Title, "One Piece Film Red")
            .Add(card => card.CatalogMediaId, Guid.NewGuid())
            .Add(card => card.UserState, new K7.Shared.Dtos.Entities.UserMediaStateDto { IsCompleted = true, ProgressPercentage = 100 }));

        var card = cut.FindComponent<MediaCardStub>().Instance;
        card.Model!.Watched.Should().BeTrue();
        card.Model.Progress.Should().Be(100);
        card.Others.Should().Contain("WatchedStatusEnabled", true).And.Contain("ProgressEnabled", true);
    }

    [Test]
    public void Card_ShouldShowNoWatchState_WhenTheTitleHasNone()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Movie)
            .Add(card => card.ExternalId, "568012")
            .Add(card => card.Title, "One Piece Stampede"));

        var card = cut.FindComponent<MediaCardStub>().Instance;
        card.Model!.Watched.Should().BeFalse();
        card.Others.Should().Contain("WatchedStatusEnabled", false).And.Contain("ProgressEnabled", false);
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
    public void Card_ShouldSayTheServerHasTheSeries_WhenItsMissingSeasonsAreRequested()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Serie)
            .Add(card => card.ExternalId, "456")
            .Add(card => card.Title, "The Simpsons")
            .Add(card => card.CatalogMediaId, Guid.NewGuid())
            .Add(card => card.RequestStatus, MediaRequestStatus.Pending));

        cut.Find("[data-testid='external-title-card-on-server']").TextContent.Should().Contain("StatusAvailable");
        cut.Markup.Should().NotContain("StatusPending");
    }

    [Test]
    public void Card_ShouldShowTheRequestStatus_WhenTheServerHasNoEpisodeOfTheSeries()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<ExternalTitleCard>(parameters => parameters
            .Add(card => card.MediaType, MediaType.Serie)
            .Add(card => card.ExternalId, "456")
            .Add(card => card.Title, "The Simpsons")
            .Add(card => card.RequestStatus, MediaRequestStatus.Pending));

        cut.Markup.Should().Contain("StatusPending");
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

    [TestCase(MediaRequestProgressStates.Waiting, null, "Waiting")]
    [TestCase(MediaRequestProgressStates.Waiting, 40.0, "WaitingPercent(40)")]
    [TestCase(MediaRequestProgressStates.Queued, null, "Queued")]
    [TestCase(MediaRequestProgressStates.Paused, 12.0, "PausedPercent(12)")]
    [TestCase(MediaRequestProgressStates.Warning, 80.0, "Warning")]
    [TestCase("SomethingNew", null, "Searching")]
    public void Progress_ShouldNameEachStateOfTheService(string state, double? percent, string expected)
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<MediaRequestProgress>(parameters => parameters
            .Add(progress => progress.Progress, new MediaRequestProgressDto { State = state, Percent = percent }));

        cut.Find(".media-request-progress__state").TextContent.Should().Be(expected);
    }

    [TestCase("fr-FR", "Ajout \u00e0 la biblioth\u00e8que en cours")]
    [TestCase("en-US", "Being added to the library")]
    public void Progress_ShouldSayTheTitleIsBeingAddedToTheLibrary_WhenTheServiceHasTheFile(string culture, string expected)
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo(culture);
        try
        {
            using var ctx = new BunitContext();
            ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");

            var cut = ctx.Render<MediaRequestProgress>(parameters => parameters
                .Add(progress => progress.Progress, new MediaRequestProgressDto { State = MediaRequestProgressStates.Imported, Percent = 100 }));

            cut.Find(".media-request-progress__state").TextContent.Should().Be(expected);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentUICulture = previous;
        }
    }

    [Test]
    public void Progress_ShouldListTheSeasonsOfASeries_EachWithWhatItHasAndWhatDownloads()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<MediaRequestProgress>(parameters => parameters
            .Add(progress => progress.Progress, new MediaRequestProgressDto
            {
                State = MediaRequestProgressStates.Downloading,
                Percent = 70,
                Seasons =
                [
                    new MediaRequestSeasonProgressDto
                    {
                        SeasonNumber = 1, EpisodeCount = 10, EpisodeFileCount = 10, State = MediaRequestProgressStates.Imported, Percent = 100
                    },
                    new MediaRequestSeasonProgressDto
                    {
                        SeasonNumber = 2, EpisodeCount = 10, EpisodeFileCount = 2, DownloadingCount = 4,
                        State = MediaRequestProgressStates.Downloading, Percent = 40
                    },
                    new MediaRequestSeasonProgressDto
                    {
                        SeasonNumber = 3, EpisodeCount = 0, State = MediaRequestProgressStates.Waiting
                    }
                ]
            }));

        var seasons = cut.FindAll(".media-request-progress__season");
        seasons.Select(s => s.QuerySelector(".media-request-progress__season-name")!.TextContent).Should().Equal("Season(1)", "Season(2)", "Season(3)");
        seasons.Select(s => s.QuerySelector(".media-request-progress__season-detail")!.TextContent).Should().Equal(
            "SeasonEpisodes(10,10), SeasonComplete",
            "SeasonEpisodes(2,10), SeasonDownloading(4)",
            "SeasonWaiting");
        seasons[0].QuerySelectorAll(".k7-progress").Should().BeEmpty("a complete season needs no bar");
        seasons[1].QuerySelectorAll(".k7-progress").Should().ContainSingle();
    }

    [Test]
    public void LiveProgress_ShouldReadTheProgressAgain_WhileTheRequestIsHandedOver()
    {
        var service = DiscoveryTestSetup.CreateService();
        var request = DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Approved, new MediaRequestProgressDto
        {
            State = MediaRequestProgressStates.Searching
        }) with { Fulfiller = "radarr" };
        service.GetMediaRequestProgressAsync(request.Id, Arg.Any<CancellationToken>()).Returns(
            new MediaRequestProgressDto { State = MediaRequestProgressStates.Downloading, Percent = 10 },
            new MediaRequestProgressDto { State = MediaRequestProgressStates.Downloading, Percent = 55 });
        using var ctx = DiscoveryTestSetup.CreateContext(service);

        var cut = ctx.Render<MediaRequestLiveProgress>(parameters => parameters
            .Add(live => live.Request, request)
            .Add(live => live.Interval, TimeSpan.FromMilliseconds(50)));

        cut.WaitForAssertion(() => cut.Find(".media-request-progress__state").TextContent.Should().Be("DownloadingPercent(55)"));
    }

    [Test]
    public void LiveProgress_ShouldAskNothing_WhenNoServiceTookTheRequest()
    {
        var service = DiscoveryTestSetup.CreateService();
        var request = DiscoveryTestSetup.Request("603", "The Matrix", MediaRequestStatus.Approved);
        using var ctx = DiscoveryTestSetup.CreateContext(service);

        var cut = ctx.Render<MediaRequestLiveProgress>(parameters => parameters.Add(live => live.Request, request));

        cut.Markup.Trim().Should().BeEmpty();
        service.DidNotReceiveWithAnyArgs().GetMediaRequestProgressAsync(default, default);
    }

    [Test]
    public void Progress_ShouldNotSpin_WhenTheServiceIsWaitingForARelease()
    {
        using var ctx = DiscoveryTestSetup.CreateContext(DiscoveryTestSetup.CreateService());

        var cut = ctx.Render<MediaRequestProgress>(parameters => parameters
            .Add(progress => progress.Progress, new MediaRequestProgressDto { State = MediaRequestProgressStates.Waiting }));

        cut.FindAll(".k7-progress").Should().BeEmpty();
    }
}
