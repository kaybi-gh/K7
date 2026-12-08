using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI;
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
        ctx.Services.AddSingleton(localizer);
    }

    private static DiscoverySettingsDto Settings() => new()
    {
        WatchlistEnabled = true,
        DiscoverEnabled = true,
        RequestsEnabled = false,
        MovieQuotaLimit = 5,
        Services =
        [
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", HasApiKey = true }
        ],
        MovieRoute = new MediaServiceRouteDto { ServiceId = "radarr", QualityProfileId = 4, RootFolderPath = "/media/movies" }
    };

    private static bool IsChecked(IRenderedComponent<AdminDiscoveryPanel> cut, string ariaLabel) =>
        cut.Find($"[aria-label^='{ariaLabel}'] input").HasAttribute("checked");

    [Test]
    public void Load_ShouldShowTheSwitchesOfThePage_AndNothingOfTheRequests()
    {
        using var ctx = CreateContext(Settings());

        var cut = ctx.Render<AdminDiscoveryPanel>();

        IsChecked(cut, "WatchlistEnabled").Should().BeTrue();
        IsChecked(cut, "DiscoverEnabled").Should().BeTrue();
        IsChecked(cut, "MovieDiscoverEnabled").Should().BeTrue();
        IsChecked(cut, "MusicPreviewsEnabled").Should().BeTrue();
        cut.FindAll(".k7-settings-split").Should().BeEmpty("the page is one form");
        cut.FindAll("[aria-label^='RequestsEnabled']").Should().BeEmpty("requests have their own settings");
        cut.FindAll("[aria-label^='MovieQuotaLimit']").Should().BeEmpty();
        cut.FindAll("[data-testid='route-movie']").Should().BeEmpty();
    }

    [Test]
    public void Header_ShouldLinkToTheSettingsOfTheRequests()
    {
        using var ctx = CreateContext(Settings());

        var cut = ctx.Render<AdminDiscoveryPanel>();

        cut.Find("[data-testid='discovery-requests-link']").GetAttribute("href").Should().Be("/admin/requests/settings");
    }

    [Test]
    public void Discover_ShouldOfferOneSwitchPerKindOfMedia_OnlyWhileThePageIsOn()
    {
        using var ctx = CreateContext(Settings() with { DiscoverEnabled = false });

        var cut = ctx.Render<AdminDiscoveryPanel>();

        cut.FindAll("[aria-label^='SerieDiscoverEnabled']").Should().BeEmpty();
        cut.Find("[aria-label^='DiscoverEnabled'] input").Change(true);
        cut.Find("[aria-label^='SerieDiscoverEnabled'] input").Change(false);
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => saved.DiscoverEnabled && saved.MovieDiscoverEnabled && !saved.SerieDiscoverEnabled),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Load_ShouldShowNoFormAndAnError_WhenTheServerFails()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<DiscoverySettingsDto>(new InvalidOperationException("boom")));

        var cut = ctx.Render<AdminDiscoveryPanel>();

        cut.FindAll("[data-testid='discovery-settings']").Should().BeEmpty();
        cut.FindAll(".k7-settings-action-bar").Should().BeEmpty("there is nothing to save");
        _snackbar.Received(1).Add(Arg.Is<string>(message => message.Contains("boom")), K7Severity.Error, Arg.Any<string?>());
    }

    [Test]
    public async Task Save_ShouldSendTheCacheDuration_WhenAnotherOneIsChosen()
    {
        using var ctx = CreateContext(Settings());
        var cut = ctx.Render<AdminDiscoveryPanel>();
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
    public void Save_ShouldKeepWhatTheOtherPagesSavedMeanwhile()
    {
        using var ctx = CreateContext(Settings());
        var cut = ctx.Render<AdminDiscoveryPanel>();
        var added = new MediaServiceDto { Id = "lidarr", Kind = MediaServiceKinds.Lidarr, Name = "Lidarr", BaseUrl = "http://lidarr:8686", HasApiKey = true };
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>()).Returns(Settings() with
        {
            RequestsEnabled = true,
            MovieQuotaLimit = 9,
            DefaultRequestRights = new MediaRequestRightsDto { Music = [MediaRequestRights.MusicAlbum] },
            Services = [.. Settings().Services, added]
        });

        cut.Find("[aria-label^='WatchlistEnabled'] input").Change(false);
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                !saved.WatchlistEnabled
                && saved.RequestsEnabled
                && saved.MovieQuotaLimit == 9
                && saved.DefaultRequestRights.Music.SequenceEqual(new[] { MediaRequestRights.MusicAlbum })
                && saved.Services.Count == 2
                && saved.Services[1] == added),
            Arg.Any<CancellationToken>());
        cut.Find(SaveButton).HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Cancel_ShouldRestoreTheSavedSettings_WhenFieldsChanged()
    {
        using var ctx = CreateContext(Settings());
        var cut = ctx.Render<AdminDiscoveryPanel>();
        cut.Find("[aria-label^='WatchlistEnabled'] input").Change(false);

        cut.Find(".k7-settings-action-bar__primary .k7-btn--outlined").Click();

        IsChecked(cut, "WatchlistEnabled").Should().BeTrue();
        _discovery.DidNotReceive().UpdateDiscoverySettingsAsync(Arg.Any<DiscoverySettingsDto>(), Arg.Any<CancellationToken>());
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

        cut.Find("[aria-label^='WatchlistEnabled'] input").Change(false);

        // Not confirmed: the page stays.
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith(AdminDiscoveryPanel.BasePath);
        _dialogs.ReceivedCalls().Should().ContainSingle();

        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(K7DialogResult.Ok<bool?>(true)));
        _dialogs.ShowAsync<K7.Clients.Shared.UI.Components.Dialogs.K7MessageBoxDialog>(
            Arg.Any<string>(), Arg.Any<K7DialogParameters?>(), Arg.Any<K7DialogOptions?>()).Returns(reference);
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith("/admin/users");
    }

    [TestCase("quotas", "/admin/requests/settings/quotas")]
    [TestCase("movies", "/admin/requests/settings/movies")]
    [TestCase("Series", "/admin/requests/settings/series")]
    [TestCase("music", "/admin/requests/settings/music")]
    [TestCase("features", "/admin/discovery")]
    [TestCase("anything", "/admin/discovery")]
    public void OlderAddress_ShouldLeadWhereItsGroupLivesNow(string section, string expected)
    {
        using var ctx = CreateContext(Settings());
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();

        ctx.Render<AdminDiscoveryPanel>(p => p.Add(c => c.Section, section));

        navigation.Uri.Should().EndWith(expected);
    }
}
