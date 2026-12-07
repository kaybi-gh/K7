using System.Text.Json;
using K7.Server.Domain.Enums;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Infrastructure.MediaProcessing;

[TestFixture]
public class LidarrMetadataMirrorTests
{
    private const string ArtistId = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string AlbumId = "48117b90-a16e-34ca-a514-19c702df1158";

    private static readonly JsonSerializerOptions _options = new() { PropertyNameCaseInsensitive = true };

    private const string ArtistJson = """
        {
          "id": "056e4f3e-d505-4dad-8ec1-d04f521cbb56",
          "artistname": "Daft Punk",
          "disambiguation": "French electronic duo",
          "overview": "Daft Punk were a French electronic music duo.",
          "genres": ["House", "Electronic", "", "Disco", "Funk", "Techno", "Synth-pop"],
          "images": [
            { "CoverType": "Banner", "Url": "https://cache/banner.jpg", "remoteUrl": "https://assets.fanart.tv/banner.jpg" },
            { "CoverType": "Poster", "Url": "https://cache/poster.jpg", "remoteUrl": "http://assets.fanart.tv/poster.jpg" },
            { "CoverType": "Fanart", "Url": "https://cache/fanart.jpg", "remoteUrl": "https://assets.fanart.tv/fanart.jpg" }
          ],
          "Albums": [
            { "Id": "a1", "Title": "Homework", "Type": "Album", "SecondaryTypes": [], "ReleaseStatuses": ["Official"], "ReleaseDate": "1997-01-20" },
            { "Id": "a2", "Title": "Alive 2007", "Type": "Album", "SecondaryTypes": ["Live"], "ReleaseStatuses": ["Official", "Bootleg"], "ReleaseDate": "2007-11-19" },
            { "Id": "a3", "Title": "Live in NYC", "Type": "Album", "SecondaryTypes": ["Live"], "ReleaseStatuses": ["Bootleg"], "ReleaseDate": "2005-01-01" },
            { "Id": "a4", "Title": "Da Funk", "Type": "Single", "SecondaryTypes": [], "ReleaseStatuses": ["Official"], "ReleaseDate": null },
            { "Id": "a5", "Title": "Unknown", "Type": "Album", "SecondaryTypes": [], "ReleaseStatuses": [], "ReleaseDate": "2001-01-01" }
          ]
        }
        """;

    private const string AlbumJson = """
        {
          "id": "48117b90-a16e-34ca-a514-19c702df1158",
          "title": "Discovery",
          "type": "Album",
          "secondarytypes": [],
          "releasedate": "2001-02-26",
          "artistid": "056e4f3e-d505-4dad-8ec1-d04f521cbb56",
          "genres": ["House"],
          "images": [
            { "CoverType": "Disc", "remoteUrl": "https://coverartarchive.org/release/r2/2-1200.jpg" },
            { "CoverType": "Cover", "remoteUrl": "https://coverartarchive.org/release/r1/1-1200.jpg" }
          ],
          "artists": [
            { "id": "11111111-d505-4dad-8ec1-d04f521cbb56", "artistname": "Somebody else" },
            { "id": "056e4f3e-d505-4dad-8ec1-d04f521cbb56", "artistname": "Daft Punk" }
          ],
          "Releases": [
            { "Status": "Bootleg", "Tracks": [ { "TrackName": "Wrong", "TrackPosition": 1, "MediumNumber": 1, "DurationMs": 1000 } ] },
            {
              "Status": "Official",
              "Tracks": [
                { "TrackName": "Bonus", "TrackPosition": 1, "MediumNumber": 2, "DurationMs": null },
                { "TrackName": "Aerodynamic", "TrackPosition": 2, "MediumNumber": 1, "DurationMs": 207533 },
                { "TrackName": "One More Time", "TrackPosition": 1, "MediumNumber": 1, "DurationMs": 320840 }
              ]
            }
          ],
          "releasestatuses": ["Official"]
        }
        """;

    private static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, _options)!;

    [Test]
    public void ToArtist_ShouldReadTheNameTheTextAndThePictures()
    {
        var artist = LidarrMetadataMirror.ToArtist(Read<LidarrMetadataMirror.MirrorArtist>(ArtistJson))!;

        artist.MediaType.Should().Be(MediaType.MusicArtist);
        artist.ExternalId.Should().Be(ArtistId);
        artist.Title.Should().Be("Daft Punk");
        artist.Overview.Should().Be("Daft Punk were a French electronic music duo.");
        artist.PosterUrl.Should().Be("https://assets.fanart.tv/poster.jpg", "a picture is never asked without TLS");
        artist.BackdropUrl.Should().Be("https://assets.fanart.tv/fanart.jpg");
    }

    [Test]
    public void ToArtist_ShouldSayWhoTheArtistIs_WhenNoTextIsWritten()
    {
        var artist = LidarrMetadataMirror.ToArtist(
            new LidarrMetadataMirror.MirrorArtist(ArtistId, "Imagine", "French band", null, null, null, null))!;

        artist.Overview.Should().Be("French band");
        artist.PosterUrl.Should().BeNull();
    }

    [Test]
    public void ToReleases_ShouldKeepWhatCameOutOfficially_LatestFirst()
    {
        var releases = LidarrMetadataMirror.ToReleases(Read<LidarrMetadataMirror.MirrorArtist>(ArtistJson), 250);

        releases.Select(r => r.ExternalId).Should().Equal("a2", "a1", "a4");
        releases[0].ReleaseKind.Should().Be(MusicReleaseKinds.Other, "a live album is not a studio album");
        releases[1].ReleaseKind.Should().Be(MusicReleaseKinds.Album);
        releases[1].ReleaseDate.Should().Be(new DateOnly(1997, 1, 20));
        releases[1].Subtitle.Should().Be("Daft Punk");
        releases[1].ParentExternalId.Should().Be(ArtistId);
        releases[1].PosterUrl.Should().Be("https://coverartarchive.org/release-group/a1/front-250");
        releases[2].ReleaseKind.Should().Be(MusicReleaseKinds.Single);
        releases[2].ReleaseYear.Should().BeNull();
    }

    [Test]
    public void ToAlbum_ShouldReadTheArtistOfTheAlbumAndItsCoverAtTheSizeShown()
    {
        var album = LidarrMetadataMirror.ToAlbum(Read<LidarrMetadataMirror.MirrorAlbum>(AlbumJson), 500)!;

        album.MediaType.Should().Be(MediaType.MusicAlbum);
        album.ExternalId.Should().Be(AlbumId);
        album.Title.Should().Be("Discovery");
        album.ReleaseYear.Should().Be(2001);
        album.Subtitle.Should().Be("Daft Punk");
        album.ParentExternalId.Should().Be(ArtistId);
        album.ReleaseKind.Should().Be(MusicReleaseKinds.Album);
        album.PosterUrl.Should().Be("https://coverartarchive.org/release/r1/1-500.jpg");
    }

    [Test]
    public void ReadTracks_ShouldTakeAnOfficialEdition_DiscAfterDisc()
    {
        var tracks = LidarrMetadataMirror.ReadTracks(Read<LidarrMetadataMirror.MirrorAlbum>(AlbumJson));

        tracks.Select(t => t.Title).Should().Equal("One More Time", "Aerodynamic", "Bonus");
        tracks.Select(t => t.Position).Should().Equal(1, 2, 3);
        tracks[0].DurationSeconds.Should().Be(320);
        tracks[2].DurationSeconds.Should().BeNull();
    }

    [TestCase("https://coverartarchive.org/release/r1/1-1200.jpg", 250, "https://coverartarchive.org/release/r1/1-250.jpg")]
    [TestCase("https://coverartarchive.org/release/r1/1-1200.jpg", 500, "https://coverartarchive.org/release/r1/1-500.jpg")]
    [TestCase("https://elsewhere/cover.png", 250, "https://elsewhere/cover.png")]
    [TestCase(null, 250, null)]
    public void SizedCover_ShouldAskTheArchiveForTheSizeShown(string? url, int size, string? expected)
    {
        LidarrMetadataMirror.SizedCover(url, size).Should().Be(expected);
    }
}
