using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components.Players;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class FullScreenMusicPlayerTests
{
    [Test]
    public void BrowserBack_ShouldCloseThePlayerAndKeepThePage_WhenPlayerIsOpen()
    {
        var audio = CreateAudioService();
        using var ctx = CreateContext(audio, isHistoryBack: true);
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var uri = navigation.Uri;
        ctx.Render<FullScreenMusicPlayer>();

        navigation.NavigateTo("/previous");

        navigation.Uri.Should().Be(uri);
        audio.Received(1).ToggleFullScreen();
    }

    [Test]
    public void BrowserBack_ShouldKeepThePlayerOpen_WhenItClosedAMenuOrDialog()
    {
        var audio = CreateAudioService();
        using var ctx = CreateContext(audio, isHistoryBack: true, closesMenuOrDialog: true);
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        var uri = navigation.Uri;
        ctx.Render<FullScreenMusicPlayer>();

        navigation.NavigateTo("/previous");

        navigation.Uri.Should().Be(uri);
        audio.DidNotReceive().ToggleFullScreen();
    }

    [Test]
    public void Navigation_ShouldGoThrough_WhenItIsNotABrowserBack()
    {
        var audio = CreateAudioService();
        using var ctx = CreateContext(audio, isHistoryBack: false);
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        ctx.Render<FullScreenMusicPlayer>();

        navigation.NavigateTo("/next");

        navigation.Uri.Should().EndWith("/next");
        audio.DidNotReceive().ToggleFullScreen();
    }

    private static IAudioPlayerService CreateAudioService()
    {
        var track = new AudioQueueItem
        {
            IndexedFileId = Guid.NewGuid(),
            MediaId = Guid.NewGuid(),
            Title = "Test Track",
            Artist = "Test Artist",
            AlbumTitle = "Test Album"
        };
        var audio = Substitute.For<IAudioPlayerService>();
        audio.IsFullScreenVisible.Returns(true);
        audio.CurrentTrack.Returns(track);
        audio.CurrentPlayingTrack.Returns(track);
        audio.CurrentDisplayedTrack.Returns(track);
        return audio;
    }

    private static BunitContext CreateContext(
        IAudioPlayerService audio,
        bool isHistoryBack,
        bool closesMenuOrDialog = false)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.JSInterop.Setup<bool>("K7.HistoryBack.consume").SetResult(isHistoryBack);
        ctx.JSInterop.Setup<bool>("K7.HistoryBack.closeMenuOrDialog").SetResult(closesMenuOrDialog);

        ctx.Services.AddSingleton(audio);
        ctx.Services.AddSingleton(new ThemeService());
        ctx.Services.AddSingleton(new K7HubClient(NullLogger<K7HubClient>.Instance));
        ctx.Services.AddSingleton<RemotePlaybackLauncher>();
        AddSubstitute<IMediaService>(ctx);
        AddSubstitute<IDeviceService>(ctx);
        AddSubstitute<ISleepTimerService>(ctx);
        AddSubstitute<IPlaylistService>(ctx);
        AddSubstitute<IK7DialogService>(ctx);
        AddSubstitute<IK7Snackbar>(ctx);
        AddSubstitute<IServerPreferencesService>(ctx);
        AddSubstitute<IMusicIntelligenceClientService>(ctx);
        AddSubstitute<IK7ServerService>(ctx);
        AddSubstitute<ICastOrchestrationService>(ctx);
        AddSubstitute<ICastService>(ctx);
        AddSubstitute<IRemoteControlService>(ctx);
        AddSubstitute<ISyncPlayService>(ctx);
        AddSubstitute<ISyncPlayMediaLoader>(ctx);
        AddSubstitute<IDeviceStorageService>(ctx);
        AddSubstitute<ISpatialNavService>(ctx);
        AddSubstitute<IFeatureAccessService>(ctx);
        AddSubstitute<IRatingService>(ctx);
        AddSubstitute<IConnectivityService>(ctx);
        AddSubstitute<IPlaybackJournal>(ctx);
        AddSubstitute<ILocalUserService>(ctx);
        AddSubstitute<IUserRatingSync>(ctx);

        // A share visitor page: the player without its account features.
        var shareScope = Substitute.For<ISharePlaybackScope>();
        shareScope.IsVisitorPage.Returns(true);
        ctx.Services.AddSingleton(shareScope);

        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        return ctx;
    }

    private static void AddSubstitute<T>(BunitContext ctx) where T : class =>
        ctx.Services.AddSingleton(Substitute.For<T>());
}
