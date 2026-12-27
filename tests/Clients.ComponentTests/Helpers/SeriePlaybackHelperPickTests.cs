using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class SeriePlaybackHelperPickTests
{
    [Test]
    public void PickEpisodeToPlay_ShouldTakeTheLastOneLeftInTheMiddle_WhenSeveralAreStarted()
    {
        LiteSerieEpisodeDto[] episodes =
        [
            Episode(1, new UserMediaStateDto { ProgressPercentage = 40, LastInteractedAt = new DateTime(2026, 1, 1) }),
            Episode(2),
            Episode(3, new UserMediaStateDto { ProgressPercentage = 10, LastInteractedAt = new DateTime(2026, 2, 1) })
        ];

        SeriePlaybackHelper.PickEpisodeToPlay(episodes)!.EpisodeNumber.Should().Be(3);
    }

    [Test]
    public void PickEpisodeToPlay_ShouldTakeTheFirstOneNotWatched_WhenNoneIsStarted()
    {
        LiteSerieEpisodeDto[] episodes = [Episode(1, Watched), Episode(2, playable: false), Episode(3), Episode(4)];

        SeriePlaybackHelper.PickEpisodeToPlay(episodes)!.EpisodeNumber.Should().Be(3);
    }

    [Test]
    public void PickEpisodeToPlay_ShouldStartAgain_WhenAllAreWatched()
    {
        SeriePlaybackHelper.PickEpisodeToPlay([Episode(1, Watched), Episode(2, Watched)])!.EpisodeNumber.Should().Be(1);
        SeriePlaybackHelper.PickEpisodeToPlay([Episode(1, playable: false)]).Should().BeNull();
    }

    private static UserMediaStateDto Watched => new() { IsCompleted = true, ProgressPercentage = 100 };

    private static LiteSerieEpisodeDto Episode(int number, UserMediaStateDto? state = null, bool playable = true) => new()
    {
        Id = Guid.NewGuid(),
        Title = $"Episode {number}",
        EpisodeNumber = number,
        IndexedFileId = playable ? Guid.NewGuid() : null,
        UserState = state
    };
}
