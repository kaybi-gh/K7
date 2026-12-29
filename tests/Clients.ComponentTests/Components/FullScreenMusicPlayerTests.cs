using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components.Players;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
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

    [Test]
    public void Phone_ShouldShowTheQueueAsAPageUnderThePlayer()
    {
        using var ctx = CreateContext(CreateAudioService(), isHistoryBack: false, isPhone: true);

        var player = ctx.Render<FullScreenMusicPlayer>();

        player.FindAll(".fullscreen-player-queue-page .fullscreen-player-queue").Should().HaveCount(1);
        player.FindAll(".fullscreen-player-bottom button").Should().HaveCount(3);
        player.FindAll(".fullscreen-player-header [aria-label=Queue]").Should().BeEmpty();
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Ring_ShouldHoldTheTimes_AndBeTheOnlySeekBar(bool isPhone)
    {
        using var ctx = CreateContext(CreateAudioService(), isHistoryBack: false, isPhone: isPhone);
        ctx.Services.GetRequiredService<ThemeService>().Apply(
            new AppearancePreferencesDto { Default = { AudioSeek = AudioSeekStyle.PlainRing } },
            DeviceType.Desktop);

        var player = ctx.Render<FullScreenMusicPlayer>();

        player.FindAll(".artwork-ring-times").Should().ContainSingle();
        player.FindAll(".artwork-ring-handle").Should().BeEmpty("the handle waits for a change of the position");
        player.FindAll("[aria-label=SeekBar]").Should().ContainSingle();
        player.FindAll(".fullscreen-player-seek").Should().BeEmpty();
    }

    [Test]
    public void Ring_ShouldBeWiredToTheKeyboard_WhenThePlayerOpensAfterItsFirstRender()
    {
        var audio = CreateAudioService();
        audio.IsFullScreenVisible.Returns(false);
        using var ctx = CreateContext(audio, isHistoryBack: false);
        ctx.Services.GetRequiredService<ThemeService>().Apply(
            new AppearancePreferencesDto { Default = { AudioSeek = AudioSeekStyle.PlainRing } },
            DeviceType.Desktop);
        var player = ctx.Render<FullScreenMusicPlayer>();
        ctx.JSInterop.Invocations["K7.SeekBar.init"].Should().BeEmpty();

        audio.IsFullScreenVisible.Returns(true);
        player.Render();

        player.WaitForAssertion(() => ctx.JSInterop.Invocations["K7.SeekBar.init"].Should().ContainSingle());
    }

    [Test]
    public void SeekBar_ShouldStayWhereItWasLeft_UntilThePlayerGetsThere()
    {
        var audio = CreateAudioService();
        audio.Duration.Returns(200);
        audio.CurrentTime.Returns(10);
        audio.SkipForwardSeconds.Returns(30);
        using var ctx = CreateContext(audio, isHistoryBack: false);
        var player = ctx.Render<FullScreenMusicPlayer>();

        player.Instance.OnEditStart();
        player.Find("[aria-label=SeekBar]").KeyDown(new KeyboardEventArgs { Code = "ArrowRight" });
        player.Instance.OnEditCommit();
        player.Render();

        const string expected = "20";
        player.Find("[aria-label=SeekBar]").GetAttribute("aria-valuenow").Should().Be(expected);

        audio.CurrentTrackChanged += Raise.Event<Action<AudioQueueItem?>>(audio.CurrentTrack);
        player.WaitForAssertion(() => player.Find("[aria-label=SeekBar]").GetAttribute("aria-valuenow").Should().Be("5"));
    }

    [Test]
    public void WideScreen_ShouldKeepTheQueueButtonInTheHeader()
    {
        using var ctx = CreateContext(CreateAudioService(), isHistoryBack: false);

        var player = ctx.Render<FullScreenMusicPlayer>();

        player.FindAll(".fullscreen-player-queue-page, .fullscreen-player-bottom").Should().BeEmpty();
        player.FindAll(".fullscreen-player-header [aria-label=Queue]").Should().HaveCount(1);
        player.Find(".fullscreen-player-header-title").TextContent.Should().Be("NowPlaying");
    }

    [TestCase(MusicSessionSourceKind.Album, "NowPlaying")]
    [TestCase(MusicSessionSourceKind.Artist, "NowPlaying")]
    [TestCase(MusicSessionSourceKind.AdHoc, "NowPlaying")]
    public void HeaderTitle_ShouldNameTheSource_UnlessItStandsUnderTheTitle(MusicSessionSourceKind source, string expected)
    {
        var audio = CreateAudioService();
        audio.SessionSource.Returns(source);
        using var ctx = CreateContext(audio, isHistoryBack: false, isPhone: true);

        var player = ctx.Render<FullScreenMusicPlayer>();

        player.Find(".fullscreen-player-header-title").TextContent.Should().Be(expected);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Root_ShouldCarryThePhoneClass_OnlyWithThePhoneLayout(bool isPhone)
    {
        using var ctx = CreateContext(CreateAudioService(), isHistoryBack: false, isPhone: isPhone);

        var player = ctx.Render<FullScreenMusicPlayer>();

        player.Find(".fullscreen-player").ClassList.Contains("fullscreen-player--phone").Should().Be(isPhone);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void HeaderTitle_ShouldReadTheNameOfThePlaylist_OnEveryLayout(bool isPhone)
    {
        var playlistId = Guid.NewGuid();
        var audio = CreateAudioService();
        audio.SessionSource.Returns(MusicSessionSourceKind.Playlist);
        audio.SessionSourceId.Returns(playlistId);
        using var ctx = CreateContext(audio, isHistoryBack: false, isPhone: isPhone, isVisitor: false);
        ctx.Services.GetRequiredService<IPlaylistService>()
            .GetDynamicPlaylistAsync(playlistId, Arg.Any<CancellationToken>())
            .Returns(new DynamicPlaylistDto { Id = playlistId, Title = "Road trip" });

        var player = ctx.Render<FullScreenMusicPlayer>();

        player.WaitForAssertion(() =>
            player.Find(".fullscreen-player-header-title").TextContent.Should().Be("Road trip"));
    }

    [Test]
    public void AlbumName_ShouldOpenItsPage_AndCloseThePlayer()
    {
        var albumId = Guid.NewGuid();
        var audio = CreateAudioService(albumId);
        using var ctx = CreateContext(audio, isHistoryBack: false, isVisitor: false);
        var player = ctx.Render<FullScreenMusicPlayer>();
        player.FindAll("a.fullscreen-player-artist").Should().BeEmpty("the track does not know its artist");

        player.Find("a.fullscreen-player-album").Click();

        ctx.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith($"/music/albums/{albumId}");
        audio.Received(1).ToggleFullScreen();
    }

    [Test]
    public void AlbumName_ShouldBePlainText_OnASharedLink()
    {
        using var ctx = CreateContext(CreateAudioService(Guid.NewGuid()), isHistoryBack: false);

        var player = ctx.Render<FullScreenMusicPlayer>();

        player.FindAll("a.fullscreen-player-album").Should().BeEmpty();
        player.FindAll("span.fullscreen-player-album").Should().ContainSingle();
    }

    [Test]
    public void SeekBar_ShouldNotSeek_WhenTheGestureBecomesAScroll()
    {
        var audio = CreateAudioService();
        audio.Duration.Returns(200);
        using var ctx = CreateContext(audio, isHistoryBack: false, isPhone: true);
        var player = ctx.Render<FullScreenMusicPlayer>();

        player.Find(".seek-bar").TriggerEvent("onpointerdown", new PointerEventArgs());
        player.Find(".seek-bar").TriggerEvent("onpointercancel", new PointerEventArgs());
        player.Find(".seek-bar").TriggerEvent("onpointerup", new PointerEventArgs());

        audio.DidNotReceive().Seek(Arg.Any<double>());
        player.FindAll(".seek-bar.scrubbing").Should().BeEmpty();
    }

    [Test]
    public async Task LongPress_ShouldClearTheQueueAndStopThePlayer()
    {
        var audio = CreateAudioService();
        var hidden = new TaskCompletionSource();
        audio.HideAsync().Returns(_ =>
        {
            hidden.TrySetResult();
            return Task.CompletedTask;
        });
        using var ctx = CreateContext(audio, isHistoryBack: false);
        var player = ctx.Render<FullScreenMusicPlayer>();

        player.Find(".fullscreen-fab-wrap").TriggerEvent("onpointerdown", new PointerEventArgs());
        await hidden.Task.WaitAsync(TimeSpan.FromSeconds(5));

        audio.Received(1).ClearQueue();
        audio.Received(1).Stop();
    }

    private static IAudioPlayerService CreateAudioService(Guid? albumId = null)
    {
        var track = new AudioQueueItem
        {
            IndexedFileId = Guid.NewGuid(),
            MediaId = Guid.NewGuid(),
            Title = "Test Track",
            Artist = "Test Artist",
            AlbumTitle = "Test Album",
            AlbumId = albumId
        };
        var audio = Substitute.For<IAudioPlayerService>();
        audio.IsFullScreenVisible.Returns(true);
        audio.ActiveRadioTitle.Returns((string?)null);
        audio.QueueTitle.Returns((string?)null);
        audio.Queue.Returns([track]);
        audio.CurrentTrack.Returns(track);
        audio.CurrentPlayingTrack.Returns(track);
        audio.CurrentDisplayedTrack.Returns(track);
        return audio;
    }

    private static BunitContext CreateContext(
        IAudioPlayerService audio,
        bool isHistoryBack,
        bool closesMenuOrDialog = false,
        bool isPhone = false,
        bool isVisitor = true)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.JSInterop.Setup<bool>("K7.HistoryBack.consume").SetResult(isHistoryBack);
        ctx.JSInterop.Setup<bool>("K7.HistoryBack.closeMenuOrDialog").SetResult(closesMenuOrDialog);
        ctx.JSInterop.Setup<bool>("K7.MiniPlayerSlot.matches", _ => true).SetResult(isPhone);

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
        shareScope.IsVisitorPage.Returns(isVisitor);
        if (!isVisitor)
            ctx.AddAuthorization();
        ctx.Services.AddSingleton(shareScope);

        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);
        AddSubstitute<IStringLocalizer<PlayOnDevicePicker>>(ctx);

        return ctx;
    }

    private static void AddSubstitute<T>(BunitContext ctx) where T : class =>
        ctx.Services.AddSingleton(Substitute.For<T>());
}
