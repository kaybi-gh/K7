using AwesomeAssertions;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using NSubstitute;
using NUnit.Framework;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class UserVolumeExtensionsTests
{
    [TestCase(true, 0.4, 1)]
    [TestCase(true, 0, 0)]
    [TestCase(false, 0.4, 0)]
    public void SetUserVolume_ShouldBringTheSoundBack_OnlyWhenMutedAndAudible(bool muted, double volume, int expectedUnmutes)
    {
        var audio = Substitute.For<IAudioPlayerService>();
        var video = Substitute.For<IPlayerService>();
        audio.IsMuted.Returns(muted);
        video.IsMuted.Returns(muted);

        audio.SetUserVolume(volume);
        video.SetUserVolume(volume);

        audio.Received(1).SetVolume(volume);
        video.Received(1).SetVolume(volume);
        audio.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IAudioPlayerService.Unmute)).Should().Be(expectedUnmutes);
        video.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IPlayerService.Unmute)).Should().Be(expectedUnmutes);
    }
}
