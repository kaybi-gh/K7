using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Players;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class TopTracksTests
{
    [TestCase(0, 0)]
    [TestCase(2, 2)]
    [TestCase(3, 3)]
    [TestCase(4, 3)]
    [TestCase(5, 5)]
    [TestCase(10, 9)]
    [TestCase(11, 11)]
    [TestCase(20, 11)]
    public void FullCount_ShouldFillTheCardsThenBothColumns(int available, int expected) =>
        TopTracks.FullCount(available).Should().Be(expected);

    [TestCase(6, 5)]
    [TestCase(20, 7)]
    public void FullCount_ShouldStopAtTheHeightOfTheShelf(int available, int expected) =>
        TopTracks.FullCount(available, max: 7).Should().Be(expected);

    [Test]
    public void Render_ShouldShowEveryTrackWithoutATitle_WhenTheRankingIsThePage()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddSingleton(Substitute.For<IAudioPlayerService>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        ctx.ComponentFactories.AddStub<TrackContextMenu>();
        ctx.ComponentFactories.AddStub<RatingStars>();
        var tracks = Enumerable.Range(1, 12)
            .Select(i => new TopTrackViewModel(
                new AudioQueueItem { IndexedFileId = Guid.NewGuid(), MediaId = Guid.NewGuid(), Title = $"Track {i}", Artist = "Artist", AlbumTitle = "Album" }))
            .ToList();

        var cut = ctx.Render<TopTracks>(parameters => parameters.Add(t => t.Tracks, tracks).Add(t => t.Whole, true));

        cut.FindAll(".media-list-row").Should().HaveCount(12);
        cut.FindAll(".top-tracks__card").Should().HaveCount(3);
        cut.FindAll(".top-tracks__head").Should().BeEmpty();
    }
}
