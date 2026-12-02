using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Pages;

/// <summary>Link previews sub-page of <see cref="AdminGeneralPanel"/>: the content switches and their example.</summary>
[TestFixture]
public class AdminLinkPreviewsPanelTests
{
    private const string Example = "[data-testid='link-preview-example']";

    private IServerPreferencesService _preferences = null!;

    private BunitContext CreateContext(ServerFeatureFlagsDto flags)
    {
        var ctx = new BunitContext();

        _preferences = Substitute.For<IServerPreferencesService>();
        _preferences.GetServerFeatureFlagsAsync(Arg.Any<CancellationToken>()).Returns(flags);
        ctx.Services.AddSingleton(_preferences);

        var serverInfo = Substitute.For<IServerInfoService>();
        serverInfo.GetServerInfoAsync(Arg.Any<CancellationToken>()).Returns(new ServerInfoDto());
        ctx.Services.AddSingleton(serverInfo);

        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());
        ctx.Services.AddSingleton(new ThemeService());
        AddLocalizer<AdminGeneralPanel>(ctx);
        AddLocalizer<SharedResource>(ctx);
        AddLocalizer<InterfaceSettingsSplit>(ctx);
        AddLocalizer<AdvancedSettingsSplit>(ctx);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/admin/advanced/link-previews");
        return ctx;
    }

    private static void AddLocalizer<T>(BunitContext ctx)
    {
        var localizer = Substitute.For<IStringLocalizer<T>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);
    }

    [Test]
    public void Page_ShouldSayThatSettingsDoNotReachLinksAlreadySent()
    {
        using var ctx = CreateContext(new ServerFeatureFlagsDto());

        ctx.Render<AdminGeneralPanel>().Find("[data-testid='link-preview-not-retroactive']")
            .TextContent.Should().Be("LinkPreviewsNotRetroactive");
    }

    [Test]
    public void Example_ShouldShowTitleOverviewAndArtwork_WhenNothingIsWithheld()
    {
        using var ctx = CreateContext(new ServerFeatureFlagsDto());

        var example = ctx.Render<AdminGeneralPanel>().Find(Example);

        example.QuerySelector(".link-preview-example__title")!.TextContent.Should().Be("ExampleTitle");
        example.QuerySelector(".link-preview-example__description")!.TextContent.Should().Be("ExampleDescription");
        example.QuerySelector(".link-preview-example__artwork").Should().NotBeNull();
        example.QuerySelector(".link-preview-example__card").Should().BeNull();
    }

    [Test]
    public void Example_ShouldShowTypeServerDescriptionAndCard_WhenEverythingIsWithheld()
    {
        using var ctx = CreateContext(new ServerFeatureFlagsDto
        {
            LinkPreviewShowsArtwork = false,
            LinkPreviewShowsTitle = false,
            LinkPreviewShowsDescription = false
        });

        var example = ctx.Render<AdminGeneralPanel>().Find(Example);

        example.QuerySelector(".link-preview-example__title")!.TextContent.Should().Be("ExampleType");
        example.QuerySelector(".link-preview-example__description")!.TextContent.Should().Be("ExampleServerDescription");
        example.QuerySelector(".link-preview-example__artwork").Should().BeNull();
        example.QuerySelector(".link-preview-example__card").Should().NotBeNull();
    }

    [Test]
    public void Switches_ShouldAllBeOff_WhenLinkPreviewsWereTurnedOffBeforeTheSettingsExisted()
    {
        using var ctx = CreateContext(new ServerFeatureFlagsDto { MediaLinkPreviewsEnabled = false });

        var cut = ctx.Render<AdminGeneralPanel>();

        cut.Find("[aria-label='LinkPreviewTitle'] input").HasAttribute("checked").Should().BeFalse();
        cut.Find("[aria-label='LinkPreviewArtwork'] input").HasAttribute("checked").Should().BeFalse();
        cut.Find("[aria-label='LinkPreviewDescription'] input").HasAttribute("checked").Should().BeFalse();
        cut.Find($"{Example} .link-preview-example__title").TextContent.Should().Be("ExampleType");
    }

    [Test]
    public void Save_ShouldTurnLinkPreviewsBackOnWithOnlyTheChosenPart_WhenTheyWereOff()
    {
        using var ctx = CreateContext(new ServerFeatureFlagsDto { MediaLinkPreviewsEnabled = false });
        var cut = ctx.Render<AdminGeneralPanel>();

        cut.Find("[aria-label='LinkPreviewTitle'] input").Change(true);

        _preferences.Received(1).UpdateServerFeatureFlagsAsync(
            Arg.Is<ServerFeatureFlagsDto>(saved =>
                saved.MediaLinkPreviewsEnabled
                && saved.LinkPreviewShowsTitle
                && !saved.LinkPreviewShowsArtwork
                && !saved.LinkPreviewShowsDescription),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Example_ShouldFollowTheSwitch_WhenTheTitleIsTurnedOff()
    {
        using var ctx = CreateContext(new ServerFeatureFlagsDto { PublicSharesEnabled = true });
        var cut = ctx.Render<AdminGeneralPanel>();

        cut.Find("[aria-label='LinkPreviewTitle'] input").Change(false);

        cut.Find($"{Example} .link-preview-example__title").TextContent.Should().Be("ExampleType");
        _preferences.Received(1).UpdateServerFeatureFlagsAsync(
            Arg.Is<ServerFeatureFlagsDto>(saved =>
                !saved.LinkPreviewShowsTitle
                && saved.LinkPreviewShowsArtwork
                && saved.PublicSharesEnabled),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Save_ShouldTurnSharePreviewsOff_WhenTheirSwitchIsTurnedOff()
    {
        using var ctx = CreateContext(new ServerFeatureFlagsDto());
        var cut = ctx.Render<AdminGeneralPanel>();

        cut.Find("[aria-label='ShareLinkPreviews'] input").Change(false);

        _preferences.Received(1).UpdateServerFeatureFlagsAsync(
            Arg.Is<ServerFeatureFlagsDto>(saved => !saved.ShareLinkPreviewsEnabled && saved.LinkPreviewShowsTitle),
            Arg.Any<CancellationToken>());
    }
}
