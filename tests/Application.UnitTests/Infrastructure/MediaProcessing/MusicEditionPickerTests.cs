using System.Text.Json;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

[TestFixture]
public class MusicEditionPickerTests
{
    [Test]
    public void Pick_ShouldTakeTheAlbumAsItFirstCameOut_NotItsLaterLongerEditions()
    {
        // The shape of a real album: the first pressings, a year filled in as the first of
        // January, one early edition with bonus tracks, and the deluxe editions that followed.
        MusicEdition[] editions =
        [
            new("deluxe", true, "2009-03-23", 27),
            new("box", true, "2017-06-23", 91),
            new("year-only-bonus", true, "1997-01-01", 15),
            new("year-only", true, "1997-01-01", 12),
            new("uk", true, "1997-06-16", 12),
            new("japan", true, "1997-05-21", 12),
            new("promo", false, "1997-04-01", 12)
        ];

        MusicEditionPicker.Pick(editions)!.Id.Should().Be("japan");
        MusicEditionPicker.Pick(editions.Reverse())!.Id.Should().Be("japan", "the order of the answer does not matter");
    }

    [Test]
    public void Pick_ShouldSettleATieByTheIdentifier_AndPreferAKnownDayToAYearAlone()
    {
        MusicEditionPicker.Pick([new("b", true, "2001-03-12", 14), new("a", true, "2001-03-12", 14)])!.Id.Should().Be("a");
        MusicEditionPicker.Pick([new("year", true, "2001", 14), new("day", true, "2001-11-30", 14)])!.Id.Should().Be("day");
        MusicEditionPicker.Pick([new("month", true, "2001-03", 14), new("later", true, "2001-04-02", 14)])!.Id.Should().Be("month");
    }

    [Test]
    public void Pick_ShouldFallBackOnAnyEdition_WhenNoneIsOfficial_AndGiveNothingWithoutTracks()
    {
        MusicEditionPicker.Pick([new("bootleg", false, "1999-05-05", 9), new("undated", false, null, 9)])!.Id.Should().Be("bootleg");
        MusicEditionPicker.Pick([new("empty", true, "1999-05-05", 0), new("", true, "1999-05-05", 9)]).Should().BeNull();
        MusicEditionPicker.Pick([]).Should().BeNull();
    }

    [Test]
    public void ReadEditions_ShouldAddUpTheTracksOfEveryDisc()
    {
        var answer = JsonDocument.Parse(
            """
            {"releases":[
              {"id":"r1","status":"Official","date":"1997-05-21","media":[{"track-count":6},{"track-count":6}]},
              {"id":"r2","status":"Promotion","media":[{"track-count":4}]},
              {"status":"Official","media":[{"track-count":4}]}]}
            """).RootElement;

        var editions = MusicBrainzExternalCatalogProvider.ReadEditions(answer);

        editions.Should().Equal(new MusicEdition("r1", true, "1997-05-21", 12), new MusicEdition("r2", false, null, 4));
    }

    [Test]
    public void Mirror_ShouldListTheTracksOfTheEditionPicked_AndNameIt()
    {
        var album = new LidarrMetadataMirror.MirrorAlbum(
            "group", "Album", "Album", null, null, null, null, null, null, null, null,
            [
                new("Official", [Track("Long 1"), Track("Long 2", 2), Track("Long 3", 3)], "deluxe", "2010-01-05"),
                new("Official", [Track("One"), Track("Two", 2)], "original", "1999-09-09")
            ]);

        LidarrMetadataMirror.PickEdition(album)!.Id.Should().Be("original");
        LidarrMetadataMirror.ReadTracks(album).Select(t => t.Title).Should().Equal("One", "Two");
    }

    private static LidarrMetadataMirror.MirrorTrack Track(string name, int position = 1) => new(name, position, 1, null);
}
