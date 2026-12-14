using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>The rows of the Discover page of the account, at <c>/settings/interface/discover</c>.</summary>
[TestFixture]
public class SettingsDiscoverPageTests
{
    private IDiscoveryService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _service = DiscoveryTestSetup.CreateService();
        _service.GetDiscoveryPreferencesAsync(Arg.Any<CancellationToken>()).Returns(_ => DiscoveryPreferencesRules.Normalize(null));
    }

    private BunitContext CreateContext()
    {
        var ctx = DiscoveryTestSetup.CreateContext(_service);
        ctx.Services.AddSingleton(Substitute.For<IUserAdminService>());
        return ctx;
    }

    /// <summary>The account may see <paramref name="allowed"/>, shown by default unless <paramref name="defaults"/> says otherwise.</summary>
    private void Allow(IReadOnlyList<string> allowed, IReadOnlyList<string>? defaults = null, DiscoveryVisibilityDto? visibility = null)
    {
        var shown = (visibility ?? new()).Shown(allowed, defaults ?? allowed);
        var hidden = visibility?.Hidden ?? false;
        _service.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(new DiscoveryAvailabilityDto
        {
            DiscoverEnabled = !hidden && shown.Count > 0,
            DiscoverAllowed = allowed.Count > 0,
            AllowedDiscoverKinds = allowed,
            DefaultDiscoverKinds = defaults ?? allowed,
            Visibility = visibility ?? new(),
            MovieDiscoverEnabled = !hidden && shown.Contains(MediaRequestRights.MovieDiscover),
            SerieDiscoverEnabled = !hidden && shown.Contains(MediaRequestRights.SerieDiscover),
            MusicDiscoverEnabled = !hidden && shown.Contains(MediaRequestRights.MusicDiscover)
        });
    }

    private static void PickKind(IRenderedComponent<SettingsDiscoverPage> cut, string option) =>
        cut.FindAll("[data-testid='discovery-visibility-kinds'] .k7-select-option").Single(o => o.TextContent.Trim() == option).Click();

    [Test]
    public void Rows_ShouldOfferATabPerKindTheServerSuggestsToTheAccount()
    {
        Allow([MediaRequestRights.SerieDiscover, MediaRequestRights.MusicDiscover]);
        using var ctx = CreateContext();

        var cut = ctx.Render<SettingsDiscoverPage>();

        cut.WaitForAssertion(() => cut.FindAll(".discovery-rows-editor .k7-button-group-item")
            .Select(item => item.TextContent.Trim()).Should().Equal("Series", "Music"));
        cut.Find("[data-testid='discovery-rows-series']");
    }

    [Test]
    public void Rows_ShouldOfferNoTabs_WhenTheAccountIsSuggestedOneKind()
    {
        Allow([MediaRequestRights.MusicDiscover]);
        using var ctx = CreateContext();

        var cut = ctx.Render<SettingsDiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discovery-rows-music']"));
        cut.FindAll(".discovery-rows-editor .k7-button-group").Should().BeEmpty();
        cut.FindAll(".discovery-content-editor").Should().ContainSingle("the languages and the hidden titles stay global");
    }

    [Test]
    public void Render_ShouldSayDiscoverIsUnavailable_WhenTheAccountMayNotSeeIt()
    {
        Allow([]);
        using var ctx = CreateContext();

        var cut = ctx.Render<SettingsDiscoverPage>();

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("DisabledTitle"));
        cut.FindAll("[data-testid='discovery-visibility']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldOfferOnlyTheKindsTheAccountMayPick()
    {
        Allow([MediaRequestRights.MovieDiscover, MediaRequestRights.MusicDiscover]);
        using var ctx = CreateContext();

        var cut = ctx.Render<SettingsDiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discovery-visibility-kinds']"));
        cut.FindAll("[data-testid='discovery-visibility-kinds'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().Equal("KindMovies", "KindMusic");
    }

    [Test]
    public void HideKind_ShouldSaveTheHiddenKind_AndDropItsTab()
    {
        Allow([MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover]);
        using var ctx = CreateContext();
        var cut = ctx.Render<SettingsDiscoverPage>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='discovery-visibility-kinds']"));

        PickKind(cut, "KindSeries");

        _service.Received(1).UpdateDiscoveryVisibilityAsync(
            Arg.Is<DiscoveryVisibilityDto>(v => !v.Hidden && v.HiddenKinds!.SequenceEqual(new[] { MediaRequestRights.SerieDiscover })),
            Arg.Any<CancellationToken>());
        cut.FindAll(".discovery-rows-editor .k7-button-group").Should().BeEmpty("one kind is left");
        cut.Find("[data-testid='discovery-rows-movies']");
    }

    [Test]
    public void HidePage_ShouldSaveIt_AndFoldTheRows()
    {
        Allow([MediaRequestRights.MovieDiscover]);
        using var ctx = CreateContext();
        var cut = ctx.Render<SettingsDiscoverPage>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='discovery-visibility-page']"));

        cut.Find("[data-testid='discovery-visibility-page'] input").Change(false);

        _service.Received(1).UpdateDiscoveryVisibilityAsync(
            Arg.Is<DiscoveryVisibilityDto>(v => v.Hidden && v.HiddenKinds == null), Arg.Any<CancellationToken>());
        cut.FindAll(".discovery-rows-editor").Should().BeEmpty();
        cut.FindAll("[data-testid='discovery-visibility-kinds']").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldOfferTheSettings_WhenTheAccountHidDiscover()
    {
        Allow([MediaRequestRights.MovieDiscover], visibility: new DiscoveryVisibilityDto { Hidden = true });
        using var ctx = CreateContext();

        var cut = ctx.Render<SettingsDiscoverPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='discovery-visibility-page']"));
        cut.Markup.Should().NotContain("DisabledTitle");
        cut.FindAll(".discovery-rows-editor").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldMarkTheKindsTheServerDoesNotSuggest_ForAnAdministrator()
    {
        Allow(MediaRequestRights.Discover, defaults: [MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover]);
        using var ctx = CreateContext();
        var cut = ctx.Render<SettingsDiscoverPage>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='discovery-visibility-kinds']"));

        cut.FindAll("[data-testid='discovery-visibility-kinds'] .k7-select-option").Select(o => o.TextContent.Trim())
            .Should().Equal("KindMovies", "KindSeries", "KindOffOnServer");
        PickKind(cut, "KindOffOnServer");

        _service.Received(1).UpdateDiscoveryVisibilityAsync(
            Arg.Is<DiscoveryVisibilityDto>(v => v.HiddenKinds != null && v.HiddenKinds.Count == 0), Arg.Any<CancellationToken>());
        cut.FindAll(".discovery-rows-editor .k7-button-group-item").Should().HaveCount(3);
    }

    [Test]
    public async Task Reset_ShouldForgetWhatTheAccountChoseToSee()
    {
        Allow([MediaRequestRights.MovieDiscover, MediaRequestRights.SerieDiscover],
            visibility: new DiscoveryVisibilityDto { HiddenKinds = [MediaRequestRights.SerieDiscover] });
        using var ctx = CreateContext();
        var cut = ctx.Render<SettingsDiscoverPage>();
        cut.WaitForAssertion(() => cut.Find("[data-testid='discovery-visibility-kinds']"));

        cut.FindAll("[data-testid='discovery-rows-series']").Should().BeEmpty();

        // The bar confirms first: what it calls once confirmed is the page's own reset.
        await cut.InvokeAsync(() => cut.FindComponent<K7SettingsActionBar>().Instance.OnResetToDefaults.InvokeAsync());

        cut.WaitForAssertion(() => _service.Received(1).ResetDiscoveryVisibilityAsync(Arg.Any<CancellationToken>()));
        cut.WaitForAssertion(() => cut.FindAll(".discovery-rows-editor .k7-button-group-item").Should().HaveCount(2));
    }
}
