using K7.Clients.Shared.Models;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Playlists;
using K7.Shared.Interfaces;

namespace K7.Clients.ComponentTests.Models;

[TestFixture]
public class PlaylistRowViewModelTests
{
    private static PlaylistRowViewModel Row(MediaType type, PlaylistItemDto item) =>
        PlaylistRowViewModel.From(item, type, Substitute.For<IK7ServerService>(), "Untitled");

    [Test]
    public void From_ShouldOpenThePageOfAnEpisode_WhenItsSeriesIsKnown()
    {
        var serieId = Guid.NewGuid();

        var row = Row(MediaType.SerieEpisode, new PlaylistItemDto { SerieId = serieId, SeasonNumber = 1, EpisodeNumber = 3 });

        row.Href.Should().Be($"/series/{serieId}/seasons/1/episodes/3");
        row.Title.Should().Be("Untitled");
    }

    [Test]
    public void From_ShouldHaveNoPage_ForATrackOrAnEpisodeOfAnOlderServer()
    {
        Row(MediaType.MusicTrack, new PlaylistItemDto()).Href.Should().BeNull();
        Row(MediaType.SerieEpisode, new PlaylistItemDto()).Href.Should().BeNull();
    }

    [Test]
    public void ToQueueItem_ShouldBeNull_WhenTheTrackHasNoFile()
    {
        var row = Row(MediaType.MusicTrack, new PlaylistItemDto());

        row.IsUnavailable.Should().BeTrue();
        row.ToQueueItem().Should().BeNull();
    }
}
