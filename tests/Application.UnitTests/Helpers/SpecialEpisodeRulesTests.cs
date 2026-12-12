using K7.Server.Application.Helpers;

namespace K7.Server.Application.UnitTests.Helpers;

[TestFixture]
public class SpecialEpisodeRulesTests
{
    [TestCase(105, 105)]
    [TestCase(105, 90)]
    [TestCase(24, 28)]
    public void RuntimeMatches_ShouldBeTrue_WhenTheFileHasAboutTheLengthOfTheEpisode(int runtime, int fileMinutes)
    {
        SpecialEpisodeRules.RuntimeMatches(runtime, TimeSpan.FromMinutes(fileMinutes)).Should().BeTrue();
    }

    [Test]
    public void RuntimeContradicts_ShouldBeTrue_WhenAMovieFileIsReadAsAShortSpecial()
    {
        // Jujutsu Kaisen 0 (105 minutes) read as the 30 minute special TMDb numbers S00E02.
        SpecialEpisodeRules.RuntimeContradicts(30, TimeSpan.FromMinutes(105)).Should().BeTrue();
    }

    [TestCase(null, 105)]
    [TestCase(30, null)]
    [TestCase(0, 105)]
    public void RuntimeContradicts_ShouldBeFalse_WhenALengthIsUnknown(int? runtime, int? fileMinutes)
    {
        var duration = fileMinutes is { } minutes ? TimeSpan.FromMinutes(minutes) : (TimeSpan?)null;

        SpecialEpisodeRules.RuntimeContradicts(runtime, duration).Should().BeFalse();
        SpecialEpisodeRules.RuntimeMatches(runtime, duration).Should().BeTrue();
    }

    [TestCase(0, true)]
    [TestCase(1, false)]
    public void IsSpecial_ShouldBeTrue_WhenTheSeasonIsZero(int season, bool expected)
    {
        SpecialEpisodeRules.IsSpecial(season).Should().Be(expected);
    }
}
