using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Players;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class MiniMusicPlayerTests
{
    private static readonly Guid _artistId = Guid.NewGuid();
    private static readonly Guid _albumId = Guid.NewGuid();

    [SetUp]
    public void SetUp() => AppLifecycleGate.SetForeground(true);

    [TearDown]
    public void TearDown() => AppLifecycleGate.SetForeground(true);

    [Test]
    public void Render_ShouldDisplayTrackInfoAndFormattedTime_WhenTrackIsActive()
    {
        // Arrange
        var audio = CreateAudioService();
        var track = CreateTrack();
        audio.IsVisible.Returns(true);
        StubTracks(audio, track);
        audio.CurrentTime = 65;
        audio.Duration = 200;
        audio.PlaybackState = PlaybackState.Paused;

        using var ctx = CreateContext(audio);

        // Act
        var cut = ctx.Render<MiniMusicPlayer>();

        // Assert
        cut.Markup.Should().Contain("Test Track").And.Contain("Test Artist");
        cut.Find(".mini-player-time").TextContent.Should().Contain("1:05").And.Contain("3:20");
    }

    [Test]
    public void Render_ShouldRenderNothing_WhenPlayerIsNotVisible()
    {
        // Arrange
        var audio = CreateAudioService();
        audio.IsVisible.Returns(false);
        StubTracks(audio, null);

        using var ctx = CreateContext(audio);

        // Act
        var cut = ctx.Render<MiniMusicPlayer>();

        // Assert
        cut.Markup.Should().BeEmpty();
    }

    [Test]
    public void TrackChange_ShouldNotRender_WhenHostIsBackgrounded()
    {
        var audio = CreateAudioService();
        var first = CreateTrack();
        var second = CreateTrack("Incoming Track", "Incoming Artist");
        audio.IsVisible.Returns(true);
        StubTracks(audio, first);
        audio.PlaybackState = PlaybackState.Playing;

        using var ctx = CreateContext(audio);
        var cut = ctx.Render<MiniMusicPlayer>();
        cut.Markup.Should().Contain("Test Track");

        AppLifecycleGate.SetForeground(false);
        StubTracks(audio, second);
        audio.CurrentTrackChanged += Raise.Event<Action<AudioQueueItem?>>(second);

        cut.Markup.Should().Contain("Test Track");
        cut.Markup.Should().NotContain("Incoming Track");

        AppLifecycleGate.SetForeground(true);
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Incoming Track"));
    }

    [Test]
    public void TrackChange_ShouldWaitForTheSlot_WhenThisCopyIsHiddenByItsMediaQuery()
    {
        var audio = CreateAudioService();
        var first = CreateTrack();
        var second = CreateTrack("Incoming Track", "Incoming Artist");
        audio.IsVisible.Returns(true);
        StubTracks(audio, first);
        audio.PlaybackState = PlaybackState.Playing;

        using var ctx = CreateContext(audio);
        ctx.JSInterop.Setup<int>("K7.MiniPlayerSlot.observe", _ => true).SetResult(1);
        ctx.JSInterop.Setup<bool>("K7.MiniPlayerSlot.matches", _ => true).SetResult(false);
        var cut = ctx.Render<MiniMusicPlayer>(p => p.Add(x => x.VisibleMediaQuery, "(max-width: 599.98px)"));
        cut.Markup.Should().Contain("Test Track");

        StubTracks(audio, second);
        audio.CurrentTrackChanged += Raise.Event<Action<AudioQueueItem?>>(second);

        cut.Markup.Should().NotContain("Incoming Track");

        cut.InvokeAsync(() => cut.Instance.OnSlotVisibilityChanged(true));
        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Incoming Track"));
    }

    [Test]
    public void SlotChange_ShouldWatchTheNewQueryAndShowTheCopy_WhenThePlayerIsMovedToThisSlot()
    {
        var audio = CreateAudioService();
        var first = CreateTrack();
        var second = CreateTrack("Incoming Track", "Incoming Artist");
        audio.IsVisible.Returns(true);
        StubTracks(audio, first);
        audio.PlaybackState = PlaybackState.Playing;

        using var ctx = CreateContext(audio);
        ctx.JSInterop.Setup<int>("K7.MiniPlayerSlot.observe", _ => true).SetResult(1);
        ctx.JSInterop.SetupVoid("K7.MiniPlayerSlot.unobserve", _ => true).SetVoidResult();
        ctx.JSInterop.Setup<bool>("K7.MiniPlayerSlot.matches", "not all").SetResult(false);
        ctx.JSInterop.Setup<bool>("K7.MiniPlayerSlot.matches", "all").SetResult(true);

        // Hidden copy: it does not follow a track change.
        var cut = ctx.Render<MiniMusicPlayer>(p => p.Add(x => x.VisibleMediaQuery, "not all"));
        StubTracks(audio, second);
        audio.CurrentTrackChanged += Raise.Event<Action<AudioQueueItem?>>(second);
        cut.Markup.Should().NotContain("Incoming Track");

        // The player is moved to this slot: the copy catches up.
        cut.Render(p => p.Add(x => x.VisibleMediaQuery, "all"));

        cut.WaitForAssertion(() => cut.Markup.Should().Contain("Incoming Track"));
        ctx.JSInterop.VerifyInvoke("K7.MiniPlayerSlot.unobserve");
    }

    [Test]
    public void Links_ShouldLeadToTheAlbumAndTheArtist_WithoutOpeningThePlayer()
    {
        var audio = CreateAudioService();
        audio.IsVisible.Returns(true);
        StubTracks(audio, CreateTrack());

        using var ctx = CreateContext(audio);
        var cut = ctx.Render<MiniMusicPlayer>();

        cut.Find("a.mini-player-album-link").GetAttribute("href").Should().Be($"/music/albums/{_albumId}");
        cut.Find("a.mini-player-artist").GetAttribute("href").Should().Be($"/music/artists/{_artistId}");
        cut.Find(".mini-player-track-info").Click();
        audio.Received(1).ToggleFullScreen();
    }

    [Test]
    public void AlbumLink_ShouldBeReadFromTheTrack_WhenTheQueueDoesNotNameIt()
    {
        var audio = CreateAudioService();
        var track = new AudioQueueItem
        {
            IndexedFileId = Guid.NewGuid(),
            MediaId = Guid.NewGuid(),
            Title = "From a playlist",
            Artist = "Test Artist",
            AlbumTitle = "Test Album",
            ArtistId = _artistId
        };
        audio.IsVisible.Returns(true);
        StubTracks(audio, track);
        var media = Substitute.For<IMediaService>();
        media.GetMediaAsync(track.MediaId).Returns(new MusicTrackDto { Id = track.MediaId, ArtistId = _artistId, AlbumId = _albumId });

        using var ctx = CreateContext(audio, mediaService: media);
        var cut = ctx.Render<MiniMusicPlayer>();

        cut.WaitForAssertion(() =>
            cut.Find("a.mini-player-album-link").GetAttribute("href").Should().Be($"/music/albums/{_albumId}"));
        media.Received(1).GetMediaAsync(track.MediaId);
    }

    [Test]
    public void Links_ShouldBeAbsent_OnASharedPage()
    {
        var audio = CreateAudioService();
        audio.IsVisible.Returns(true);
        StubTracks(audio, CreateTrack());

        using var ctx = CreateContext(audio, visitor: true);

        ctx.Render<MiniMusicPlayer>().FindAll("a").Should().BeEmpty();
    }

    [TestCase(DeviceType.Desktop, "0")]
    [TestCase(DeviceType.TV, "-1")]
    public void Links_ShouldNotBeFocusStops_OnTv(DeviceType device, string expected)
    {
        var audio = CreateAudioService();
        audio.IsVisible.Returns(true);
        StubTracks(audio, CreateTrack());

        using var ctx = CreateContext(audio, device: device);
        var cut = ctx.Render<MiniMusicPlayer>();

        cut.Find("a.mini-player-artist").GetAttribute("tabindex").Should().Be(expected);
    }

    [Test]
    public void Seek_ShouldShowThePickedPlace_UntilThePlaybackReportsIt()
    {
        var audio = CreateAudioService();
        audio.IsVisible.Returns(true);
        StubTracks(audio, CreateTrack());
        audio.CurrentTime = 20;
        audio.Duration = 200;

        using var ctx = CreateContext(audio);
        var cut = ctx.Render<MiniMusicPlayer>();
        cut.InvokeAsync(cut.Instance.OnEditStart);
        cut.WaitForAssertion(() => cut.Find(".mini-player-progress").ClassList.Should().Contain("scrubbing"));
        cut.Find(".mini-player-progress").KeyDown(new KeyboardEventArgs { Code = "ArrowRight" });
        cut.InvokeAsync(cut.Instance.OnEditCommit);

        audio.Received(1).Seek(25);
        cut.WaitForAssertion(() =>
        {
            var bar = cut.Find(".mini-player-progress");
            bar.ClassList.Should().NotContain("scrubbing");
            bar.GetAttribute("style").Should().Contain("--seek-at: 12.500%");
        });
    }

    [TestCase(true, 2)]
    [TestCase(false, 0)]
    public void Render_ShouldAddShufflePreviousAndRepeat_OnlyAsABar(bool bar, int expectedExtras)
    {
        var audio = CreateAudioService();
        audio.IsVisible.Returns(true);
        StubTracks(audio, CreateTrack());
        audio.PlaybackState = PlaybackState.Playing;

        using var ctx = CreateContext(audio);
        var cut = ctx.Render<MiniMusicPlayer>(p => p.Add(x => x.Bar, bar));

        cut.FindAll(".mini-player-extra").Should().HaveCount(expectedExtras);
        cut.FindAll(".mini-player-previous").Should().HaveCount(bar ? 1 : 0);
        cut.Find(".music-mini-player").ClassList.Contains("music-mini-player--bar").Should().Be(bar);
    }

    [Test]
    public void Render_ShouldPutTheTimeOnTheSideOfTheTrack()
    {
        var audio = CreateAudioService();
        audio.IsVisible.Returns(true);
        StubTracks(audio, CreateTrack());
        audio.PlaybackState = PlaybackState.Playing;

        using var ctx = CreateContext(audio);
        var cut = ctx.Render<MiniMusicPlayer>(p => p.Add(x => x.Bar, true));

        cut.FindAll(".mini-player-left > .mini-player-time").Should().HaveCount(1);
        cut.FindAll(".mini-player-right .mini-player-time").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldShowDisplayedTrack_WhenPlayingTrackHasAlreadyAdvanced()
    {
        var audio = CreateAudioService();
        var outgoing = CreateTrack("Outgoing Track", "Outgoing Artist");
        var incoming = CreateTrack("Incoming Track", "Incoming Artist");
        audio.IsVisible.Returns(true);
        audio.CurrentPlayingTrack.Returns(incoming);
        audio.CurrentDisplayedTrack.Returns(outgoing);
        audio.CurrentTrack.Returns(incoming);
        audio.PlaybackState = PlaybackState.Playing;

        using var ctx = CreateContext(audio);
        var cut = ctx.Render<MiniMusicPlayer>();

        cut.Markup.Should().Contain("Outgoing Track").And.Contain("Outgoing Artist");
        cut.Markup.Should().NotContain("Incoming Track");
    }

    [Test]
    public async Task Rating_ShouldPersistDisplayedTrackOnly_WhenPlayingTrackHasAlreadyAdvanced()
    {
        var audio = CreateAudioService();
        var outgoing = CreateTrack("Outgoing Track");
        outgoing.UserRating = 2;
        var incoming = CreateTrack("Incoming Track");
        incoming.UserRating = 8;
        audio.IsVisible.Returns(true);
        audio.CurrentPlayingTrack.Returns(incoming);
        audio.CurrentDisplayedTrack.Returns(outgoing);
        audio.CurrentTrack.Returns(incoming);

        var ratingService = Substitute.For<IRatingService>();
        var connectivity = Substitute.For<IConnectivityService>();
        connectivity.IsOnline.Returns(true);

        using var ctx = CreateContext(audio, canRate: true, ratingService, connectivity);
        ctx.JSInterop.Setup<RatingPointerRect>("K7.getBoundingRect", _ => true)
            .SetResult(new RatingPointerRect { Left = 0, Top = 0, Width = 110, Height = 20 });

        var cut = ctx.Render<MiniMusicPlayer>();
        var args = new PointerEventArgs
        {
            Button = 0,
            ClientX = 105,
            PointerType = "mouse"
        };
        await cut.Find(".rating-stars").TriggerEventAsync("onpointerdown", args);
        await cut.Find(".rating-stars").TriggerEventAsync("onpointerup", args);

        outgoing.UserRating.Should().Be(10);
        incoming.UserRating.Should().Be(8);
        await ratingService.Received(1).RateMediaAsync(outgoing.MediaId, 10);
        await ratingService.DidNotReceive().RateMediaAsync(incoming.MediaId, Arg.Any<int>());
    }

    [Test]
    public async Task RemoteLongPress_ShouldStopThePlayerAndGiveFocusBackToThePage()
    {
        var audio = CreateAudioService();
        audio.IsVisible.Returns(true);
        StubTracks(audio, CreateTrack());
        audio.PlaybackState = PlaybackState.Paused;
        var spatialNav = Substitute.For<ISpatialNavService>();

        using var ctx = CreateContext(audio, spatialNav: spatialNav);
        var cut = ctx.Render<MiniMusicPlayer>();

        cut.Find(".mini-player-fab-wrap").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        // The long press fires after 600 ms without any render, so WaitForAssertion
        // (render-driven) would never re-check: poll the substitute instead.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        while (!spatialNav.ReceivedCalls().Any() && DateTime.UtcNow < deadline)
            await Task.Delay(50);

        audio.Received().ClearQueue();
        audio.Received().Stop();
        await spatialNav.Received().FocusFirstAsync();
    }

    private static IAudioPlayerService CreateAudioService()
    {
        var audio = Substitute.For<IAudioPlayerService>();
        audio.Repeat.Returns(RepeatMode.Off);
        return audio;
    }

    private static void StubTracks(IAudioPlayerService audio, AudioQueueItem? track)
    {
        audio.CurrentPlayingTrack.Returns(track);
        audio.CurrentDisplayedTrack.Returns(track);
        audio.CurrentTrack.Returns(track);
    }

    private static AudioQueueItem CreateTrack(string title = "Test Track", string artist = "Test Artist") => new()
    {
        IndexedFileId = Guid.NewGuid(),
        MediaId = Guid.NewGuid(),
        Title = title,
        Artist = artist,
        AlbumTitle = "Test Album",
        ArtistId = _artistId,
        AlbumId = _albumId
    };

    private static BunitContext CreateContext(
        IAudioPlayerService audio,
        bool canRate = false,
        IRatingService? ratingService = null,
        IConnectivityService? connectivity = null,
        ISpatialNavService? spatialNav = null,
        bool visitor = false,
        DeviceType device = DeviceType.Desktop,
        IMediaService? mediaService = null)
    {
        var ctx = new BunitContext();
        var shareScope = Substitute.For<ISharePlaybackScope>();
        shareScope.IsVisitorPage.Returns(visitor);
        ctx.Services.AddSingleton(shareScope);
        ctx.Services.AddSingleton(mediaService ?? Substitute.For<IMediaService>());
        ctx.Services.AddSingleton(audio);
        ctx.Services.AddSingleton(spatialNav ?? Substitute.For<ISpatialNavService>());

        var deviceService = Substitute.For<IDeviceService>();
        deviceService.GetDeviceTypeAsync().Returns(device);
        ctx.Services.AddSingleton(deviceService);

        var featureAccess = Substitute.For<IFeatureAccessService>();
        featureAccess.HasCapabilityAsync(Capability.CanRate).Returns(canRate);
        ctx.Services.AddSingleton(featureAccess);

        ctx.Services.AddSingleton(ratingService ?? Substitute.For<IRatingService>());
        ctx.Services.AddSingleton(connectivity ?? Substitute.For<IConnectivityService>());
        ctx.Services.AddSingleton(Substitute.For<IPlaybackJournal>());
        ctx.Services.AddSingleton(Substitute.For<ILocalUserService>());
        ctx.Services.AddSingleton<IUserRatingSync, UserRatingSync>();

        var sharedLocalizer = Substitute.For<IStringLocalizer<SharedResource>>();
        sharedLocalizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(sharedLocalizer);

        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        return ctx;
    }
}
