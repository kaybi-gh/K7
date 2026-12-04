using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Domain.Entities.Medias;
using K7.Shared.Dtos.Diagnostics;

namespace K7.Server.Application.Common.Mappings;

public static class MusicIdentificationReviewMappings
{
    extension(MusicAlbum domain)
    {
        /// <summary>
        /// Review payload of the album, or null when its identification does not wait for a review.
        /// </summary>
        public MusicIdentificationReviewDto? ToMusicIdentificationReviewDto()
        {
            if (domain.IdentificationReviewReason is not { } reason)
                return null;

            return new MusicIdentificationReviewDto
            {
                Reason = reason,
                Confidence = domain.IdentificationConfidence,
                Score = domain.IdentificationScore,
                Source = domain.IdentificationSource,
                Candidates = MusicAlbumCandidateSummarySerializer
                    .Deserialize(domain.IdentificationCandidates)
                    .Select(candidate => candidate.ToMusicIdentificationCandidateDto())
                    .ToList()
            };
        }
    }

    extension(MusicAlbumCandidateSummary domain)
    {
        public MusicIdentificationCandidateDto ToMusicIdentificationCandidateDto() => new()
        {
            ExternalId = domain.ExternalId,
            ReleaseId = domain.ReleaseId,
            Title = domain.Title,
            ArtistName = domain.ArtistName,
            Year = domain.Year,
            TrackCount = domain.TrackCount,
            Score = domain.Score,
            Source = domain.Source
        };
    }
}
