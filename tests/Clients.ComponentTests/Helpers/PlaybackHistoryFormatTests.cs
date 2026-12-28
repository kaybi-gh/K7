using System.Globalization;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class PlaybackHistoryFormatTests
{
    private static readonly DateTime _now = new(2026, 12, 28, 0, 30, 0);

    [Test]
    public void Links_ShouldOpenTheAlbumAndTheArtist_ForATrack()
    {
        var item = new PlaybackHistoryItemDto { MediaId = Guid.NewGuid(), AlbumId = Guid.NewGuid(), ArtistId = Guid.NewGuid() };

        PlaybackHistoryFormat.Parent(item)!.Href.Should().Contain(item.AlbumId.ToString());
        PlaybackHistoryFormat.DetailUrl(item).Should().Contain(item.ArtistId.ToString());
    }

    [Test]
    public void Links_ShouldOpenTheSerieAndTheSeason_ForAnEpisode()
    {
        var item = new PlaybackHistoryItemDto { MediaId = Guid.NewGuid(), SerieId = Guid.NewGuid(), SeasonNumber = 2 };

        PlaybackHistoryFormat.Parent(item)!.Kind.Should().Be(MediaCardRelatedKind.Series);
        PlaybackHistoryFormat.DetailUrl(item).Should().Contain(item.SerieId.ToString()).And.NotBe(PlaybackHistoryFormat.Parent(item)!.Href);
    }

    [Test]
    public void Links_ShouldBeAbsent_ForAMovie()
    {
        var item = new PlaybackHistoryItemDto { MediaId = Guid.NewGuid() };

        PlaybackHistoryFormat.Parent(item).Should().BeNull();
        PlaybackHistoryFormat.DetailUrl(item).Should().BeNull();
    }

    [TestCase(12, "12 s")]
    [TestCase(120, "2 min")]
    [TestCase(126, "2 min 06")]
    [TestCase(5520, "1 h 32")]
    [TestCase(-5, "0 s")]
    public void Duration_ShouldKeepTheTwoLargestUnits_WhenGivenSeconds(double seconds, string expected) =>
        PlaybackHistoryFormat.Duration(seconds).Should().Be(expected);

    [TestCase("2026-12-28T00:10:00", "Today")]
    [TestCase("2026-12-27T23:50:00", "Yesterday")]
    [TestCase("2026-12-24T20:00:00", "24 Dec")]
    [TestCase("2025-12-24T20:00:00", "24 Dec 2025")]
    public void Day_ShouldNameTheDay_WhenRecentAndShowTheYear_WhenAnother(string date, string expected)
    {
        var localizer = Substitute.For<IStringLocalizer<SharedResource>>();
        localizer[Arg.Any<string>()].Returns(call => new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            PlaybackHistoryFormat.Day(DateTime.Parse(date, CultureInfo.InvariantCulture), _now, localizer)
                .Should().Be(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }
}
