using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Players;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Enums;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class SkipSegmentOverlayTests
{
    private const double FileDurationSeconds = 1_262;

    [Test]
    public void AutoSkip_ShouldShowThenHideTheMessage_WhenPlaybackGoesOn()
    {
        // Arrange
        using var ctx = CreateContext(MediaSegmentType.Intro, startMs: 0, endMs: 90_000, out var player);

        // Act
        var cut = ctx.Render<SkipSegmentOverlay>();

        // Assert
        player.Received(1).Seek(90);
        cut.WaitForAssertion(() => cut.Find(".skip-notification").TextContent.Should().Contain("IntroSkipped"));
        cut.WaitForAssertion(
            () => cut.FindAll(".skip-notification").Should().BeEmpty(),
            TimeSpan.FromSeconds(10));
    }

    [Test]
    public void AutoSkip_ShouldNotShowTheMessage_WhenOutroEndsPlayback()
    {
        // Arrange
        using var ctx = CreateContext(MediaSegmentType.Outro, startMs: 0, endMs: 1_260_000, out var player);

        // Act
        var cut = ctx.Render<SkipSegmentOverlay>();

        // Assert
        player.Received(1).Pause();
        cut.FindAll(".skip-notification").Should().BeEmpty();
    }

    [Test]
    public void CreditsCard_ShouldReplaceTheAutomaticSkip_WhenANextEpisodeExists()
    {
        // Arrange
        using var ctx = CreateCreditsContext(out var player, out _);

        // Act
        var cut = ctx.Render<SkipSegmentOverlay>();
        player.CurrentTimeChanged += Raise.Event<Action<double>>(11d);

        // Assert
        cut.WaitForAssertion(() => cut.Find(".credits-card").TextContent.Should().Contain("S01E02"));
        player.DidNotReceive().Pause();
        cut.FindAll(".skip-overlay").Should().BeEmpty();
    }

    [Test]
    public void CreditsCard_ShouldGiveWayToTheSkipButton_WhenTheViewerWantsTheCredits()
    {
        using var ctx = CreateCreditsContext(out var player, out _);
        var cut = ctx.Render<SkipSegmentOverlay>();
        player.CurrentTimeChanged += Raise.Event<Action<double>>(11d);
        cut.WaitForElement(".credits-card");

        cut.InvokeAsync(() => cut.Instance.TryCloseCreditsOffer()).Result.Should().BeTrue();

        cut.WaitForElement(".skip-overlay");
        cut.FindAll(".credits-card").Should().BeEmpty();
        cut.Instance.TryCloseCreditsOffer().Should().BeFalse();
        player.DidNotReceive().Pause();
    }

    [Test]
    public void CreditsCard_ShouldLeaveTheEpisodeAsWatched_WhenTheNextOneIsPlayed()
    {
        using var ctx = CreateCreditsContext(out var player, out var media);
        var cut = ctx.Render<SkipSegmentOverlay>();
        player.CurrentTimeChanged += Raise.Event<Action<double>>(11d);
        cut.WaitForElement(".credits-card");

        cut.Find(".credits-card .k7-btn").Click();

        player.Received(1).CurrentTime = FileDurationSeconds;
        player.Received(1).Pause();
        media.Received(1).GetMediaAsync(NextEpisodeId, Arg.Any<CancellationToken>());
        // The player still reports the credits while the next episode loads.
        player.CurrentTimeChanged += Raise.Event<Action<double>>(11d);
        cut.FindAll(".credits-card, .skip-overlay").Should().BeEmpty();
    }

    [Test]
    public void CreditsCard_ShouldFollowTheArrows_WhenTheControlsAreHidden()
    {
        using var ctx = CreateCreditsContext(out var player, out var media);
        var cut = ctx.Render<SkipSegmentOverlay>();
        player.CurrentTimeChanged += Raise.Event<Action<double>>(11d);
        cut.WaitForElement(".credits-card");

        cut.Instance.TrySelectCreditsButton(watchCredits: true).Should().BeTrue();

        cut.WaitForAssertion(() => cut.Find(".credits-card-selected").TextContent.Should().Contain("WatchCredits"));
        cut.FindAll(".credits-card-status").Should().BeEmpty();

        cut.InvokeAsync(() => cut.Instance.TryActivateOffer()).Result.Should().BeTrue();

        cut.WaitForElement(".skip-overlay");
        media.DidNotReceive().GetMediaAsync(NextEpisodeId, Arg.Any<CancellationToken>());
    }

    private static readonly Guid NextEpisodeId = Guid.NewGuid();

    private static BunitContext CreateCreditsContext(out IPlayerService player, out IMediaService mediaService)
    {
        var ctx = CreateContext(MediaSegmentType.Outro, startMs: 0, endMs: 1_260_000, out player);
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        mediaService = ctx.Services.GetRequiredService<IMediaService>();
        mediaService.GetNextEpisodeAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(new LiteSerieEpisodeDto { Id = NextEpisodeId, SeasonNumber = 1, EpisodeNumber = 2 });
        ctx.Services.GetRequiredService<IUserPreferencesService>()
            .GetEffectiveVideoPlayerSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new VideoPlayerSettingsDto
            {
                OutroSkipBehavior = IntroSkipBehavior.AutoSkip,
                NextEpisodeOfferTiming = NextEpisodeOfferTiming.DuringCredits
            });
        ctx.Services.GetRequiredService<PlaybackProgressTracker>()
            .StartTracking(player.Source.MediaId!.Value, isAuthenticated: false, serieId: Guid.NewGuid());
        return ctx;
    }

    private static BunitContext CreateContext(
        MediaSegmentType type,
        long startMs,
        long endMs,
        out IPlayerService player)
    {
        var ctx = new BunitContext();
        var mediaId = Guid.NewGuid();

        player = Substitute.For<IPlayerService>();
        player.Source.Returns(new PlayerSource { MediaId = mediaId });
        player.Duration.Returns(FileDurationSeconds);
        player.CurrentTime.Returns(10);

        var mediaService = Substitute.For<IMediaService>();
        mediaService.GetMediaSegmentsAsync(mediaId, Arg.Any<CancellationToken>())
            .Returns([new MediaSegmentDto { Type = type, StartMs = startMs, EndMs = endMs }]);

        var preferences = Substitute.For<IUserPreferencesService>();
        preferences.GetEffectiveVideoPlayerSettingsAsync(Arg.Any<CancellationToken>())
            .Returns(new VideoPlayerSettingsDto
            {
                IntroSkipBehavior = IntroSkipBehavior.AutoSkip,
                OutroSkipBehavior = IntroSkipBehavior.AutoSkip
            });

        var localizer = Substitute.For<IStringLocalizer<SkipSegmentOverlay>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));

        ctx.Services.AddSingleton(player);
        ctx.Services.AddSingleton(mediaService);
        ctx.Services.AddSingleton(preferences);
        ctx.Services.AddSingleton(localizer);

        var cardLocalizer = Substitute.For<IStringLocalizer<NextEpisodeCreditsCard>>();
        cardLocalizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(cardLocalizer);
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IFeatureAccessService>());
        ctx.Services.AddSingleton(new InactivityPromptTracker());
        ctx.Services.AddSingleton(new PlaybackProgressTracker(
            player,
            Substitute.For<IStreamingService>(),
            Substitute.For<IDeviceStorageService>(),
            Substitute.For<IConnectivityService>(),
            Substitute.For<IPlaybackJournal>(),
            Substitute.For<ILocalUserService>(),
            new MediaCacheStore()));
        return ctx;
    }
}
