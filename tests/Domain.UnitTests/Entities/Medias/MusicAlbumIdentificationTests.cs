using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Enums;

namespace K7.Server.Domain.UnitTests.Entities.Medias;

[TestFixture]
public class MusicAlbumIdentificationTests
{
    [Test]
    public void ApplyLightMetadata_ShouldAddProviderIdsOnly_WhenMatchIsUnconfirmed()
    {
        var album = new MusicAlbum
        {
            Title = "Fire Within (my rip)",
            Overview = "Local notes",
            ReleaseDate = new DateOnly(2013, 1, 1)
        };

        album.ApplyLightMetadata(Metadata());

        album.Title.Should().Be("Fire Within (my rip)");
        album.Overview.Should().Be("Local notes");
        album.ReleaseDate.Should().Be(new DateOnly(2013, 1, 1));
        album.ExternalIds.Should().ContainSingle(e => e.ProviderName == "musicbrainz" && e.Value == "rg-1");
    }

    [Test]
    public void ApplyMetadata_ShouldOverwriteTitle_WhenMatchIsTrusted()
    {
        var album = new MusicAlbum { Title = "Fire Within (my rip)" };

        album.ApplyMetadata(Metadata());

        album.Title.Should().Be("Fire Within");
        album.ExternalIds.Should().ContainSingle(e => e.ProviderName == "musicbrainz" && e.Value == "rg-1");
    }

    [TestCase(MusicIdentificationSource.Manual, true)]
    [TestCase(MusicIdentificationSource.Local, true)]
    [TestCase(MusicIdentificationSource.TagSearch, false)]
    [TestCase(MusicIdentificationSource.EmbeddedId, false)]
    [TestCase(null, false)]
    public void HasSettledIdentification_ShouldBeTrue_WhenAnAdministratorDecided(
        MusicIdentificationSource? source,
        bool expected)
    {
        new MusicAlbum { Title = "A", IdentificationSource = source }.HasSettledIdentification.Should().Be(expected);
    }

    [TestCase(MusicIdentificationConfidence.Medium, true)]
    [TestCase(MusicIdentificationConfidence.High, false)]
    [TestCase(MusicIdentificationConfidence.Low, false)]
    [TestCase(null, false)]
    public void AllowsOnlyLightEnrichment_ShouldBeTrue_WhenConfidenceIsMedium(
        MusicIdentificationConfidence? confidence,
        bool expected)
    {
        new MusicAlbum { Title = "A", IdentificationConfidence = confidence }
            .AllowsOnlyLightEnrichment.Should().Be(expected);
    }

    private static ExternalMusicAlbumMetadata Metadata() =>
        new()
        {
            Title = "Fire Within",
            Overview = "Provider overview",
            ReleaseDate = new DateOnly(2013, 9, 23),
            ExternalIds = [new ExternalId { ProviderName = "musicbrainz", Value = "rg-1" }]
        };
}
