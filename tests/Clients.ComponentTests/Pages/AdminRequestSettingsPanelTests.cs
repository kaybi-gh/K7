using AngleSharp.Dom;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Pages.Admin.Components;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminRequestSettingsPanelTests
{
    private const string SaveButton = ".k7-settings-action-bar__primary .k7-btn--primary";

    private IDiscoveryService _discovery = null!;
    private IK7Snackbar _snackbar = null!;

    private IK7DialogService _dialogs = null!;

    private BunitContext CreateContext(DiscoverySettingsDto settings)
    {
        var ctx = new BunitContext();

        _discovery = Substitute.For<IDiscoveryService>();
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>()).Returns(settings);
        _discovery.GetRequestDestinationsAsync(Arg.Any<CancellationToken>())
            .Returns(new AdminRequestDestinationsDto { Libraries = Libraries(), Services = settings.Services });
        ctx.Services.AddSingleton(_discovery);

        _snackbar = Substitute.For<IK7Snackbar>();
        ctx.Services.AddSingleton(_snackbar);

        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        _dialogs = Substitute.For<IK7DialogService>();
        ctx.Services.AddSingleton(_dialogs);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        AddLocalizer<AdminRequestSettingsPanel>(ctx);
        AddLocalizer<LibraryDestinationList>(ctx);
        AddLocalizer<SharedResource>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    /// <summary>Each key is its own text, followed by its first argument so a formatted value stays visible.</summary>
    private static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), $"{call.Arg<string>()} {{0}}"));
        localizer["LoadFailed"].Returns(new LocalizedString("LoadFailed", "LoadFailed {0} {1}"));
        ctx.Services.AddSingleton(localizer);
    }

    private static DiscoverySettingsDto Settings() => new()
    {
        DiscoverEnabled = true,
        RequestsEnabled = false,
        MovieQuotaLimit = 5,
        MovieQuotaDays = 7,
        SerieQuotaLimit = 2,
        SerieQuotaDays = 30,
        Services =
        [
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", HasApiKey = true },
            new MediaServiceDto { Id = "radarr-2", Kind = MediaServiceKinds.Radarr, Name = "Radarr 4K", BaseUrl = "http://radarr-4k:7878", HasApiKey = true },
            new MediaServiceDto { Id = "sonarr", Kind = MediaServiceKinds.Sonarr, Name = "Sonarr", BaseUrl = "http://sonarr:8989", HasApiKey = true }
        ]
    };

    private static readonly Guid FilmsId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid UhdId = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private static readonly Guid ShortsId = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private static readonly Guid ShowsId = Guid.Parse("00000000-0000-0000-0000-000000000004");

    /// <summary>Films is the default, Films 4K goes to the other Radarr, Shorts and Shows are not linked.</summary>
    private static List<AdminDestinationLibraryDto> Libraries() =>
    [
        new()
        {
            LibraryId = FilmsId,
            Title = "Films",
            MediaType = LibraryMediaType.Movie,
            Destination = new LibraryDestinationDto
            {
                LibraryId = FilmsId,
                ServiceId = "radarr",
                RootFolderPath = "/media/movies",
                QualityProfileId = 4,
                QualityProfileName = "HD-1080p",
                IsDefault = true
            }
        },
        new()
        {
            LibraryId = UhdId,
            Title = "Films 4K",
            MediaType = LibraryMediaType.Movie,
            Destination = new LibraryDestinationDto
            {
                LibraryId = UhdId,
                ServiceId = "radarr-2",
                RootFolderPath = "/gone",
                QualityProfileId = 6,
                QualityProfileName = "Ultra-HD"
            }
        },
        new() { LibraryId = ShortsId, Title = "Shorts", MediaType = LibraryMediaType.Movie },
        new() { LibraryId = ShowsId, Title = "Shows", MediaType = LibraryMediaType.Serie }
    ];

    private static List<IElement> Rows(IRenderedComponent<AdminRequestSettingsPanel> cut) =>
        [.. cut.FindAll("[data-testid='destination-row']")];

    private static string Chips(IElement row) =>
        string.Join(",", row.QuerySelectorAll(".k7-chip").Select(c => c.TextContent.Trim()));

    /// <summary>The destination dialog answers with <paramref name="result"/>, or is cancelled.</summary>
    private void DialogReturns(LibraryDestinationDialogResult? result)
    {
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(result is null ? K7DialogResult.Cancel() : K7DialogResult.Ok(result)));
        _dialogs.ShowAsync<LibraryDestinationDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters?>(), Arg.Any<K7DialogOptions?>())
            .Returns(reference);
    }

    private static ArrConnectionResultDto Choices() => new()
    {
        Success = true,
        Version = "5.14.0",
        QualityProfiles =
        [
            new ArrQualityProfileDto { Id = 4, Name = "HD-1080p" },
            new ArrQualityProfileDto { Id = 6, Name = "Ultra-HD" }
        ],
        RootFolders = ["/media/movies", "/media/movies-4k"]
    };

    private static List<string> Options(IRenderedComponent<AdminRequestSettingsPanel> cut, string testId) =>
        [.. cut.FindAll($"[data-testid='{testId}'] .k7-select-option").Select(option => option.TextContent.Trim())];

    private static void Pick(IRenderedComponent<AdminRequestSettingsPanel> cut, string testId, string option) =>
        cut.FindAll($"[data-testid='{testId}'] .k7-select-option").Single(o => o.TextContent.Trim() == option).Click();

    private static IRenderedComponent<AdminRequestSettingsPanel> RenderSection(BunitContext ctx, string? section = null) =>
        ctx.Render<AdminRequestSettingsPanel>(p => p.Add(c => c.Section, section));

    private static void Open(IRenderedComponent<AdminRequestSettingsPanel> cut, string section) =>
        cut.Render(p => p.Add(c => c.Section, section));

    private static bool IsChecked(IRenderedComponent<AdminRequestSettingsPanel> cut, string ariaLabel) =>
        cut.Find($"[aria-label^='{ariaLabel}'] input").HasAttribute("checked");

    [Test]
    public void Load_ShouldShowTheSavedSettings_WhenTheServerAnswers()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.GeneralSection);

        IsChecked(cut, "RequestsEnabled").Should().BeFalse();
        cut.FindAll("[aria-label^='DiscoverEnabled']").Should().BeEmpty("discovery is set on the Discovery page");
        cut.FindAll("[aria-label^='DiscoverEnabled']").Should().BeEmpty("the Discover page is set on the Discovery page");
        cut.FindAll("[aria-label^='AutoApproveRequests']").Should().BeEmpty("auto-approval is a right of each kind now");

        Open(cut, AdminRequestSettingsPanel.QuotasSection);
        cut.Find("[aria-label^='MovieQuotaLimit']").GetAttribute("value").Should().Be("5");
        cut.Find("[aria-label^='SerieQuotaDays']").GetAttribute("value").Should().Be("30");

        Open(cut, AdminRequestSettingsPanel.MoviesSection);
        Rows(cut).Select(r => r.QuerySelector(".k7-entity-row__title")!.TextContent.Trim()).Should().Equal("Films", "Films 4K", "Shorts");

        Open(cut, AdminRequestSettingsPanel.SeriesSection);
        Rows(cut).Should().ContainSingle().Which.QuerySelector(".k7-entity-row__title")!.TextContent.Trim().Should().Be("Shows");
    }

    [Test]
    public void Index_ShouldListTheGroupsOfSettings_WhenSettingsAreLoaded()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx);

        cut.FindAll(".k7-settings-nav-item").Select(item => item.GetAttribute("href")).Should().Equal(
            "/admin/requests/settings/general",
            "/admin/requests/settings/quotas",
            "/admin/requests/settings/rights",
            "/admin/requests/settings/movies",
            "/admin/requests/settings/series",
            "/admin/requests/settings/music");
    }

    [Test]
    public void Index_ShouldStandAloneOnNarrowScreens_WhenTheAddressNamesNoGroup()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx);

        // Wide screens still show the first group beside the index.
        cut.Find(".k7-settings-split").ClassList.Should().NotContain("k7-settings-split--detail-open");
        cut.Find(".k7-settings-split__title").TextContent.Should().Contain("GeneralTitle");
        cut.FindAll("[aria-label^='RequestsEnabled']").Should().NotBeEmpty();
    }

    [Test]
    public void Section_ShouldShowItsGroupOnly_WhenTheAddressNamesIt()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.QuotasSection);

        cut.Find(".k7-settings-split").ClassList.Should().Contain("k7-settings-split--detail-open");
        cut.Find(".k7-settings-split__title").TextContent.Should().Contain("QuotasTitle");
        cut.FindAll("[aria-label^='MovieQuotaLimit']").Should().NotBeEmpty();
        cut.FindAll("[aria-label^='RequestsEnabled']").Should().BeEmpty();
        cut.FindAll("[data-testid='destinations-movie']").Should().BeEmpty();
    }

    [Test]
    public void Section_ShouldFallBackToTheGeneralGroup_WhenTheAddressNamesAnUnknownGroup()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, "nothing");

        cut.FindAll("[aria-label^='RequestsEnabled']").Should().NotBeEmpty();
    }

    [Test]
    public void Destinations_ShouldShowWhereEachLibraryGoes_WithItsBadges()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(Choices());

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.MoviesSection);

        var rows = Rows(cut);
        rows[0].QuerySelector(".k7-entity-row__subtitle")!.TextContent.Should().Be("Radarr - /media/movies - HD-1080p");
        Chips(rows[0]).Should().Be("ChipDefault {0}");
        Chips(rows[1]).Should().Be("ChipFolderMissing {0}", "Radarr 4K does not list /gone");
        Chips(rows[2]).Should().Be("ChipNotLinked {0}");
        _discovery.Received(1).GetArrConnectionOptionsAsync(
            Arg.Is<ArrConnectionRequest>(r => r.ServiceId == "radarr" && r.ApiKey == ""), Arg.Any<CancellationToken>());
        _discovery.Received(1).GetArrConnectionOptionsAsync(
            Arg.Is<ArrConnectionRequest>(r => r.ServiceId == "radarr-2"), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Destinations_ShouldSayAServiceIsUnreachable_AndReadItAgainOnRetry()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ArrConnectionResultDto { Success = false, Error = "Unauthorized" });

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.MoviesSection);

        Chips(Rows(cut)[0]).Should().Be("ChipDefault {0},ChipUnreachable {0}");
        cut.FindAll("[data-testid='destinations-movie-unreachable']").Should().HaveCount(2);
        Rows(cut)[0].QuerySelector(".k7-entity-row__subtitle")!.TextContent.Should().Contain("HD-1080p", "the name kept with the destination");

        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(Choices());
        cut.FindAll(".library-destinations__alert .k7-btn")[0].Click();

        Chips(Rows(cut)[0]).Should().Be("ChipDefault {0}");
        cut.FindAll("[data-testid='destinations-movie-unreachable']").Should().ContainSingle();
    }

    [Test]
    public void Destinations_ShouldSayNothingCanBeRequested_WhenNoLibraryIsLinked()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.SeriesSection);

        cut.FindAll("[data-testid='destinations-serie-none-linked']").Should().ContainSingle();
        _discovery.DidNotReceive().GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Load_ShouldShowNoFormAndAnError_WhenTheServerFails()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<DiscoverySettingsDto>(new InvalidOperationException("boom")));

        var cut = ctx.Render<AdminRequestSettingsPanel>();

        cut.FindAll(".settings-form-page").Should().BeEmpty();
        _snackbar.Received(1).Add(Arg.Is<string>(message => message.Contains("boom")), K7Severity.Error, Arg.Any<string?>());
    }

    [Test]
    public void Save_ShouldBeDisabled_WhenNothingChanged()
    {
        using var ctx = CreateContext(Settings());

        var cut = ctx.Render<AdminRequestSettingsPanel>();

        cut.Find(SaveButton).HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Save_ShouldSendTheEditedSettings_WhenFieldsChanged()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx);

        // Each group keeps its edits while another one is open: they are saved together.
        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);
        Open(cut, AdminRequestSettingsPanel.QuotasSection);
        cut.Find("[aria-label^='MovieQuotaLimit']").Change("0");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                saved.RequestsEnabled
                && saved.MovieQuotaLimit == 0
                && saved.SerieQuotaLimit == 2
                && saved.Services.Count == 3
                && saved.Services[0].HasApiKey),
            Arg.Any<CancellationToken>());
        _discovery.DidNotReceive().UpdateLibraryDestinationsAsync(
            Arg.Any<LibraryMediaType>(), Arg.Any<IReadOnlyList<LibraryDestinationDto>>(), Arg.Any<CancellationToken>());
        cut.Find(SaveButton).HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Destinations_ShouldSaveTheTypeThatChanged_AndMoveTheDefault_WhenALibraryBecomesTheDefault()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(Choices());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.MoviesSection);
        DialogReturns(new LibraryDestinationDialogResult(new LibraryDestinationDto
        {
            LibraryId = ShortsId,
            ServiceId = "radarr",
            RootFolderPath = "/media/movies-4k",
            QualityProfileId = 6,
            QualityProfileName = "Ultra-HD",
            IsDefault = true
        }));

        Rows(cut)[2].QuerySelector(".k7-entity-row")!.Click();

        Chips(Rows(cut)[0]).Should().BeEmpty("one default per type");
        Chips(Rows(cut)[2]).Should().Be("ChipDefault {0}");
        cut.Find(SaveButton).HasAttribute("disabled").Should().BeFalse();
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateLibraryDestinationsAsync(
            LibraryMediaType.Movie,
            Arg.Is<IReadOnlyList<LibraryDestinationDto>>(list =>
                list.Count == 3
                && list.Single(d => d.IsDefault).LibraryId == ShortsId
                && list.Single(d => d.LibraryId == ShortsId).RootFolderPath == "/media/movies-4k"),
            Arg.Any<CancellationToken>());
        _discovery.DidNotReceive().UpdateDiscoverySettingsAsync(Arg.Any<DiscoverySettingsDto>(), Arg.Any<CancellationToken>());
        _discovery.DidNotReceive().UpdateLibraryDestinationsAsync(
            LibraryMediaType.Serie, Arg.Any<IReadOnlyList<LibraryDestinationDto>>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Destinations_ShouldMakeAnotherLibraryTheDefault_WhenTheDefaultIsUnlinked()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.MoviesSection);
        DialogReturns(new LibraryDestinationDialogResult(null));

        Rows(cut)[0].QuerySelector(".k7-entity-row")!.Click();

        Chips(Rows(cut)[0]).Should().Be("ChipNotLinked {0}");
        Chips(Rows(cut)[1]).Should().StartWith("ChipDefault {0}");
    }

    [Test]
    public void Destinations_ShouldChangeNothing_WhenTheDialogIsCancelled()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.MoviesSection);
        DialogReturns(null);

        Rows(cut)[2].QuerySelector(".k7-entity-row")!.Click();

        cut.Find(SaveButton).HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Cancel_ShouldRestoreTheSavedDestinations()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.MoviesSection);
        DialogReturns(new LibraryDestinationDialogResult(null));
        Rows(cut)[0].QuerySelector(".k7-entity-row")!.Click();

        cut.Find(".k7-settings-action-bar__primary .k7-btn--outlined").Click();

        Chips(Rows(cut)[0]).Should().StartWith("ChipDefault {0}");
    }

    [Test]
    public void Leave_ShouldAskFirst_WhenChangesWereNotSaved()
    {
        using var ctx = CreateContext(Settings());
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var cut = ctx.Render<AdminRequestSettingsPanel>();

        // Nothing changed: leaving asks nothing.
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith("/admin/users");
        navigation.NavigateTo(AdminRequestSettingsPanel.BasePath);

        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);

        // The groups of the page share the changes.
        navigation.NavigateTo($"{AdminRequestSettingsPanel.BasePath}/{AdminRequestSettingsPanel.QuotasSection}");
        navigation.Uri.Should().EndWith(AdminRequestSettingsPanel.QuotasSection);
        _dialogs.ReceivedCalls().Should().BeEmpty();

        // Not confirmed: the page stays.
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith(AdminRequestSettingsPanel.QuotasSection);
        _dialogs.ReceivedCalls().Should().ContainSingle();

        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(K7DialogResult.Ok<bool?>(true)));
        _dialogs.ShowAsync<K7.Clients.Shared.UI.Components.Dialogs.K7MessageBoxDialog>(
            Arg.Any<string>(), Arg.Any<K7DialogParameters?>(), Arg.Any<K7DialogOptions?>()).Returns(reference);
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith("/admin/users");
    }

    [Test]
    public void Cancel_ShouldRestoreTheSavedSettings_WhenFieldsChanged()
    {
        using var ctx = CreateContext(Settings());
        var cut = ctx.Render<AdminRequestSettingsPanel>();
        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);

        cut.Find(".k7-settings-action-bar__primary .k7-btn--outlined").Click();

        IsChecked(cut, "RequestsEnabled").Should().BeFalse();
        _discovery.DidNotReceive().UpdateDiscoverySettingsAsync(Arg.Any<DiscoverySettingsDto>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Destinations_ShouldPointAtTheServicesPage_WhenNoServiceTakesThatKindOfTitle()
    {
        using var ctx = CreateContext(Settings() with { Services = [Settings().Services[0]] });

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.SeriesSection);

        cut.FindAll("[data-testid='destinations-serie-no-service']").Should().ContainSingle();
        cut.Find("[data-testid='destinations-serie'] a").GetAttribute("href").Should().Be("/admin/media-services");
    }

    [Test]
    public void General_ShouldOfferOneListOfTheRequestableKinds_OnlyWhileRequestsAreOn()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.GeneralSection);

        cut.FindAll("[data-testid='requestable-kinds']").Should().BeEmpty("requests are off as a whole");

        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);
        Options(cut, "requestable-kinds").Should().Equal("KindMovies {0}", "KindSeries {0}", "KindMusic {0}");
        cut.FindAll("[data-testid='requestable-kinds'] .k7-select-segment").Select(s => s.TextContent)
            .Should().Equal("KindMovies {0}", "KindSeries {0}", "KindMusic {0}");
        Pick(cut, "requestable-kinds", "KindMusic {0}");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                saved.RequestsEnabled
                && saved.MovieRequestsEnabled
                && saved.SerieRequestsEnabled
                && !saved.MusicRequestsEnabled),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Quotas_ShouldShowOneBorderedGroupPerKindOfMedia_UnderACalloutToTheAccounts()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.QuotasSection);

        cut.FindAll(".k7-settings-split__panel--extra").Select(panel => panel.GetAttribute("data-testid"))
            .Should().Equal("quotas-movies", "quotas-series", "quotas-music");
        cut.Find("[data-testid='quotas-music'] [aria-label^='ArtistQuotaLimit']");
        cut.Find("[data-testid='quotas-movies'] [aria-label^='MovieQuotaLimit']");
        cut.Find(".k7-alert [data-testid='quotas-per-account'] a").GetAttribute("href").Should().Be("/admin/users");
    }

    [Test]
    public void Quotas_ShouldSaveTheApprovalThresholdOfEachKind_OffOrTwoAccountsAtLeast()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.QuotasSection);

        cut.Find("[data-testid='quotas-movies'] [data-testid='approval-threshold-movies'] [aria-label^='ApprovalThreshold']").Change("3");
        cut.Find("[data-testid='quotas-series'] [data-testid='approval-threshold-series'] [aria-label^='ApprovalThreshold']").Change("1");
        cut.Find("[data-testid='quotas-music'] [data-testid='approval-threshold-music'] [aria-label^='ApprovalThreshold']").Change("500");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                saved.MovieApprovalThreshold == 3
                && saved.SerieApprovalThreshold == ApprovalThresholdRules.Min
                && saved.MusicApprovalThreshold == ApprovalThresholdRules.Max),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Merge_ShouldCarryTheApprovalThresholds()
    {
        var edited = Settings() with { MovieApprovalThreshold = 2, SerieApprovalThreshold = 4, MusicApprovalThreshold = 6 };

        var merged = AdminRequestSettingsPanel.Merge(Settings(), edited);

        merged.MovieApprovalThreshold.Should().Be(2);
        merged.SerieApprovalThreshold.Should().Be(4);
        merged.MusicApprovalThreshold.Should().Be(6);
    }

    [Test]
    public void General_ShouldSayRequestsStartFromDiscover()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.GeneralSection);

        cut.Find(".k7-alert [data-testid='requests-start-in-discover'] a").GetAttribute("href")
            .Should().Be(AdminRequestSettingsPanel.DiscoverSettingsPath);
    }

    [Test]
    public void Rights_ShouldPointAtTheAccounts_AndExplainTheFollowWhileWatching()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.RightsSection);

        cut.Find(".k7-alert [data-testid='rights-per-account'] a").GetAttribute("href").Should().Be("/admin/users");
        cut.Find("[data-testid='rights-series-watching-hint']").TextContent.Should().Contain("RightSerieWatchingHint");
        cut.FindAll(".k7-settings-split__panel--extra").Select(p => p.GetAttribute("data-testid"))
            .Should().Equal("rights-panel-movies", "rights-panel-series", "rights-panel-music", "rights-panel-shared");
        cut.Find("[data-testid='rights-panel-movies'] [data-testid='rights-movies']");
        cut.Find("[data-testid='rights-panel-series'] [data-testid='rights-series']");
        cut.Find("[data-testid='rights-panel-music'] [data-testid='rights-music']");
        cut.Find("[data-testid='rights-panel-music'] [data-testid='rights-music-kinds']");
        cut.Find("[data-testid='rights-panel-shared'] [data-testid='rights-auto-approval']");
        cut.Find("[data-testid='rights-panel-shared'] [data-testid='rights-profile']");
    }

    [Test]
    public void Rights_ShouldShowTheAutoApprovalOfEveryKindSaved()
    {
        using var ctx = CreateContext(Settings() with { DefaultRequestRights = new() { AutoApproval = [.. MediaRequestRights.AutoApproval] } });

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.RightsSection);

        cut.FindAll("[data-testid='rights-auto-approval'] .k7-select-segment").Select(s => s.TextContent)
            .Should().Equal("KindMovies {0}", "KindSeries {0}", "KindMusic {0}");
    }

    [Test]
    public void Rights_ShouldSaveTheAutoApprovalOfTheKindsPicked()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.RightsSection);
        cut.FindAll("[data-testid='rights-auto-approval'] .k7-select-segment").Should().BeEmpty("nothing is accepted at once by default");

        Pick(cut, "rights-auto-approval", "KindSeries {0}");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.DefaultRequestRights.AutoApproval.SequenceEqual(new[] { MediaRequestRights.SerieAuto })),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Rights_ShouldSwitchTheRightToRequestMovies()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.RightsSection);

        IsChecked(cut, "RightsMovies").Should().BeTrue("movies can be requested by default");
        cut.Find("[aria-label^='RightsMovies'] input").Change(false);
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.DefaultRequestRights.Movies.Count == 0
                && saved.DefaultRequestRights.Series.SequenceEqual(MediaRequestRights.Series)),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Quotas_ShouldCountArtistsApartFromAlbums_AndStayWithinTheBoundsOfTheServer()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.QuotasSection);

        cut.Find("[aria-label^='ArtistQuotaLimit']").Change("3");
        cut.Find("[aria-label^='MusicQuotaLimit']").Change("5000");
        cut.Find("[aria-label^='ArtistQuotaDays']").Change("0");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                saved.ArtistQuotaLimit == 3 && saved.MusicQuotaLimit == 1000 && saved.ArtistQuotaDays == 1),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Save_ShouldKeepAServiceAddedOnItsOwnPageMeanwhile()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.GeneralSection);
        var added = new MediaServiceDto { Id = "lidarr", Kind = MediaServiceKinds.Lidarr, Name = "Lidarr", BaseUrl = "http://lidarr:8686", HasApiKey = true };
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>())
            .Returns(Settings() with { Services = [.. Settings().Services, added] });

        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.RequestsEnabled && saved.Services.Count == 4 && saved.Services[3] == added),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Save_ShouldKeepTheSwitchesOfTheDiscoveryPage_WhenTheyChangedMeanwhile()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.QuotasSection);
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>())
            .Returns(Settings() with { DiscoverEnabled = false, CatalogCacheHours = 1, MusicPreviewsEnabled = false });

        cut.Find("[aria-label^='MovieQuotaLimit']").Change("9");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                saved.MovieQuotaLimit == 9
                && !saved.DiscoverEnabled
                && saved.CatalogCacheHours == 1
                && !saved.MusicPreviewsEnabled),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Rights_ShouldOfferEveryMusicRight_AndSaveTheOnesKept()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.RightsSection);

        Options(cut, "rights-music").Should().Equal(
            "RightMusicDiscography {0}", "RightMusicAlbum {0}", "RightMusicFollow {0}");

        // Every right is given by default: picking one takes it away.
        Pick(cut, "rights-music", "RightMusicFollow {0}");
        cut.Find(SaveButton).Click();

        string[] expected = [MediaRequestRights.MusicDiscography, MediaRequestRights.MusicAlbum, .. MediaRequestRights.MusicReleaseKindRights];
        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.DefaultRequestRights.Music.SequenceEqual(expected)),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Rights_ShouldOfferEveryKindOfRelease_AndSaveTheOnesKept()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.RightsSection);

        Options(cut, "rights-music-kinds").Should().Equal(
            "RightMusicKindAlbum {0}", "RightMusicKindEp {0}", "RightMusicKindSingle {0}");

        // Every kind is given by default: picking one takes it away.
        Pick(cut, "rights-music-kinds", "RightMusicKindEp {0}");
        Pick(cut, "rights-music-kinds", "RightMusicKindSingle {0}");
        cut.Find(SaveButton).Click();

        string[] expected = [.. MediaRequestRights.MusicRequests, MediaRequestRights.MusicKindAlbum];
        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.DefaultRequestRights.Music.SequenceEqual(expected)),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Rights_ShouldKeepOneKindOfRelease()
    {
        using var ctx = CreateContext(Settings() with
        {
            DefaultRequestRights = new MediaRequestRightsDto { Music = [MediaRequestRights.MusicAlbum, MediaRequestRights.MusicKindAlbum] }
        });
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.RightsSection);

        Pick(cut, "rights-music-kinds", "RightMusicKindAlbum {0}");

        cut.Find("[data-testid='rights-music-kinds'] .k7-select-text").TextContent.Should().Contain("RightMusicKindAlbum",
            "forbidding music is the choice of the music rights, not of the kinds");
    }

    [Test]
    public void Rights_ShouldOfferEverySeriesRight_AndSaveTheOnesKept()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.RightsSection);

        Options(cut, "rights-series").Should().Equal(
            "RightSerieWhole {0}", "RightSerieSeason {0}", "RightSerieUpcoming {0}", "RightSerieWatching {0}");

        Pick(cut, "rights-series", "RightSerieWhole {0}");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                saved.DefaultRequestRights.Series.SequenceEqual(new[]
                {
                    MediaRequestRights.SerieSeason, MediaRequestRights.SerieUpcoming, MediaRequestRights.SerieWatching
                })
                && saved.DefaultRequestRights.Music.SequenceEqual(MediaRequestRights.Music)),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Header_ShouldLeadBackToTheQueue()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.QuotasSection);

        cut.Find("[data-testid='request-settings-back']").GetAttribute("href").Should().Be("/admin/requests");
    }

    [Test]
    public void General_ShouldSaveTheSwitchOfProblemReports()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.GeneralSection);
        IsChecked(cut, "IssuesEnabled").Should().BeFalse();

        cut.Find("[data-testid='issues-enabled'] input").Change(true);
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.IssuesEnabled && !saved.RequestsEnabled),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Index_ShouldKeepOnlyTheGeneralGroup_WhenOnlyProblemReportsAreOn()
    {
        using var ctx = CreateContext(Settings() with { IssuesEnabled = true });

        var cut = RenderSection(ctx, AdminRequestSettingsPanel.QuotasSection);

        cut.FindAll(".k7-settings-nav-item").Select(item => item.GetAttribute("href"))
            .Should().Equal("/admin/requests/settings/general");
        cut.FindAll("[aria-label^='MovieQuotaLimit']").Should().BeEmpty("quotas only count requests");
        cut.FindAll("[data-testid='issues-enabled']").Should().NotBeEmpty();
    }

    [Test]
    public void Save_ShouldKeepTheSwitchOfProblemReports_WhenOtherFieldsChange()
    {
        using var ctx = CreateContext(Settings() with { RequestsEnabled = true, IssuesEnabled = true });
        var cut = RenderSection(ctx, AdminRequestSettingsPanel.QuotasSection);

        cut.Find("[aria-label^='MovieQuotaLimit']").Change("9");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.MovieQuotaLimit == 9 && saved.IssuesEnabled),
            Arg.Any<CancellationToken>());
    }
}
