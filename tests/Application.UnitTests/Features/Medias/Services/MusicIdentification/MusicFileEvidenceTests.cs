using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Domain.Models;

namespace K7.Server.Application.UnitTests.Features.Medias.Services.MusicIdentification;

[TestFixture]
public class MusicFileEvidenceTests
{
    [Test]
    public void Create_ShouldDropTitleAndKeepPosition_WhenFileNameIsARipperPlaceholder()
    {
        var evidence = Create("Track 04", new MediaIdentification("Track 04") { AlbumName = "Moon Safari", ArtistName = "Air" });

        evidence.Title.Should().BeNull();
        evidence.TrackNumber.Should().Be(4);
        evidence.PathAlbum.Should().Be("Moon Safari");
    }

    [Test]
    public void Create_ShouldKeepFileNameTitle_WhenItIsARealTitle()
    {
        var evidence = Create("04 - All I Need", new MediaIdentification("All I Need") { TrackNumber = 4 });

        evidence.Title.Should().Be("All I Need");
        evidence.TrackNumber.Should().Be(4);
    }

    private static MusicFileEvidence Create(string fileName, MediaIdentification pathIdentification) =>
        MusicFileEvidence.Create(
            Guid.NewGuid(),
            $"/music/Air/Moon Safari/{fileName}.flac",
            fileName,
            "Moon Safari",
            "/music",
            pathIdentification,
            tags: null);
}
