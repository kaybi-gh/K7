using AwesomeAssertions;
using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class NativeSeekSpinnerPolicyTests
{
    [Test]
    public void ShouldArmStartupVeil_ShouldBeFalse_ForSeekSpinnerOnly()
    {
        NativeSeekSpinnerPolicy.ShouldArmStartupVeil(dimBackground: false).Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldArmStartupVeil(dimBackground: true).Should().BeTrue();
    }

    [Test]
    public void ShouldLiftVeilOnPlaying_ShouldBeTrue_OnlyForVideoJsStartup()
    {
        NativeSeekSpinnerPolicy.ShouldLiftVeilOnPlaying(
                awaitingFirstFrame: true,
                seekSpinnerActive: false,
                decoderOwnsFirstFrame: false)
            .Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldLiftVeilOnPlaying(
                awaitingFirstFrame: true,
                seekSpinnerActive: false,
                decoderOwnsFirstFrame: true)
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldLiftVeilOnPlaying(
                awaitingFirstFrame: true,
                seekSpinnerActive: true,
                decoderOwnsFirstFrame: false)
            .Should().BeFalse();
    }

    [Test]
    public void ShouldHoldUntilDecoderReachesSeek_ShouldBeTrue_ForOriginalHls()
    {
        NativeSeekSpinnerPolicy.ShouldHoldUntilDecoderReachesSeek(
                isOriginalQuality: true,
                isHls: true)
            .Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldHoldUntilDecoderReachesSeek(
                isOriginalQuality: false,
                isHls: true)
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldHoldUntilDecoderReachesSeek(
                isOriginalQuality: true,
                isHls: false)
            .Should().BeFalse();
    }

    [Test]
    public void ShouldHideSeekSpinnerOnClock_ShouldWaitForLandingThenAdvance()
    {
        NativeSeekSpinnerPolicy.ShouldHideSeekSpinnerOnClock(
                spinnerActive: true,
                awaitingFirstFrame: false,
                holdUntilDecoderReachesSeek: true,
                seekTargetSeconds: 100,
                baselineSeconds: 12,
                currentSeconds: 13)
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldHideSeekSpinnerOnClock(
                spinnerActive: true,
                awaitingFirstFrame: false,
                holdUntilDecoderReachesSeek: true,
                seekTargetSeconds: 100,
                baselineSeconds: double.NaN,
                currentSeconds: 100)
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldHideSeekSpinnerOnClock(
                spinnerActive: true,
                awaitingFirstFrame: false,
                holdUntilDecoderReachesSeek: true,
                seekTargetSeconds: 100,
                baselineSeconds: 100,
                currentSeconds: 100.8)
            .Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldHideSeekSpinnerOnClock(
                spinnerActive: true,
                awaitingFirstFrame: true,
                holdUntilDecoderReachesSeek: false,
                seekTargetSeconds: -1,
                baselineSeconds: 10,
                currentSeconds: 11)
            .Should().BeFalse();
    }

    [Test]
    public void ShouldHideOnPlaying_ShouldSkipRemuxAudioSeek()
    {
        NativeSeekSpinnerPolicy.ShouldHideOnPlaying(
                isWindows: true,
                sawSeekBuffering: true,
                holdUntilDecoderReachesSeek: true)
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldHideOnPlaying(
                isWindows: true,
                sawSeekBuffering: true,
                holdUntilDecoderReachesSeek: false)
            .Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldHideOnPlaying(
                isWindows: false,
                sawSeekBuffering: true)
            .Should().BeFalse();
    }

    [Test]
    public void ShouldShowOnMidPlayBuffering_ShouldBeTrue_OnWindowsAfterFirstFrame()
    {
        NativeSeekSpinnerPolicy.ShouldShowOnMidPlayBuffering(isWindows: true, awaitingFirstFrame: false)
            .Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldShowOnMidPlayBuffering(isWindows: true, awaitingFirstFrame: true)
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldShowOnMidPlayBuffering(isWindows: false, awaitingFirstFrame: false)
            .Should().BeFalse();
    }

    [Test]
    public void ShouldHoldStartupFirstFrameForSeek_ShouldIgnoreStaleTarget()
    {
        NativeSeekSpinnerPolicy.ShouldHoldStartupFirstFrameForSeek(
                isOriginalQuality: true,
                isHls: true,
                hasSeekTarget: true,
                sinceSeek: TimeSpan.FromSeconds(1))
            .Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldHoldStartupFirstFrameForSeek(
                isOriginalQuality: true,
                isHls: true,
                hasSeekTarget: true,
                sinceSeek: TimeSpan.FromSeconds(20))
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldHoldStartupFirstFrameForSeek(
                isOriginalQuality: true,
                isHls: true,
                hasSeekTarget: false,
                sinceSeek: TimeSpan.FromSeconds(1))
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldHoldStartupFirstFrameForSeek(
                isOriginalQuality: true,
                isHls: false,
                hasSeekTarget: true,
                sinceSeek: TimeSpan.FromSeconds(1))
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldHoldStartupFirstFrameForSeek(
                isOriginalQuality: false,
                isHls: true,
                hasSeekTarget: true,
                sinceSeek: TimeSpan.FromSeconds(1))
            .Should().BeFalse();
    }

    [Test]
    public void ShouldAcceptSeekFirstFrame_ShouldWaitUntilDecoderNearTarget()
    {
        NativeSeekSpinnerPolicy.ShouldAcceptSeekFirstFrame(120, 400).Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldAcceptSeekFirstFrame(399, 400).Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldAcceptSeekFirstFrame(0, 400).Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldAcceptSeekFirstFrame(10, -1).Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldAcceptSeekFirstFrame(397.5, 400).Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldAcceptSeekFirstFrame(397.4, 400).Should().BeFalse();
    }

    [Test]
    public void ShouldLiftVeilOnPlaying_ShouldBeFalse_WhenNotAwaitingFirstFrame()
    {
        NativeSeekSpinnerPolicy.ShouldLiftVeilOnPlaying(
                awaitingFirstFrame: false,
                seekSpinnerActive: false,
                decoderOwnsFirstFrame: false)
            .Should().BeFalse();
    }

    [Test]
    public void ShouldHoldStartupFirstFrameForSeek_ShouldBeFalse_WhenSeekTimeIsInvalid()
    {
        NativeSeekSpinnerPolicy.ShouldHoldStartupFirstFrameForSeek(
                isOriginalQuality: true,
                isHls: true,
                hasSeekTarget: true,
                sinceSeek: TimeSpan.FromSeconds(-1))
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldHoldStartupFirstFrameForSeek(
                isOriginalQuality: true,
                isHls: true,
                hasSeekTarget: true,
                sinceSeek: NativeSeekSpinnerPolicy.SeekFirstFrameHoldWindow)
            .Should().BeTrue();
    }

    [Test]
    public void ShouldHideAfterWindowsInstantSeek_ShouldBeTrue_OnlyWhenPlaying()
    {
        NativeSeekSpinnerPolicy.ShouldHideAfterWindowsInstantSeek(PlaybackState.Playing)
            .Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldHideAfterWindowsInstantSeek(PlaybackState.Buffering)
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldHideAfterWindowsInstantSeek(PlaybackState.Paused)
            .Should().BeFalse();
    }

    [Test]
    public void IsForwardPlaybackStep_ShouldIgnoreResumeJump_AndAcceptTick()
    {
        NativeSeekSpinnerPolicy.IsForwardPlaybackStep(null, 1772).Should().BeFalse();
        NativeSeekSpinnerPolicy.IsForwardPlaybackStep(0, 1772).Should().BeFalse();
        NativeSeekSpinnerPolicy.IsForwardPlaybackStep(1772, 1772.3).Should().BeTrue();
        NativeSeekSpinnerPolicy.IsForwardPlaybackStep(1772.3, 1772.3).Should().BeFalse();
    }

    [Test]
    public void ShouldPromoteWebBufferingToPlaying_ShouldRequireBufferingAndATick()
    {
        NativeSeekSpinnerPolicy.ShouldPromoteWebBufferingToPlaying(1772, 1772.3, PlaybackState.Buffering)
            .Should().BeTrue();
        NativeSeekSpinnerPolicy.ShouldPromoteWebBufferingToPlaying(1772, 1772.3, PlaybackState.Playing)
            .Should().BeFalse();
        NativeSeekSpinnerPolicy.ShouldPromoteWebBufferingToPlaying(1772, 1772.3, PlaybackState.Paused)
            .Should().BeFalse();
    }
}
