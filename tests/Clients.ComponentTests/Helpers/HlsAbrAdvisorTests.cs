using K7.Clients.Shared.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

public class HlsAbrAdvisorTests
{
    private static HlsAbrObservation Sample(
        int index = 2,
        int count = 4,
        int currentBitrate = 3_500_000,
        int higherBitrate = 6_000_000,
        double buffer = 20,
        double throughput = 8_000_000,
        int waitMs = 0,
        int status = 200,
        int active = 1,
        double sinceSwitch = 30,
        bool locked = false) =>
        new(
            index,
            count,
            currentBitrate,
            higherBitrate,
            buffer,
            throughput,
            waitMs,
            status,
            active,
            sinceSwitch,
            locked);

    [Test]
    public void Decide_ShouldHold_WhenTheServerWaitIsLongAndTheBufferIsHealthy()
    {
        var step = HlsAbrAdvisor.Decide(Sample(waitMs: 2000, throughput: 400_000, buffer: 12));

        step.Should().Be(HlsAbrStep.Hold);
    }

    [Test]
    public void Decide_ShouldStepDownOnce_WhenTheServerIsBusyAndTheBufferIsCritical()
    {
        var step = HlsAbrAdvisor.Decide(Sample(waitMs: 2000, throughput: 8_000_000, buffer: 1, sinceSwitch: 30));

        step.Should().Be(HlsAbrStep.Down);
    }

    [Test]
    public void Decide_ShouldHold_WhenOtherEncodesAreRunningAndTheLinkStillFits()
    {
        var step = HlsAbrAdvisor.Decide(Sample(active: 3, throughput: 4_000_000, buffer: 8, waitMs: 0));

        step.Should().Be(HlsAbrStep.Hold);
    }

    [Test]
    public void Decide_ShouldStepDown_WhenTheClientLinkCannotSustainTheRung()
    {
        var step = HlsAbrAdvisor.Decide(Sample(
            waitMs: 20,
            throughput: 1_000_000,
            buffer: 3,
            currentBitrate: 3_500_000,
            sinceSwitch: 20));

        step.Should().Be(HlsAbrStep.Down);
    }

    [Test]
    public void Decide_ShouldStepUp_WhenTheBufferAndLinkCanCarryTheNextRung()
    {
        var step = HlsAbrAdvisor.Decide(Sample(
            buffer: 24,
            throughput: 10_000_000,
            higherBitrate: 6_000_000,
            sinceSwitch: 20));

        step.Should().Be(HlsAbrStep.Up);
    }

    [Test]
    public void Decide_ShouldHold_WhenLockedOrInsideTheCooldown()
    {
        HlsAbrAdvisor.Decide(Sample(locked: true, throughput: 100_000, buffer: 1)).Should().Be(HlsAbrStep.Hold);
        HlsAbrAdvisor.Decide(Sample(throughput: 100_000, buffer: 1, sinceSwitch: 1, waitMs: 0)).Should().Be(HlsAbrStep.Hold);
    }

    [Test]
    public void Decide_ShouldHold_WhenAServerErrorJustHappenedAndTheBufferIsFine()
    {
        HlsAbrAdvisor.Decide(Sample(status: 503, buffer: 15, throughput: 500_000)).Should().Be(HlsAbrStep.Hold);
    }

    private static readonly int[] Ladder =
    [
        200_000,
        400_000,
        800_000,
        1_500_000,
        3_500_000,
        6_000_000
    ];

    [Test]
    public void SelectIndex_ShouldJumpToTheFittingRung_WhenTheBufferIsAlreadyTight()
    {
        var index = HlsAbrAdvisor.SelectIndex(Ladder, Sample(
            index: 5,
            count: Ladder.Length,
            currentBitrate: 6_000_000,
            throughput: 1_200_000,
            buffer: 2,
            sinceSwitch: 1,
            waitMs: 0));

        index.Should().Be(2);
    }

    [Test]
    public void SelectIndex_ShouldHold_WhenTheServerWaitIsLongAndTheBufferIsHealthy()
    {
        var index = HlsAbrAdvisor.SelectIndex(Ladder, Sample(
            index: 5,
            count: Ladder.Length,
            waitMs: 2000,
            throughput: 400_000,
            buffer: 12));

        index.Should().Be(-1);
    }
}
