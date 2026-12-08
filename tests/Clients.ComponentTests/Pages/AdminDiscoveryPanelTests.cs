using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Pages.Admin.Components;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

[TestFixture]
public class AdminDiscoveryPanelTests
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
        ctx.Services.AddSingleton(_discovery);

        _snackbar = Substitute.For<IK7Snackbar>();
        ctx.Services.AddSingleton(_snackbar);

        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        _dialogs = Substitute.For<IK7DialogService>();
        ctx.Services.AddSingleton(_dialogs);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        AddLocalizer<AdminDiscoveryPanel>(ctx);
        AddLocalizer<MediaRouteSettings>(ctx);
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
        WatchlistEnabled = true,
        DiscoverEnabled = true,
        RequestsEnabled = false,
        AutoApproveRequests = false,
        MovieQuotaLimit = 5,
        MovieQuotaDays = 7,
        SerieQuotaLimit = 2,
        SerieQuotaDays = 30,
        Services =
        [
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", HasApiKey = true },
            new MediaServiceDto { Id = "radarr-2", Kind = MediaServiceKinds.Radarr, Name = "Radarr 4K", BaseUrl = "http://radarr-4k:7878", HasApiKey = true },
            new MediaServiceDto { Id = "sonarr", Kind = MediaServiceKinds.Sonarr, Name = "Sonarr", BaseUrl = "http://sonarr:8989", HasApiKey = true }
        ],
        MovieRoute = new MediaServiceRouteDto { ServiceId = "radarr", QualityProfileId = 4, RootFolderPath = "/media/movies" }
    };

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

    private static List<string> Options(IRenderedComponent<AdminDiscoveryPanel> cut, string testId) =>
        [.. cut.FindAll($"[data-testid='{testId}'] .k7-select-option").Select(option => option.TextContent.Trim())];

    private static void Pick(IRenderedComponent<AdminDiscoveryPanel> cut, string testId, string option) =>
        cut.FindAll($"[data-testid='{testId}'] .k7-select-option").Single(o => o.TextContent.Trim() == option).Click();

    private static IRenderedComponent<AdminDiscoveryPanel> RenderSection(BunitContext ctx, string? section = null) =>
        ctx.Render<AdminDiscoveryPanel>(p => p.Add(c => c.Section, section));

    private static void Open(IRenderedComponent<AdminDiscoveryPanel> cut, string section) =>
        cut.Render(p => p.Add(c => c.Section, section));

    private static bool IsChecked(IRenderedComponent<AdminDiscoveryPanel> cut, string ariaLabel) =>
        cut.Find($"[aria-label^='{ariaLabel}'] input").HasAttribute("checked");

    [Test]
    public void Load_ShouldShowTheSavedSettings_WhenTheServerAnswers()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminDiscoveryPanel.FeaturesSection);

        IsChecked(cut, "WatchlistEnabled").Should().BeTrue();
        IsChecked(cut, "DiscoverEnabled").Should().BeTrue();
        IsChecked(cut, "RequestsEnabled").Should().BeFalse();
        IsChecked(cut, "AutoApproveRequests").Should().BeFalse();

        Open(cut, AdminDiscoveryPanel.QuotasSection);
        cut.Find("[aria-label^='MovieQuotaLimit']").GetAttribute("value").Should().Be("5");
        cut.Find("[aria-label^='SerieQuotaDays']").GetAttribute("value").Should().Be("30");

        Open(cut, AdminDiscoveryPanel.MoviesSection);
        cut.Find("[data-testid='route-movie-service'] .k7-select-text").TextContent.Trim().Should().Be("Radarr");

        Open(cut, AdminDiscoveryPanel.SeriesSection);
        cut.Find("[data-testid='route-serie-service'] .k7-select-text").TextContent.Should().Contain("NoneSelected");
        cut.FindAll("[data-testid='route-serie-profile']").Should().BeEmpty("a profile belongs to a service");
    }

    [Test]
    public void Index_ShouldListTheGroupsOfSettings_WhenSettingsAreLoaded()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx);

        cut.FindAll(".k7-settings-nav-item").Select(item => item.GetAttribute("href")).Should().Equal(
            "/admin/discovery/features",
            "/admin/discovery/quotas",
            "/admin/discovery/movies",
            "/admin/discovery/series",
            "/admin/discovery/music");
    }

    [Test]
    public void Index_ShouldStandAloneOnNarrowScreens_WhenTheAddressNamesNoGroup()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx);

        // Wide screens still show the first group beside the index.
        cut.Find(".k7-settings-split").ClassList.Should().NotContain("k7-settings-split--detail-open");
        cut.Find(".k7-settings-split__title").TextContent.Should().Contain("FeaturesTitle");
        cut.FindAll("[aria-label^='WatchlistEnabled']").Should().NotBeEmpty();
    }

    [Test]
    public void Section_ShouldShowItsGroupOnly_WhenTheAddressNamesIt()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminDiscoveryPanel.QuotasSection);

        cut.Find(".k7-settings-split").ClassList.Should().Contain("k7-settings-split--detail-open");
        cut.Find(".k7-settings-split__title").TextContent.Should().Contain("QuotasTitle");
        cut.FindAll("[aria-label^='MovieQuotaLimit']").Should().NotBeEmpty();
        cut.FindAll("[aria-label^='WatchlistEnabled']").Should().BeEmpty();
        cut.FindAll("[data-testid='route-movie']").Should().BeEmpty();
    }

    [Test]
    public void Section_ShouldFallBackToTheFeatures_WhenTheAddressNamesAnUnknownGroup()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, "nothing");

        cut.FindAll("[aria-label^='WatchlistEnabled']").Should().NotBeEmpty();
    }

    [Test]
    public void Route_ShouldKeepTheSavedProfileAndFolderInTheSelects_WhenTheServiceDoesNotAnswer()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ArrConnectionResultDto { Success = false, Error = "Unauthorized" });

        var cut = RenderSection(ctx, AdminDiscoveryPanel.MoviesSection);

        cut.Find("[data-testid='route-movie-error']").TextContent.Should().Contain("LoadFailed Radarr Unauthorized");
        cut.Find("[data-testid='route-movie-profile'] .k7-select-text").TextContent.Should().Contain("ProfileById 4");
        cut.Find("[data-testid='route-movie-folder'] .k7-select-text").TextContent.Should().Contain("/media/movies");
    }

    [Test]
    public void Load_ShouldShowNoFormAndAnError_WhenTheServerFails()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<DiscoverySettingsDto>(new InvalidOperationException("boom")));

        var cut = ctx.Render<AdminDiscoveryPanel>();

        cut.FindAll(".settings-form-page").Should().BeEmpty();
        _snackbar.Received(1).Add(Arg.Is<string>(message => message.Contains("boom")), K7Severity.Error, Arg.Any<string?>());
    }

    [Test]
    public async Task Save_ShouldSendTheCacheDuration_WhenAnotherOneIsChosen()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminDiscoveryPanel.FeaturesSection);
        var cache = cut.FindComponent<K7.Clients.Shared.UI.Components.K7Select<int>>();

        cache.Instance.Value.Should().Be(DiscoveryCacheRules.DefaultHours);
        cut.Markup.Should().Contain("CatalogCacheHour").And.Contain("CatalogCacheDays 7");
        await cut.InvokeAsync(() => cache.Instance.ValueChanged.InvokeAsync(1));
        cut.Find(SaveButton).Click();

        await _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(settings => settings.CatalogCacheHours == 1), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Save_ShouldBeDisabled_WhenNothingChanged()
    {
        using var ctx = CreateContext(Settings());

        var cut = ctx.Render<AdminDiscoveryPanel>();

        cut.Find(SaveButton).HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Save_ShouldSendTheEditedSettings_WhenFieldsChanged()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(Choices());
        var cut = RenderSection(ctx);

        // Each group keeps its edits while another one is open: they are saved together.
        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);
        Open(cut, AdminDiscoveryPanel.QuotasSection);
        cut.Find("[aria-label^='MovieQuotaLimit']").Change("0");
        Open(cut, AdminDiscoveryPanel.SeriesSection);
        Pick(cut, "route-serie-service", "Sonarr");
        Pick(cut, "route-serie-profile", "Ultra-HD");
        Pick(cut, "route-serie-folder", "/media/movies-4k");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                saved.RequestsEnabled
                && saved.WatchlistEnabled
                && saved.MovieQuotaLimit == 0
                && saved.SerieQuotaLimit == 2
                && saved.SerieRoute == new MediaServiceRouteDto { ServiceId = "sonarr", QualityProfileId = 6, RootFolderPath = "/media/movies-4k" }
                && saved.MovieRoute == Settings().MovieRoute
                && saved.Services.Count == 3
                && saved.Services[0].HasApiKey),
            Arg.Any<CancellationToken>());
        cut.Find(SaveButton).HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Leave_ShouldAskFirst_WhenChangesWereNotSaved()
    {
        using var ctx = CreateContext(Settings());
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var cut = ctx.Render<AdminDiscoveryPanel>();

        // Nothing changed: leaving asks nothing.
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith("/admin/users");
        navigation.NavigateTo(AdminDiscoveryPanel.BasePath);

        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);

        // The groups of the page share the changes.
        navigation.NavigateTo($"{AdminDiscoveryPanel.BasePath}/{AdminDiscoveryPanel.QuotasSection}");
        navigation.Uri.Should().EndWith(AdminDiscoveryPanel.QuotasSection);
        _dialogs.ReceivedCalls().Should().BeEmpty();

        // Not confirmed: the page stays.
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith(AdminDiscoveryPanel.QuotasSection);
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
        var cut = ctx.Render<AdminDiscoveryPanel>();
        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);

        cut.Find(".k7-settings-action-bar__primary .k7-btn--outlined").Click();

        IsChecked(cut, "RequestsEnabled").Should().BeFalse();
        _discovery.DidNotReceive().UpdateDiscoverySettingsAsync(Arg.Any<DiscoverySettingsDto>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Route_ShouldReadTheProfilesAndFoldersOfTheChosenService_WhenItsGroupOpens()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(Choices());

        var cut = RenderSection(ctx, AdminDiscoveryPanel.MoviesSection);

        _discovery.Received(1).GetArrConnectionOptionsAsync(
            Arg.Is<ArrConnectionRequest>(request =>
                request.BaseUrl == "http://radarr:7878" && request.ApiKey == "" && request.ServiceId == "radarr"),
            Arg.Any<CancellationToken>());
        Options(cut, "route-movie-profile").Should().Contain(["HD-1080p", "Ultra-HD"]);
        cut.Find("[data-testid='route-movie-profile'] .k7-select-text").TextContent.Should().Contain("HD-1080p");
        Options(cut, "route-movie-folder").Should().Contain(["/media/movies", "/media/movies-4k"]);
        cut.FindAll("[data-testid='route-movie-incomplete']").Should().BeEmpty();
    }

    [Test]
    public void Route_ShouldOfferOnlyTheServicesThatTakeThatKindOfTitle()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminDiscoveryPanel.MoviesSection);
        Options(cut, "route-movie-service").Should().Equal("NoneSelected {0}", "Radarr", "Radarr 4K");

        Open(cut, AdminDiscoveryPanel.SeriesSection);
        Options(cut, "route-serie-service").Should().Equal("NoneSelected {0}", "Sonarr");
    }

    [Test]
    public void Route_ShouldSaveTheChosenProfile_WhenOneIsPicked()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(Choices());
        var cut = RenderSection(ctx, AdminDiscoveryPanel.MoviesSection);

        Pick(cut, "route-movie-profile", "Ultra-HD");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.MovieRoute.ServiceId == "radarr" && saved.MovieRoute.QualityProfileId == 6),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Route_ShouldStartWithoutProfileAndFolder_AndReadTheNewService_WhenAnotherOneIsChosen()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>()).Returns(Choices());
        var cut = RenderSection(ctx, AdminDiscoveryPanel.MoviesSection);

        Pick(cut, "route-movie-service", "Radarr 4K");

        _discovery.Received(1).GetArrConnectionOptionsAsync(
            Arg.Is<ArrConnectionRequest>(request => request.BaseUrl == "http://radarr-4k:7878" && request.ApiKey == "" && request.ServiceId == "radarr-2"),
            Arg.Any<CancellationToken>());
        cut.Find("[data-testid='route-movie-profile'] .k7-select-text").TextContent.Should().Contain("NotSelected");
        cut.FindAll("[data-testid='route-movie-incomplete']").Should().ContainSingle();
        cut.Find(SaveButton).Click();
        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.MovieRoute == new MediaServiceRouteDto { ServiceId = "radarr-2" }),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Route_ShouldSendNothingAnymore_WhenNoServiceIsChosen()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminDiscoveryPanel.MoviesSection);

        Pick(cut, "route-movie-service", "NoneSelected {0}");
        cut.Find(SaveButton).Click();

        cut.FindAll("[data-testid='route-movie-profile']").Should().BeEmpty();
        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.MovieRoute == new MediaServiceRouteDto() && saved.Services.Count == 3),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Route_ShouldPointAtTheServicesPage_WhenNoServiceTakesThatKindOfTitle()
    {
        using var ctx = CreateContext(Settings() with { Services = [Settings().Services[0]] });

        var cut = RenderSection(ctx, AdminDiscoveryPanel.SeriesSection);

        cut.FindAll("[data-testid='route-serie-none']").Should().ContainSingle();
        cut.FindAll("[data-testid='route-serie-service']").Should().BeEmpty();
        cut.Find("[data-testid='route-serie'] a").GetAttribute("href").Should().Be("/admin/media-services");
        _discovery.DidNotReceive().GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Route_ShouldAskLidarrForAMetadataProfile_AndSaveItWithTheMusicRoute()
    {
        var settings = Settings();
        settings = settings with
        {
            Services =
            [
                .. settings.Services,
                new MediaServiceDto { Id = "lidarr", Kind = MediaServiceKinds.Lidarr, Name = "Lidarr", BaseUrl = "http://lidarr:8686", ApiKey = "lidarr-test-key" }
            ],
            MusicRoute = new MediaServiceRouteDto { ServiceId = "lidarr", QualityProfileId = 4, RootFolderPath = "/media/movies" }
        };
        using var ctx = CreateContext(settings);
        _discovery.GetArrConnectionOptionsAsync(Arg.Any<ArrConnectionRequest>(), Arg.Any<CancellationToken>())
            .Returns(Choices() with { MetadataProfiles = [new ArrQualityProfileDto { Id = 2, Name = "Standard" }] });
        var cut = RenderSection(ctx, AdminDiscoveryPanel.MusicSection);

        _discovery.Received().GetArrConnectionOptionsAsync(
            Arg.Is<ArrConnectionRequest>(request => request.Kind == MediaServiceKinds.Lidarr), Arg.Any<CancellationToken>());
        Options(cut, "route-music-service").Should().Contain("Lidarr").And.NotContain("Radarr");
        cut.Markup.Should().Contain("IncompleteMusic", "the route has no metadata profile yet");

        Pick(cut, "route-music-metadata", "Standard");
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.MusicRoute.ServiceId == "lidarr" && saved.MusicRoute.MetadataProfileId == 2),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Features_ShouldOfferOneSwitchPerKindOfMedia_OnlyUnderAFeatureThatIsOn()
    {
        using var ctx = CreateContext(Settings());

        var cut = RenderSection(ctx, AdminDiscoveryPanel.FeaturesSection);

        IsChecked(cut, "MovieDiscoverEnabled").Should().BeTrue();
        cut.FindAll("[aria-label^='MusicRequestsEnabled']").Should().BeEmpty("requests are off as a whole");

        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);
        cut.Find("[aria-label^='MusicRequestsEnabled'] input").Change(false);
        cut.Find("[aria-label^='SerieDiscoverEnabled'] input").Change(false);
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                saved.RequestsEnabled
                && saved.MovieRequestsEnabled
                && !saved.MusicRequestsEnabled
                && saved.MovieDiscoverEnabled
                && !saved.SerieDiscoverEnabled),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Quotas_ShouldCountArtistsApartFromAlbums_AndStayWithinTheBoundsOfTheServer()
    {
        using var ctx = CreateContext(Settings());
        var cut = RenderSection(ctx, AdminDiscoveryPanel.QuotasSection);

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
        var cut = RenderSection(ctx, AdminDiscoveryPanel.FeaturesSection);
        var added = new MediaServiceDto { Id = "lidarr", Kind = MediaServiceKinds.Lidarr, Name = "Lidarr", BaseUrl = "http://lidarr:8686", HasApiKey = true };
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>())
            .Returns(Settings() with { Services = [.. Settings().Services, added] });

        cut.Find("[aria-label^='RequestsEnabled'] input").Change(true);
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.RequestsEnabled && saved.Services.Count == 4 && saved.Services[3] == added),
            Arg.Any<CancellationToken>());
    }
}
