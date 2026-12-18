using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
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
        return ctx;
    }
}
