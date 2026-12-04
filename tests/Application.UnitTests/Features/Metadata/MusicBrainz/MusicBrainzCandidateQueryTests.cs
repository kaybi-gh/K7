using K7.Server.Domain.Models;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

namespace K7.Server.Application.UnitTests.Features.Metadata.MusicBrainz;

[TestFixture]
public class MusicBrainzCandidateQueryTests
{
    [Test]
    public void BuildCandidateQuery_ShouldUsePhrases_WhenQueryIsExact()
    {
        var query = new MusicAlbumSearchQuery { Album = "Fire Within", Artist = "Birdy", Exact = true };

        MusicBrainzMetadataProvider.BuildCandidateQuery(query)
            .Should().Be("release:\"Fire Within\" AND artist:\"Birdy\"");
    }

    [Test]
    public void BuildCandidateQuery_ShouldUseLooseTerms_WhenQueryIsRelaxed()
    {
        var query = new MusicAlbumSearchQuery { Album = "Fire  Within", Artist = "Birdy", Exact = false };

        MusicBrainzMetadataProvider.BuildCandidateQuery(query)
            .Should().Be("release:(Fire Within) AND artist:(Birdy)");
    }

    [Test]
    public void BuildCandidateQuery_ShouldPreferArtistId_WhenKnown()
    {
        var query = new MusicAlbumSearchQuery
        {
            Album = "Fire Within",
            Artist = "Birdy",
            ArtistExternalId = "artist-1",
            Exact = true
        };

        MusicBrainzMetadataProvider.BuildCandidateQuery(query)
            .Should().Be("release:\"Fire Within\" AND arid:artist-1");
    }

    [Test]
    public void BuildCandidateQuery_ShouldSearchAlbumAlone_WhenArtistIsUnknown()
    {
        var query = new MusicAlbumSearchQuery { Album = "Fire Within", Exact = false };

        MusicBrainzMetadataProvider.BuildCandidateQuery(query).Should().Be("release:(Fire Within)");
    }

    [Test]
    public void BuildCandidateQuery_ShouldBeEmpty_WhenAlbumIsMissing()
    {
        var query = new MusicAlbumSearchQuery { Artist = "Birdy", Exact = true };

        MusicBrainzMetadataProvider.BuildCandidateQuery(query).Should().BeEmpty();
    }

    [Test]
    public void BuildCandidateQuery_ShouldEscapeLuceneSyntax_WhenNamesCarrySpecialCharacters()
    {
        var query = new MusicAlbumSearchQuery { Album = "Who (Live)", Exact = false };

        MusicBrainzMetadataProvider.BuildCandidateQuery(query).Should().Be(@"release:(Who \(Live\))");
    }
}
