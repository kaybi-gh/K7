using AwesomeAssertions;
using K7.Clients.Shared.Helpers;
using NUnit.Framework;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class VideoPlayerTitleHelperTests
{
    [TestCase("Show", "Pilot", "Pilot", "Show \u00B7 S01E02")]
    [TestCase("Mission - Unknown", "Part 1 - The end", "Part 1 - The end", "Mission - Unknown \u00B7 S01E02")]
    [TestCase("Show", null, "Show", "S01E02")]
    [TestCase(null, "Pilot", "Pilot", "S01E02")]
    [TestCase(null, null, "S01E02", null)]
    public void Split_ShouldGiveTheEpisodeThenItsSeries(string? serie, string? episode, string main, string? detail)
    {
        var title = VideoPlayerTitleHelper.Split(VideoPlayerTitleHelper.FormatEpisode(serie, episode, 1, 2));

        title.Should().Be(new VideoPlayerTitle(main, detail));
    }

    [TestCase("Movie", 2012, "Movie", "2012")]
    [TestCase("Movie (Director's cut)", 2012, "Movie (Director's cut)", "2012")]
    [TestCase("Movie", null, "Movie", null)]
    public void Split_ShouldGiveTheMovieThenItsYear(string movie, int? year, string main, string? detail)
    {
        var title = VideoPlayerTitleHelper.Split(VideoPlayerTitleHelper.FormatMovie(movie, year));

        title.Should().Be(new VideoPlayerTitle(main, detail));
    }

    [TestCase(null, "")]
    [TestCase("Holidays at the beach", "Holidays at the beach")]
    public void Split_ShouldKeepAnyOtherTextWhole(string? text, string main) =>
        VideoPlayerTitleHelper.Split(text).Should().Be(new VideoPlayerTitle(main, null));

    [Test]
    public void IsLong_ShouldBeTrue_WhenTheTitleNeedsASmallerSize()
    {
        VideoPlayerTitleHelper.Split(new string('a', 61)).IsLong.Should().BeTrue();
        VideoPlayerTitleHelper.Split("Movie (2012)").IsLong.Should().BeFalse();
    }
}
