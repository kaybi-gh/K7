using K7.Clients.Shared.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class AndroidAudioRecoveryPolicyTests
{
    [TestCase(2000, null, true)]
    [TestCase(2001, null, true)]
    [TestCase(2002, null, true)]
    [TestCase(2004, 503, true)]
    [TestCase(2004, 429, true)]
    [TestCase(2004, 401, false)]
    [TestCase(2004, 404, false)]
    [TestCase(2005, null, false)]
    [TestCase(3001, null, false)]
    public void IsTransient_ShouldOnlyAcceptFailuresThatCanHeal(int errorCode, int? httpStatus, bool expected)
    {
        AndroidAudioRecoveryPolicy.IsTransient(errorCode, httpStatus).Should().Be(expected);
    }

    [TestCase(null, true)]
    [TestCase(503, true)]
    [TestCase(401, false)]
    [TestCase(403, false)]
    public void ShouldRetryLoad_ShouldFailAtOnce_WhenTokenIsRejected(int? httpStatus, bool expected)
    {
        AndroidAudioRecoveryPolicy.ShouldRetryLoad(httpStatus).Should().Be(expected);
    }

    [TestCase(1, 2)]
    [TestCase(2, 4)]
    [TestCase(4, 16)]
    [TestCase(5, 30)]
    [TestCase(40, 30)]
    public void NextDelay_ShouldBackOffUpToThirtySeconds(int attempt, int expectedSeconds)
    {
        AndroidAudioRecoveryPolicy.NextDelay(attempt, TimeSpan.Zero)
            .Should().Be(TimeSpan.FromSeconds(expectedSeconds));
    }

    [Test]
    public void NextDelay_ShouldGiveUp_WhenOutageLastsTooLong()
    {
        AndroidAudioRecoveryPolicy.NextDelay(3, AndroidAudioRecoveryPolicy.GiveUpAfter).Should().BeNull();
    }
}
