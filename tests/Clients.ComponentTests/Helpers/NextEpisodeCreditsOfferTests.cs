using K7.Clients.Shared.Helpers;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Enums;
using ActionKind = K7.Clients.Shared.Helpers.NextEpisodeCreditsOffer.ActionKind;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class NextEpisodeCreditsOfferTests
{
    private const double Duration = 1_400;

    private static readonly DateTime T0 = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
    private static readonly MediaSegmentDto Outro = new() { Type = MediaSegmentType.Outro, StartMs = 1_200_000, EndMs = 1_260_000 };
    private static readonly LiteSerieEpisodeDto Next = new() { Id = Guid.NewGuid(), SeasonNumber = 1, EpisodeNumber = 2 };

    private static VideoPlayerSettingsDto Settings(
        NextEpisodeOfferTiming timing = NextEpisodeOfferTiming.DuringCredits,
        NextEpisodeBehavior behavior = NextEpisodeBehavior.PlayAfterCountdown,
        IntroSkipBehavior outro = IntroSkipBehavior.ShowButton) =>
        new() { NextEpisodeOfferTiming = timing, NextEpisodeBehavior = behavior, OutroSkipBehavior = outro };

    private static NextEpisodeCreditsOffer Ready(VideoPlayerSettingsDto settings, LiteSerieEpisodeDto? next)
    {
        var offer = new NextEpisodeCreditsOffer();
        offer.TryBeginLookup(settings, [Outro], 1_190).Should().BeTrue();
        offer.CompleteLookup(next);
        return offer;
    }

    private static ActionKind Update(
        NextEpisodeCreditsOffer offer,
        VideoPlayerSettingsDto settings,
        double atSeconds,
        MediaSegmentDto? segment = null,
        bool outside = false,
        bool controls = false,
        bool ask = false,
        double time = 1_201,
        double duration = Duration) =>
        offer.Update(settings, outside ? null : segment ?? Outro, time, duration, controls, () => ask, T0.AddSeconds(atSeconds));

    [Test]
    public void Settings_ShouldOfferAtTheEnd_ByDefault()
    {
        NextEpisodeCreditsOffer.IsEnabled(new VideoPlayerSettingsDto()).Should().BeFalse();
    }

    [Test]
    public void TryBeginLookup_ShouldStartOnce_WhenTheOutroIsClose()
    {
        var offer = new NextEpisodeCreditsOffer();

        offer.TryBeginLookup(Settings(), [Outro], 600).Should().BeFalse();
        offer.TryBeginLookup(Settings(), [Outro], 1_150).Should().BeTrue();
        offer.TryBeginLookup(Settings(), [Outro], 1_151).Should().BeFalse();
    }

    [TestCase(NextEpisodeOfferTiming.EndOfEpisode, NextEpisodeBehavior.PlayAfterCountdown)]
    [TestCase(NextEpisodeOfferTiming.DuringCredits, NextEpisodeBehavior.ClosePlayer)]
    public void TryBeginLookup_ShouldNotStart_WhenTheCardIsOff(NextEpisodeOfferTiming timing, NextEpisodeBehavior behavior)
    {
        new NextEpisodeCreditsOffer().TryBeginLookup(Settings(timing, behavior), [Outro], 1_201).Should().BeFalse();
    }

    [Test]
    public void Update_ShouldCountDownThenPlayNextOnce_WhenNobodyAnswers()
    {
        var settings = Settings();
        var offer = Ready(settings, Next);

        Update(offer, settings, 0).Should().Be(ActionKind.Redraw);
        offer.SecondsLeft.Should().Be(15);

        for (var second = 1; second < 15; second++)
            Update(offer, settings, second).Should().Be(ActionKind.Redraw);
        offer.SecondsLeft.Should().Be(1);

        Update(offer, settings, 15).Should().Be(ActionKind.PlayNext);
        offer.IsVisible.Should().BeFalse();
        Update(offer, settings, 16).Should().Be(ActionKind.None);
    }

    [Test]
    public void Update_ShouldHoldTheCountdown_WhenControlsShowOrVideoIsPaused()
    {
        var settings = Settings();
        var offer = Ready(settings, Next);
        Update(offer, settings, 0);

        for (var second = 1; second <= 30; second++)
            Update(offer, settings, second, controls: true).Should().Be(ActionKind.None);
        offer.SecondsLeft.Should().Be(15);

        // Paused for two minutes: the clock sent nothing.
        Update(offer, settings, 150);
        offer.SecondsLeft.Should().Be(14);
    }

    [Test]
    public void Update_ShouldShortenTheCountdown_WhenLittleVideoIsLeft()
    {
        var settings = Settings();
        var offer = Ready(settings, Next);

        Update(offer, settings, 0, time: 1_201, duration: 1_209.5);

        offer.SecondsLeft.Should().Be(8);
    }

    [Test]
    public void Update_ShouldWaitWithoutCountdown_WhenTheSettingAsksForAChoice()
    {
        var settings = Settings(behavior: NextEpisodeBehavior.WaitForChoice);
        var offer = Ready(settings, Next);

        Update(offer, settings, 0);
        for (var second = 1; second <= 40; second++)
            Update(offer, settings, second).Should().Be(ActionKind.None);

        offer.IsVisible.Should().BeTrue();
        offer.SecondsLeft.Should().BeNull();
    }

    [Test]
    public void Update_ShouldAskInsteadOfCountingDown_WhenTheViewerMayBeGone()
    {
        var settings = Settings();
        var offer = Ready(settings, Next);

        Update(offer, settings, 0, ask: true);

        offer.AsksStillWatching.Should().BeTrue();
        offer.SecondsLeft.Should().BeNull();
    }

    [Test]
    public void Update_ShouldHideWithoutPlaying_WhenTheOutroEndsFirst()
    {
        var settings = Settings();
        var offer = Ready(settings, Next);
        Update(offer, settings, 0);

        Update(offer, settings, 1, outside: true).Should().Be(ActionKind.Redraw);

        offer.IsVisible.Should().BeFalse();
    }

    [Test]
    public void StopCountdown_ShouldKeepTheCard_WhenTheViewerIsChoosing()
    {
        var settings = Settings();
        var offer = Ready(settings, Next);
        Update(offer, settings, 0);

        offer.StopCountdown();
        Update(offer, settings, 1);

        offer.IsVisible.Should().BeTrue();
        offer.SecondsLeft.Should().BeNull();
    }

    [Test]
    public void Close_ShouldKeepTheCardAway_UntilAnotherMediaPlays()
    {
        var settings = Settings();
        var offer = Ready(settings, Next);
        Update(offer, settings, 0);

        offer.Close().Should().BeTrue();
        offer.Close().Should().BeFalse();
        Update(offer, settings, 1).Should().Be(ActionKind.None);

        offer.Reset();
        offer.TryBeginLookup(settings, [Outro], 1_201).Should().BeTrue();
    }

    [Test]
    public void GetOutroBehavior_ShouldPutTheCardFirst_ThenTurnAutoSkipIntoAButton()
    {
        var settings = Settings(outro: IntroSkipBehavior.AutoSkip);
        var offer = Ready(settings, Next);
        offer.GetOutroBehavior(settings).Should().Be(IntroSkipBehavior.Disabled);

        Update(offer, settings, 0);
        offer.Close();

        offer.GetOutroBehavior(settings).Should().Be(IntroSkipBehavior.ShowButton);
    }

    [Test]
    public void GetOutroBehavior_ShouldOfferNothing_WhileTheNextEpisodeLoads()
    {
        var settings = Settings(outro: IntroSkipBehavior.AutoSkip);
        var offer = Ready(settings, Next);
        Update(offer, settings, 0);

        offer.Leave().Should().BeTrue();

        offer.GetOutroBehavior(settings).Should().Be(IntroSkipBehavior.Disabled);
        offer.Reset();
        offer.CompleteLookup(null);
        offer.GetOutroBehavior(settings).Should().Be(IntroSkipBehavior.AutoSkip);
    }

    [Test]
    public void GetOutroBehavior_ShouldKeepTheSetting_WhenThereIsNoNextEpisode()
    {
        var settings = Settings(outro: IntroSkipBehavior.AutoSkip);

        Ready(settings, null).GetOutroBehavior(settings).Should().Be(IntroSkipBehavior.AutoSkip);
    }
}
