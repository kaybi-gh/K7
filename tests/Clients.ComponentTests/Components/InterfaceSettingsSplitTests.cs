using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Constants;
using K7.Shared;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class InterfaceSettingsSplitTests
{
    [Test]
    public void Index_ShouldListTheSameSubPagesInTheSameOrder_ForPersonalSettingsAndServerDefaults()
    {
        var personal = SubPages(admin: false, InterfaceSettingsSections.SettingsBasePath);
        var server = SubPages(admin: true, InterfaceSettingsSections.AdminBasePath);

        server.Should().Equal(personal);
        personal.Should().Equal(
            InterfaceSettingsSections.Appearance,
            InterfaceSettingsSections.Home,
            InterfaceSettingsSections.Discover,
            InterfaceSettingsSections.MediaPages,
            InterfaceSettingsSections.Cards,
            InterfaceSettingsSections.AudioPlayer,
            InterfaceSettingsSections.VideoPlayer);
    }

    [Test]
    public void Index_ShouldHaveNoEntryForThemeSongs()
    {
        // They are a sub-page of the video playback settings, on both sides.
        SubPages(admin: true, InterfaceSettingsSections.AdminBasePath)
            .Should().NotContain(VideoSettingsSections.ThemeSongs);
    }

    [Test]
    public void Index_ShouldHaveNoDiscoverEntry_WhenThePageIsOffForTheAccount()
    {
        SubPages(admin: false, InterfaceSettingsSections.SettingsBasePath, discover: false)
            .Should().NotContain(InterfaceSettingsSections.Discover).And.Contain(InterfaceSettingsSections.Home);

        // The default of the server can be prepared before the page is turned on.
        SubPages(admin: true, InterfaceSettingsSections.AdminBasePath, discover: false)
            .Should().Contain(InterfaceSettingsSections.Discover);
    }

    [Test]
    public void Index_ShouldOnlyOfferTheLook_WhenTheAccountIsAGuest()
    {
        SubPages(admin: false, InterfaceSettingsSections.SettingsBasePath, role: Roles.Guest).Should().Equal(
            InterfaceSettingsSections.Appearance,
            InterfaceSettingsSections.MediaPages,
            InterfaceSettingsSections.Cards,
            InterfaceSettingsSections.AudioPlayer,
            InterfaceSettingsSections.VideoPlayer);
    }

    [Test]
    public async Task Index_ShouldKeepTheDiscoverEntry_WhileTheServerIsAskedAgain()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddLocalization();
        var access = Substitute.For<IFeatureAccessService>();
        access.GetRoleAsync().Returns(Roles.User);
        ctx.Services.AddSingleton(access);
        var answer = new TaskCompletionSource<DiscoveryAvailabilityDto>();
        var discovery = Substitute.For<IDiscoveryService>();
        discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>()).Returns(
            _ => Task.FromResult(new DiscoveryAvailabilityDto { DiscoverAllowed = true }),
            _ => answer.Task);
        var memory = new SettingsPageMemory(new MemoryStorage(), new SignedIn(), discovery);
        ctx.Services.AddSingleton(memory);
        await memory.RefreshDiscoverAllowedAsync();

        var cut = ctx.Render<InterfaceSettingsSplit>(p => p.Add(c => c.Section, InterfaceSettingsSections.Home));

        const string entry = $".k7-settings-nav-item[href='{InterfaceSettingsSections.SettingsBasePath}/{InterfaceSettingsSections.Discover}']";
        cut.FindAll(entry).Should().ContainSingle();

        answer.SetResult(new DiscoveryAvailabilityDto { DiscoverAllowed = false });
        cut.WaitForAssertion(() => cut.FindAll(entry).Should().BeEmpty());
    }

    [Test]
    public async Task Memory_ShouldKeepItsAnswers_WhenTheAppStartsAgain()
    {
        var storage = new MemoryStorage();
        var memory = new SettingsPageMemory(storage, new SignedIn(), Discovery(allowed: true));
        await memory.RefreshDiscoverAllowedAsync();
        await memory.SaveLanguageAsync(new SettingsLanguageChoice("fr", IsOwn: true));

        var restarted = await new SettingsPageMemory(storage, new SignedIn(), Discovery(allowed: true)).LoadAsync();

        restarted.DiscoverAllowed.Should().BeTrue();
        restarted.Language.Should().Be(new SettingsLanguageChoice("fr", IsOwn: true));
    }

    [Test]
    public async Task Memory_ShouldBeEmpty_WhenAnotherAccountLeftIt()
    {
        var storage = new MemoryStorage();
        var memory = new SettingsPageMemory(storage, new SignedIn(), Discovery(allowed: true));
        await memory.RefreshDiscoverAllowedAsync();

        storage.Set(PreferenceKeys.LAST_ACTIVE_USER_ID, "someone-else");

        (await memory.LoadAsync()).DiscoverAllowed.Should().BeNull();
    }

    [Test]
    public async Task Memory_ShouldKeepTheLastAnswer_WhenTheServerCannotBeReached()
    {
        var storage = new MemoryStorage();
        await new SettingsPageMemory(storage, new SignedIn(), Discovery(allowed: true)).RefreshDiscoverAllowedAsync();
        var unreachable = Substitute.For<IDiscoveryService>();
        unreachable.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<DiscoveryAvailabilityDto>(new HttpRequestException()));

        (await new SettingsPageMemory(storage, new SignedIn(), unreachable).RefreshDiscoverAllowedAsync()).Should().BeTrue();
    }

    private static IDiscoveryService Discovery(bool allowed)
    {
        var discovery = Substitute.For<IDiscoveryService>();
        discovery.GetDiscoveryAvailabilityAsync(Arg.Any<CancellationToken>())
            .Returns(new DiscoveryAvailabilityDto { DiscoverEnabled = allowed, DiscoverAllowed = allowed });
        return discovery;
    }

    private sealed class SignedIn : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new System.Security.Claims.ClaimsPrincipal()));
    }

    /// <summary>The storage of a device where an account was picked.</summary>
    private sealed class MemoryStorage : IDeviceStorageService
    {
        private readonly Dictionary<string, object?> _values = new() { [PreferenceKeys.LAST_ACTIVE_USER_ID.Name] = "me" };

        public T? Get<T>(PreferenceKey<T> key, T? defaultValue = default) =>
            _values.TryGetValue(key.Name, out var value) && value is T typed ? typed : defaultValue;

        public void Set<T>(PreferenceKey<T> key, T value) => _values[key.Name] = value;

        public void Remove<T>(PreferenceKey<T> key) => _values.Remove(key.Name);

        public void ClearAllPreferences() => _values.Clear();
    }

    private static List<string> SubPages(bool admin, string basePath, bool discover = true, string role = Roles.User)
    {
        using var ctx = new BunitContext();
        ctx.Services.AddLocalization();
        var access = Substitute.For<IFeatureAccessService>();
        access.GetRoleAsync().Returns(role);
        ctx.Services.AddSingleton(access);
        ctx.Services.AddSingleton(Discovery(discover));
        ctx.Services.AddSingleton<IDeviceStorageService>(new MemoryStorage());
        ctx.Services.AddSingleton<AuthenticationStateProvider>(new SignedIn());
        ctx.Services.AddSingleton<SettingsPageMemory>();
        var cut = ctx.Render<InterfaceSettingsSplit>(p => p
            .Add(c => c.Section, InterfaceSettingsSections.Appearance)
            .Add(c => c.Admin, admin)
            .AddChildContent("<span>form</span>"));

        return [.. cut.FindAll(".k7-settings-nav-item")
            .Select(item => item.GetAttribute("href")!)
            .Select(href => href[(basePath.Length + 1)..])];
    }
}
