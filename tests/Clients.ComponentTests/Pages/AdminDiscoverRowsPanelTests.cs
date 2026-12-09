using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

/// <summary>
/// The Discover page of the server at <c>/admin/interface/discover</c>: its own settings (once a
/// page of their own) first, then the default rows, one action bar for both.
/// </summary>
[TestFixture]
public class AdminDiscoverRowsPanelTests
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
        _discovery.GetDefaultDiscoveryPreferencesAsync(Arg.Any<CancellationToken>())
            .Returns(_ => DiscoveryPreferencesRules.Normalize(null));
        ctx.Services.AddSingleton(_discovery);

        _snackbar = Substitute.For<IK7Snackbar>();
        ctx.Services.AddSingleton(_snackbar);

        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IUserAdminService>());
        ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());
        _dialogs = Substitute.For<IK7DialogService>();
        ctx.Services.AddSingleton(_dialogs);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(KeyLocalizer<>));
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        return ctx;
    }

    private static DiscoverySettingsDto Settings() => new()
    {
        DiscoverEnabled = true,
        RequestsEnabled = false,
        MovieQuotaLimit = 5,
        Services =
        [
            new MediaServiceDto { Id = "radarr", Kind = MediaServiceKinds.Radarr, Name = "Radarr", BaseUrl = "http://radarr:7878", HasApiKey = true }
        ],
        MovieRoute = new MediaServiceRouteDto { ServiceId = "radarr", QualityProfileId = 4, RootFolderPath = "/media/movies" }
    };

    private static bool IsChecked(IRenderedComponent<AdminDiscoverRowsPanel> cut, string ariaLabel) =>
        cut.Find($"[aria-label^='{ariaLabel}'] input").HasAttribute("checked");

    private static IRenderedComponent<K7Select<MediaType>> KindsSelect(IRenderedComponent<AdminDiscoverRowsPanel> cut) =>
        cut.FindComponent<K7Select<MediaType>>();

    [Test]
    public void Load_ShouldShowTheSettingsOfThePageFirst_ThenTheRows_AndNothingOfTheRequests()
    {
        using var ctx = CreateContext(Settings());

        var cut = ctx.Render<AdminDiscoverRowsPanel>();

        IsChecked(cut, "DiscoverEnabled").Should().BeTrue();
        IsChecked(cut, "MusicPreviewsEnabled").Should().BeTrue();
        KindsSelect(cut).Instance.Values.Should().Equal(MediaType.Movie, MediaType.Serie, MediaType.MusicAlbum);
        cut.Markup.IndexOf("data-testid=\"discovery-settings\"", StringComparison.Ordinal)
            .Should().BeLessThan(cut.Markup.IndexOf("discovery-rows-editor", StringComparison.Ordinal), "the group of the page comes first");
        cut.FindAll(".k7-settings-split__panel--extra [data-testid='discovery-settings']").Should().ContainSingle("it is a bordered group of its own");
        cut.FindAll("[aria-label^='RequestsEnabled']").Should().BeEmpty("requests have their own settings");
        cut.FindAll("[aria-label^='MovieQuotaLimit']").Should().BeEmpty();
    }

    [Test]
    public void Load_ShouldLinkToTheSettingsOfTheRequests()
    {
        using var ctx = CreateContext(Settings());

        var cut = ctx.Render<AdminDiscoverRowsPanel>();

        cut.Find("[data-testid='discovery-requests-link']").GetAttribute("href").Should().Be("/admin/requests/settings");
    }

    [Test]
    public void DiscoverOff_ShouldHideTheKindsAndTheRows()
    {
        using var ctx = CreateContext(Settings() with { DiscoverEnabled = false });

        var cut = ctx.Render<AdminDiscoverRowsPanel>();

        cut.FindAll("[data-testid='discover-kinds']").Should().BeEmpty();
        cut.FindAll(".discovery-rows-editor").Should().BeEmpty();
        cut.Find("[data-testid='discover-off']");

        cut.Find("[aria-label^='DiscoverEnabled'] input").Change(true);

        cut.Find("[data-testid='discover-kinds']");
        cut.Find(".discovery-rows-editor");
    }

    [Test]
    public async Task Kinds_ShouldBeOneSelect_WhoseKindsAreTheTabsOfTheRows()
    {
        using var ctx = CreateContext(Settings());
        var cut = ctx.Render<AdminDiscoverRowsPanel>();
        cut.FindAll(".discovery-rows-editor .k7-button-group-item").Should().HaveCount(3);

        await cut.InvokeAsync(() => KindsSelect(cut).Instance.ValuesChanged.InvokeAsync([MediaType.MusicAlbum]));

        cut.FindAll(".discovery-rows-editor .k7-button-group").Should().BeEmpty("one kind leaves nothing to pick");
        cut.Find("[data-testid='discovery-rows-music']");
        cut.Find(SaveButton).Click();

        await _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => !saved.MovieDiscoverEnabled && !saved.SerieDiscoverEnabled && saved.MusicDiscoverEnabled),
            Arg.Any<CancellationToken>());
        await _discovery.DidNotReceive().UpdateDefaultDiscoveryPreferencesAsync(Arg.Any<DiscoveryPreferencesDto>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Save_ShouldSaveTheSettingsAndTheRows_WithOneActionBar()
    {
        using var ctx = CreateContext(Settings());
        var cut = ctx.Render<AdminDiscoverRowsPanel>();
        cut.FindAll(".k7-settings-action-bar").Should().ContainSingle();

        cut.Find("[aria-label^='MusicPreviewsEnabled'] input").Change(false);
        var row = cut.FindComponents<K7Switch>().First(s => s.Instance.AriaLabel?.StartsWith("KindTrending ", StringComparison.Ordinal) == true);
        await cut.InvokeAsync(() => row.Instance.ValueChanged.InvokeAsync(false));
        cut.Find(SaveButton).Click();

        await _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved => !saved.MusicPreviewsEnabled), Arg.Any<CancellationToken>());
        await _discovery.Received(1).UpdateDefaultDiscoveryPreferencesAsync(
            Arg.Is<DiscoveryPreferencesDto>(saved => saved.MovieRows.Any(r => r.Kind == DiscoveryRowKinds.Trending && !r.Enabled)),
            Arg.Any<CancellationToken>());
        cut.Find(SaveButton).HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public async Task Reset_ShouldPutBackOnlyTheRows()
    {
        using var ctx = CreateContext(Settings());
        var cut = ctx.Render<AdminDiscoverRowsPanel>();

        await cut.InvokeAsync(() => cut.FindComponent<K7SettingsActionBar>().Instance.OnResetToDefaults.InvokeAsync());

        await _discovery.Received(1).ResetDefaultDiscoveryPreferencesAsync(Arg.Any<CancellationToken>());
        await _discovery.DidNotReceive().UpdateDiscoverySettingsAsync(Arg.Any<DiscoverySettingsDto>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Load_ShouldShowNoFormAndAnError_WhenTheServerFails()
    {
        using var ctx = CreateContext(Settings());
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<DiscoverySettingsDto>(new InvalidOperationException("boom")));

        var cut = ctx.Render<AdminDiscoverRowsPanel>();

        cut.FindAll("[data-testid='discovery-settings']").Should().BeEmpty();
        cut.FindAll(".discovery-rows-editor").Should().BeEmpty();
        cut.FindAll(".k7-settings-action-bar").Should().BeEmpty("there is nothing to save");
        _snackbar.Received(1).Add(Arg.Is<string>(message => message.Contains("boom")), K7Severity.Error, Arg.Any<string?>());
    }

    [Test]
    public async Task Save_ShouldSendTheCacheDuration_WhenAnotherOneIsChosen()
    {
        using var ctx = CreateContext(Settings());
        var cut = ctx.Render<AdminDiscoverRowsPanel>();
        var cache = cut.FindComponent<K7Select<int>>();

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

        var cut = ctx.Render<AdminDiscoverRowsPanel>();

        cut.Find(SaveButton).HasAttribute("disabled").Should().BeTrue();
    }

    [Test]
    public void Save_ShouldKeepWhatTheOtherPagesSavedMeanwhile()
    {
        using var ctx = CreateContext(Settings());
        var cut = ctx.Render<AdminDiscoverRowsPanel>();
        var added = new MediaServiceDto { Id = "lidarr", Kind = MediaServiceKinds.Lidarr, Name = "Lidarr", BaseUrl = "http://lidarr:8686", HasApiKey = true };
        _discovery.GetDiscoverySettingsAsync(Arg.Any<CancellationToken>()).Returns(Settings() with
        {
            RequestsEnabled = true,
            MovieQuotaLimit = 9,
            DefaultRequestRights = new MediaRequestRightsDto { Music = [MediaRequestRights.MusicAlbum] },
            Services = [.. Settings().Services, added]
        });

        cut.Find("[aria-label^='DiscoverEnabled'] input").Change(false);
        cut.Find(SaveButton).Click();

        _discovery.Received(1).UpdateDiscoverySettingsAsync(
            Arg.Is<DiscoverySettingsDto>(saved =>
                !saved.DiscoverEnabled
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
        var cut = ctx.Render<AdminDiscoverRowsPanel>();
        cut.Find("[aria-label^='DiscoverEnabled'] input").Change(false);

        cut.Find(".k7-settings-action-bar__primary .k7-btn--outlined").Click();

        IsChecked(cut, "DiscoverEnabled").Should().BeTrue();
        _discovery.DidNotReceive().UpdateDiscoverySettingsAsync(Arg.Any<DiscoverySettingsDto>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Leave_ShouldAskFirst_WhenChangesWereNotSaved()
    {
        using var ctx = CreateContext(Settings());
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var cut = ctx.Render<AdminDiscoverRowsPanel>();

        // Nothing changed: leaving asks nothing.
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith("/admin/users");
        navigation.NavigateTo(AdminDiscoverRowsPanel.BasePath);

        cut.Find("[aria-label^='DiscoverEnabled'] input").Change(false);

        // Not confirmed: the page stays.
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith(AdminDiscoverRowsPanel.BasePath);
        _dialogs.ReceivedCalls().Should().ContainSingle();

        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(K7DialogResult.Ok<bool?>(true)));
        _dialogs.ShowAsync<K7.Clients.Shared.UI.Components.Dialogs.K7MessageBoxDialog>(
            Arg.Any<string>(), Arg.Any<K7DialogParameters?>(), Arg.Any<K7DialogOptions?>()).Returns(reference);
        navigation.NavigateTo("/admin/users");
        navigation.Uri.Should().EndWith("/admin/users");
    }

    [TestCase(null, "/admin/interface/discover")]
    [TestCase("quotas", "/admin/requests/settings/quotas")]
    [TestCase("movies", "/admin/requests/settings/movies")]
    [TestCase("Series", "/admin/requests/settings/series")]
    [TestCase("music", "/admin/requests/settings/music")]
    [TestCase("features", "/admin/interface/discover")]
    [TestCase("anything", "/admin/interface/discover")]
    public void FormerAddress_ShouldLeadWhereItsSettingsLiveNow(string? section, string expected)
    {
        using var ctx = CreateContext(Settings());
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();

        ctx.Render<AdminDiscoveryRedirect>(p => p.Add(c => c.Section, section));

        navigation.Uri.Should().EndWith(expected);
    }

    /// <summary>Each key is its own text, followed by its first argument so a formatted value stays visible.</summary>
    private sealed class KeyLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, $"{name} {{0}}");

        public LocalizedString this[string name, params object[] arguments] => new(name, $"{name} {string.Join(" ", arguments)}");

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
