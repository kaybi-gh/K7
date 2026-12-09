using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.UnitTests.Entities.Discovery;

[TestFixture]
public class MediaRequestTests
{
    private static MediaRequest Request(MediaType mediaType, string? seasons) => new()
    {
        UserId = Guid.NewGuid(),
        MediaType = mediaType,
        ProviderName = "tmdb",
        ExternalId = "1399",
        Title = "Glass Orchard",
        Seasons = seasons
    };

    [Test]
    public void FormatSeasons_ShouldOrderAndKeepEachSeasonOnce_WhenSeasonsRepeat()
    {
        MediaRequest.FormatSeasons([3, 1, 3, 2]).Should().Be("1,2,3");
    }

    [Test]
    public void FormatSeasons_ShouldBeNull_WhenThereIsNoSeason()
    {
        MediaRequest.FormatSeasons([]).Should().BeNull();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public void ParseSeasons_ShouldBeEmpty_WhenNothingIsStored(string? stored)
    {
        MediaRequest.ParseSeasons(stored).Should().BeEmpty();
    }

    [Test]
    public void ParseSeasons_ShouldReadTheNumbers_AndLeaveOutWhatIsNotOne()
    {
        MediaRequest.ParseSeasons(" 4, 2,x,-1,2 ,0").Should().Equal(0, 2, 4);
    }

    [Test]
    public void QuotaCost_ShouldCountSeasons_WhenASeriesNamesThem()
    {
        Request(MediaType.Serie, "2,3,5").QuotaCost.Should().Be(3);
    }

    [Test]
    public void QuotaCost_ShouldBeOne_WhenASeriesWasAskedBeforeSeasons()
    {
        Request(MediaType.Serie, null).QuotaCost.Should().Be(1);
    }

    [Test]
    public void QuotaCost_ShouldBeOne_WhenTheTitleIsNotASeries()
    {
        Request(MediaType.Movie, "1,2").QuotaCost.Should().Be(1);
    }
}
