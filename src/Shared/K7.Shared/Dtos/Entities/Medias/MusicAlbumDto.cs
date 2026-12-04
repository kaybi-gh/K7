using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Entities.Medias;

public sealed record MusicAlbumDto : MediaDto
{
    public string? Overview { get; init; }
    public Guid? ArtistId { get; init; }
    public string? ArtistName { get; init; }
    public IReadOnlyList<LiteMusicTrackDto>? Tracks { get; init; }

    /// <summary>How the provider identity was obtained. Null on albums created before it was recorded.</summary>
    public MusicIdentificationSource? IdentificationSource { get; init; }

    /// <summary>Trust in the identity. Null reads as high (albums created before it was recorded).</summary>
    public MusicIdentificationConfidence? IdentificationConfidence { get; init; }

    /// <summary>Set while the identification waits for an administrator.</summary>
    public MusicIdentificationReviewReason? IdentificationReviewReason { get; init; }
}
