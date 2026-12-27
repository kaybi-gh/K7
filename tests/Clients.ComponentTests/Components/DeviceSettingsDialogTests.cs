using System.Text.Json.Serialization.Metadata;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class DeviceSettingsDialogTests
{
    private BunitContext _ctx = null!;
    private IDeviceStorageService _storage = null!;
    private IPageFilterStorage _pageFilters = null!;

    [SetUp]
    public void SetUp()
    {
        _storage = Substitute.For<IDeviceStorageService>();
        // An absent key gives back the default it is asked for.
        _storage.Get(Arg.Any<PreferenceKey<bool>>(), Arg.Any<bool>()).Returns(call => call.ArgAt<bool>(1));
        _storage.Get(Arg.Any<PreferenceKey<double>>(), Arg.Any<double>()).Returns(call => call.ArgAt<double>(1));
        _storage.Get(Arg.Any<PreferenceKey<float>>(), Arg.Any<float>()).Returns(call => call.ArgAt<float>(1));
        _storage.Get(Arg.Any<PreferenceKey<long>>(), Arg.Any<long>()).Returns(call => call.ArgAt<long>(1));
        _storage.Get(Arg.Any<PreferenceKey<int>>(), Arg.Any<int>()).Returns(call => call.ArgAt<int>(1));

        _pageFilters = Substitute.For<IPageFilterStorage>();
        _ctx = new BunitContext();
        _ctx.Services.AddLogging();
        _ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        _ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        _ctx.Services.AddSingleton(_storage);
        _ctx.Services.AddSingleton(_pageFilters);
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [Test]
    public void Dialog_ShouldShowNoTable_WhenTheDeviceStoresNothing()
    {
        var cut = _ctx.Render<DeviceSettingsDialog>();

        cut.FindAll("[role='table']").Should().BeEmpty();
    }

    [Test]
    public void Dialog_ShouldGroupSettingsAndLinkTheOnesWithAPage_WhenTheDeviceStoresSome()
    {
        _storage.Get(PreferenceKeys.VIDEO_AUDIO_PASSTHROUGH, Arg.Any<bool>()).Returns(true);
        _storage.Get(PreferenceKeys.PAGE_SIDEBAR_COLLAPSED, Arg.Any<bool>()).Returns(true);

        var cut = _ctx.Render<DeviceSettingsDialog>();

        cut.FindAll("[role='table']").Should().HaveCount(2);
        cut.FindAll("a").Should().ContainSingle()
            .Which.GetAttribute("href").Should().StartWith("/settings/video-playback/advanced#");
    }

    [Test]
    public void Dialog_ShouldLinkThemeSongsToTheVideoSettings_WhenTheyAreOffOnTheDevice()
    {
        _storage.Get(PreferenceKeys.THEME_SONGS_DISABLED_ON_DEVICE, Arg.Any<bool>()).Returns(true);

        var cut = _ctx.Render<DeviceSettingsDialog>();

        cut.FindAll("a").Should().ContainSingle()
            .Which.GetAttribute("href").Should().StartWith("/settings/video-playback/theme-songs#");
    }

    [Test]
    public void Dialog_ShouldListTheSound_WhenItWasChosenOnTheDevice()
    {
        _storage.Get(PreferenceKeys.DEVICE_SOUND, Arg.Any<string?>()).Returns("""{"LimiterEnabled":false,"LoudnessPreampDb":2}""");

        var cut = _ctx.Render<DeviceSettingsDialog>();

        cut.FindAll("a").Should().HaveCount(2)
            .And.OnlyContain(link => link.GetAttribute("href")!.StartsWith("/settings/audio-player/sound#"));
    }

    [Test]
    public void Dialog_ShouldNameTheListsWithFilters_WhenTheDeviceRemembersSome()
    {
        Remember(ListFilterKeys.AdminUsers, new AdminUsersFilterState(Search: "bob"));
        Remember(ListFilterKeys.AdminLibraries, new AdminLibrariesFilterState(Search: "films"));
        // Cleared filters are remembered too, and change nothing.
        Remember(ListFilterKeys.AdminNotifications, new AdminNotificationsFilterState());

        var cut = _ctx.Render<DeviceSettingsDialog>();

        cut.FindAll(".setting-overrides__value--own").Should().ContainSingle()
            .Which.TextContent.Split(", ").Should().HaveCount(2);
    }

    [Test]
    public void ListFilterKeys_ShouldAllBeCleared_WhenAListIsAdded()
    {
        var keys = typeof(ListFilterKeys).GetFields().Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!);

        ListFilterKeys.All.Should().BeEquivalentTo(keys);
    }

    private void Remember<T>(string key, T filters) where T : class =>
        _pageFilters.LoadAsync(key, Arg.Any<JsonTypeInfo<T>>(), Arg.Any<CancellationToken>()).Returns(filters);
}
