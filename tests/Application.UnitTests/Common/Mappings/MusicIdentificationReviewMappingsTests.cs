using AwesomeAssertions;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Common.Mappings;

public class MusicIdentificationReviewMappingsTests
{
    [Test]
    public void ToMusicIdentificationReviewDto_ShouldReturnNull_WhenAlbumDoesNotWaitForReview()
    {
        var album = new MusicAlbum
        {
            Id = Guid.NewGuid(),
            Title = "Settled",
            IdentificationSource = MusicIdentificationSource.EmbeddedId,
            IdentificationConfidence = MusicIdentificationConfidence.High,
            IdentificationScore = 1
        };

        album.ToMusicIdentificationReviewDto().Should().BeNull();
    }

    [Test]
    public void ToMusicIdentificationReviewDto_ShouldMapStampAndCandidates_WhenAlbumWaitsForReview()
    {
        var album = new MusicAlbum
        {
            Id = Guid.NewGuid(),
            Title = "Discovery",
            IdentificationSource = MusicIdentificationSource.RelaxedSearch,
            IdentificationConfidence = MusicIdentificationConfidence.Medium,
            IdentificationScore = 0.81,
            IdentificationReviewReason = MusicIdentificationReviewReason.UnconfirmedMatch,
            IdentificationCandidates = MusicAlbumCandidateSummarySerializer.Serialize(
            [
                new MusicAlbumCandidateSummary
                {
                    ExternalId = "rg-1",
                    ReleaseId = "rel-1",
                    Title = "Discovery",
                    ArtistName = "Daft Punk",
                    Year = 2001,
                    TrackCount = 14,
                    Score = 0.81,
                    Source = MusicIdentificationSource.RelaxedSearch
                },
                new MusicAlbumCandidateSummary
                {
                    ExternalId = "rg-2",
                    Score = 0.4,
                    Source = MusicIdentificationSource.TracklistSearch
                }
            ])
        };

        var dto = album.ToMusicIdentificationReviewDto();

        dto.Should().NotBeNull();
        dto!.Reason.Should().Be(MusicIdentificationReviewReason.UnconfirmedMatch);
        dto.Confidence.Should().Be(MusicIdentificationConfidence.Medium);
        dto.Score.Should().Be(0.81);
        dto.Source.Should().Be(MusicIdentificationSource.RelaxedSearch);
        dto.Candidates.Should().HaveCount(2);

        var first = dto.Candidates[0];
        first.ExternalId.Should().Be("rg-1");
        first.ReleaseId.Should().Be("rel-1");
        first.Title.Should().Be("Discovery");
        first.ArtistName.Should().Be("Daft Punk");
        first.Year.Should().Be(2001);
        first.TrackCount.Should().Be(14);
        first.Score.Should().Be(0.81);
        first.Source.Should().Be(MusicIdentificationSource.RelaxedSearch);

        var second = dto.Candidates[1];
        second.ExternalId.Should().Be("rg-2");
        second.ReleaseId.Should().BeNull();
        second.Title.Should().BeNull();
        second.ArtistName.Should().BeNull();
        second.Year.Should().BeNull();
        second.TrackCount.Should().BeNull();
        second.Source.Should().Be(MusicIdentificationSource.TracklistSearch);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("not json")]
    public void ToMusicIdentificationReviewDto_ShouldReturnNoCandidates_WhenStoredCandidatesAreMissingOrInvalid(
        string? storedCandidates)
    {
        var album = new MusicAlbum
        {
            Id = Guid.NewGuid(),
            Title = "Unknown",
            IdentificationReviewReason = MusicIdentificationReviewReason.NoMatch,
            IdentificationCandidates = storedCandidates
        };

        var dto = album.ToMusicIdentificationReviewDto();

        dto.Should().NotBeNull();
        dto!.Reason.Should().Be(MusicIdentificationReviewReason.NoMatch);
        dto.Confidence.Should().BeNull();
        dto.Score.Should().BeNull();
        dto.Source.Should().BeNull();
        dto.Candidates.Should().BeEmpty();
    }
}
