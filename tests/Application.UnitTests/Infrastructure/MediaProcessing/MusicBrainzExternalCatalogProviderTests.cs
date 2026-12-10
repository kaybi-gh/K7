using System.Text.Json;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

[TestFixture]
public class MusicBrainzExternalCatalogProviderTests
{
    [TestCase("Album", false, MusicReleaseKinds.Album)]
    [TestCase("EP", false, MusicReleaseKinds.Ep)]
    [TestCase("single", false, MusicReleaseKinds.Single)]
    [TestCase("Album", true, MusicReleaseKinds.Other)]
    [TestCase("Broadcast", false, MusicReleaseKinds.Other)]
    [TestCase(null, false, MusicReleaseKinds.Other)]
    public void ToKind_ShouldOnlyKeepPlainAlbumsEpsAndSingles(string? primaryType, bool hasSecondaryTypes, string expected)
    {
        MusicBrainzExternalCatalogProvider.ToKind(primaryType, hasSecondaryTypes).Should().Be(expected);
    }

    [Test]
    public void ParseDate_ShouldOnlyTakeAFullDay_WhileTheYearIsReadFromAnyDate()
    {
        MusicBrainzExternalCatalogProvider.ParseDate("2001-03-12").Should().Be(new DateOnly(2001, 3, 12));
        MusicBrainzExternalCatalogProvider.ParseDate("2001-03").Should().BeNull();
        MusicBrainzExternalCatalogProvider.ParseDate("").Should().BeNull();
        MusicBrainzExternalCatalogProvider.ParseYear("2001-03").Should().Be(2001);
        MusicBrainzExternalCatalogProvider.ParseYear("2001").Should().Be(2001);
        MusicBrainzExternalCatalogProvider.ParseYear(null).Should().BeNull();
        MusicBrainzExternalCatalogProvider.ParseYear("????").Should().BeNull();
    }

    [Test]
    public void EscapeLucene_ShouldDropWhatTheSearchReadsAsAnOperator()
    {
        MusicBrainzExternalCatalogProvider.EscapeLucene("AC/DC  (live) \"back\" in:black!").Should().Be("AC DC live back in black");
        MusicBrainzExternalCatalogProvider.EscapeLucene("Guns N' Roses").Should().Be("Guns N' Roses");
    }

    [Test]
    public void ReadReleaseGroup_ShouldReadTheKindTheDateAndTheCreditedArtists()
    {
        var json = """
            {
              "id": "48117b90-a16e-34ca-a514-19c702df1158",
              "title": "Discovery",
              "primary-type": "Album",
              "secondary-types": [],
              "first-release-date": "2001-03-12",
              "artist-credit": [
                { "name": "Daft Punk", "joinphrase": " & ", "artist": { "id": "056e4f3e-d505-4dad-8ec1-d04f521cbb56" } },
                { "name": "Friends", "artist": { "id": "11111111-d505-4dad-8ec1-d04f521cbb56" } }
              ]
            }
            """;

        var release = MusicBrainzExternalCatalogProvider.ReadReleaseGroup(JsonDocument.Parse(json).RootElement, null, null)!;

        release.MediaType.Should().Be(MediaType.MusicAlbum);
        release.ExternalId.Should().Be("48117b90-a16e-34ca-a514-19c702df1158");
        release.Title.Should().Be("Discovery");
        release.ReleaseYear.Should().Be(2001);
        release.ReleaseDate.Should().Be(new DateOnly(2001, 3, 12));
        release.ReleaseKind.Should().Be(MusicReleaseKinds.Album);
        release.Subtitle.Should().Be("Daft Punk & Friends");
        release.ParentExternalId.Should().Be("056e4f3e-d505-4dad-8ec1-d04f521cbb56");
        release.PosterUrl.Should().StartWith("https://coverartarchive.org/release-group/48117b90-a16e-34ca-a514-19c702df1158/front-");
    }

    [Test]
    public void ReadReleaseGroup_ShouldKeepTheArtistOfTheList_AndCallALiveAlbumSomethingElse()
    {
        var json = """{"id":"a","title":"Alive 2007","primary-type":"Album","secondary-types":["Live"],"first-release-date":"2007"}""";

        var release = MusicBrainzExternalCatalogProvider.ReadReleaseGroup(JsonDocument.Parse(json).RootElement, "artist-id", 500)!;

        release.ReleaseKind.Should().Be(MusicReleaseKinds.Other);
        release.ParentExternalId.Should().Be("artist-id");
        release.ReleaseDate.Should().BeNull();
        release.ReleaseYear.Should().Be(2007);
        release.Subtitle.Should().BeNull();
    }

    [Test]
    public void Cover_ShouldPointStraightAtTheFileOfTheArchive_OrGiveNothingWhenNoCoverIsKnown()
    {
        MusicBrainzExternalCatalogProvider.Cover("f320c1e5-c6f0-4266-a9d6-dcdc2b016530", 44645252561, 250).Should().Be(
            "https://archive.org/download/mbid-f320c1e5-c6f0-4266-a9d6-dcdc2b016530/mbid-f320c1e5-c6f0-4266-a9d6-dcdc2b016530-44645252561_thumb250.jpg");
        MusicBrainzExternalCatalogProvider.Cover("f320c1e5-c6f0-4266-a9d6-dcdc2b016530", null, 250).Should().BeNull();
        MusicBrainzExternalCatalogProvider.Cover(null, 44645252561, 250).Should().BeNull();
    }

    [Test]
    public void ReadReleaseGroup_ShouldGiveNothing_WithoutAnIdentifierOrATitle()
    {
        MusicBrainzExternalCatalogProvider.ReadReleaseGroup(JsonDocument.Parse("""{"title":"x"}""").RootElement, null, null).Should().BeNull();
        MusicBrainzExternalCatalogProvider.ReadReleaseGroup(JsonDocument.Parse("""{"id":"a","title":""}""").RootElement, null, null).Should().BeNull();
    }

    [Test]
    public void EscapeLucene_ShouldReadTheOperatorWordsAsWords()
    {
        MusicBrainzExternalCatalogProvider.EscapeLucene("Love AND Rockets").Should().Be("Love and Rockets");
        MusicBrainzExternalCatalogProvider.EscapeLucene("NOT OR").Should().Be("not or");
        MusicBrainzExternalCatalogProvider.EscapeLucene("Andy Orbison").Should().Be("Andy Orbison");
    }

    [Test]
    public void EnsureJson_ShouldSayTheServiceIsOutOfReach_WhenItAnswersAPageInsteadOfData()
    {
        using var page = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("<!DOCTYPE html><title>Verifying your browser</title>", System.Text.Encoding.UTF8, "text/html"),
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://api.listenbrainz.org/1/stats/sitewide/artists")
        };

        var act = () => MusicBrainzExternalCatalogProvider.EnsureJson(page);

        act.Should().Throw<HttpRequestException>().WithMessage("api.listenbrainz.org answered text/html instead of JSON*");
    }

    [Test]
    public void EnsureJson_ShouldLetDataThrough()
    {
        using var data = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
        };
        using var untyped = new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent([]) };

        MusicBrainzExternalCatalogProvider.EnsureJson(data);
        MusicBrainzExternalCatalogProvider.EnsureJson(untyped);
    }

    [TestCase("AC/DC", "acdc")]
    [TestCase("ac dc", "acdc")]
    [TestCase("  Sigur R\u00f3s ", "sigurr\u00f3s")]
    [TestCase(null, "")]
    public void Fold_ShouldKeepTheLettersAndDigitsOfAName(string? name, string expected) =>
        LidarrMetadataMirror.Fold(name).Should().Be(expected);
}
