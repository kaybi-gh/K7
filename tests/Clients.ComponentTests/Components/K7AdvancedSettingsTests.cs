using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Clients.Shared.UI.Pages;
using K7.Clients.Shared.UI.Pages.Admin;
using K7.Shared;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7AdvancedSettingsTests
{
    private const string SettingId = "video-player.skipBackSeconds";

    private BunitContext _ctx = null!;
    private IDeviceStorageService _storage = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = new BunitContext();
        _ctx.Services.AddLogging();
        _ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        _storage = Substitute.For<IDeviceStorageService>();
        _ctx.Services.AddSingleton(_storage);
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [Test]
    public void Options_ShouldBeFoldedUntilAsked_AndTheDeviceRemembers()
    {
        var cut = Render();
        cut.FindAll("#option").Should().BeEmpty();

        cut.Find("button").Click();

        cut.FindAll("#option").Should().ContainSingle();
        _storage.Received(1).Set(PreferenceKeys.SHOW_ADVANCED_SETTINGS, true);
    }

    [Test]
    public void Options_ShouldBeShown_WhenTheDeviceRemembersThem()
    {
        _storage.Get(PreferenceKeys.SHOW_ADVANCED_SETTINGS, false).Returns(true);

        Render().FindAll("#option").Should().ContainSingle();
    }

    [Test]
    public void Options_ShouldUnfoldWithoutRemembering_WhenALinkLeadsToOneOfThem()
    {
        var cut = Render();

        _ctx.Services.GetRequiredService<NavigationManager>().NavigateTo($"/settings/video-playback/controls#{SettingIds.Anchor(SettingId)}");

        cut.WaitForAssertion(() => cut.FindAll("#option").Should().ContainSingle());
        _storage.DidNotReceive().Set(PreferenceKeys.SHOW_ADVANCED_SETTINGS, Arg.Any<bool>());
    }

    [Test]
    public void Toggle_ShouldCountTheChoicesOfTheAccount_WhileFolded()
    {
        var choice = new SettingOverrideDto { Section = InheritedSettingsSectionNames.VideoPlayer, Name = "skipBackSeconds", Value = 15, Inherited = 30 };

        Render().FindAll(".k7-chip").Should().BeEmpty();
        Render(new SettingOverrides([choice], _ => Task.CompletedTask)).Find("button").TextContent.Should().Contain("1");
    }

    [TestCase("/admin/advanced", "/admin/transcoding")]
    [TestCase("/admin/video-playback/transcoding", "/admin/transcoding")]
    [TestCase("/admin/general", "/admin/shares/link-previews")]
    [TestCase("/admin/advanced/link-previews", "/admin/shares/link-previews")]
    [TestCase("/admin/navigation/home", "/admin/interface/home")]
    [TestCase("/admin/navigation/discover", "/admin/interface/discover")]
    [TestCase("/admin/interface/navigation", "/admin/navigation/shortcuts")]
    [TestCase("/admin/interface/theme-songs", "/admin/video-playback/theme-songs")]
    public void FormerAddress_ShouldLeadToTheNewPage(string former, string expected)
    {
        var navigation = _ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(former);

        _ctx.Render<AdminMovedPages>();

        new Uri(navigation.Uri).AbsolutePath.Should().Be(expected);
    }

    [TestCase("/settings/interface/theme-songs", "/settings/video-playback/theme-songs")]
    [TestCase("/settings/interface/navigation", "/settings/navigation/shortcuts")]
    public void FormerPersonalAddress_ShouldLeadToTheNewPage(string former, string expected)
    {
        var navigation = _ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(former);

        _ctx.Render<SettingsMovedPages>();

        new Uri(navigation.Uri).AbsolutePath.Should().Be(expected);
    }

    private IRenderedComponent<CascadingValue<SettingOverrides?>> Render(SettingOverrides? overrides = null) =>
        _ctx.Render<CascadingValue<SettingOverrides?>>(parameters => parameters
            .Add(p => p.Value, overrides)
            .AddChildContent<K7AdvancedSettings>(advanced => advanced
                .Add(p => p.SettingIds, [SettingId])
                .AddChildContent("<div id=\"option\"></div>")));
}
