using K7.Server.Domain.Entities.Metadatas.External;

namespace K7.Server.Domain.Entities.Medias;

public class MusicAlbum() : BaseMedia(MediaType.MusicAlbum)
{
    public string? Overview { get; set; }

    public Guid? ArtistId { get; set; }
    public MusicArtist? Artist { get; set; }

    public IList<MusicTrack> Tracks { get; set; } = [];
    public IList<MusicArtistCredit> ArtistCredits { get; set; } = [];

    /// <summary>Cascade step that produced the provider identity. Null on albums created before it existed.</summary>
    public MusicIdentificationSource? IdentificationSource { get; set; }

    /// <summary>Trust in the retained candidate. Null is treated as <see cref="MusicIdentificationConfidence.High"/> (legacy).</summary>
    public MusicIdentificationConfidence? IdentificationConfidence { get; set; }

    /// <summary>Candidate score in [0, 1] when the identity came from a scored search.</summary>
    public double? IdentificationScore { get; set; }

    /// <summary>Set while the identification waits for an administrator. Null once settled.</summary>
    public MusicIdentificationReviewReason? IdentificationReviewReason { get; set; }

    /// <summary>JSON list of the best candidates seen, shown in the review queue.</summary>
    public string? IdentificationCandidates { get; set; }

    /// <summary>
    /// True when an administrator settled the identity (picked a candidate or kept the local
    /// description). Automatic passes, library rematch included, must not replace it.
    /// </summary>
    public bool HasSettledIdentification =>
        IdentificationSource is MusicIdentificationSource.Manual or MusicIdentificationSource.Local;

    /// <summary>
    /// True when the metadata refresh may only enrich (ids, cover, genres) and must leave
    /// title, artist and tracklist as the local files describe them.
    /// </summary>
    public bool AllowsOnlyLightEnrichment =>
        IdentificationConfidence is MusicIdentificationConfidence.Medium;

    /// <summary>
    /// Light variant of <see cref="ApplyMetadata"/> for an unconfirmed match: provider ids and
    /// cover only. Title, dates and overview stay local.
    /// </summary>
    public void ApplyLightMetadata(ExternalMusicAlbumMetadata metadata)
    {
        ApplyExternalIds(metadata);
        ApplyPictures(metadata);
    }

    public void ApplyMetadata(ExternalMusicAlbumMetadata metadata)
    {
        if (!IsFieldLocked(nameof(Title)))
            Title = metadata.Title ?? Title;
        if (!IsFieldLocked(nameof(OriginalTitle)))
            OriginalTitle = metadata.OriginalTitle ?? OriginalTitle;
        if (!IsFieldLocked(nameof(SortTitle)))
            SortTitle = metadata.SortTitle ?? SortTitle;
        if (!IsFieldLocked(nameof(ReleaseDate)))
            ReleaseDate = metadata.ReleaseDate ?? ReleaseDate;
        if (!IsFieldLocked(nameof(Overview)))
            Overview = metadata.Overview ?? Overview;

        ApplyExternalIds(metadata);
        ApplyPictures(metadata);
    }

    private void ApplyExternalIds(ExternalMusicAlbumMetadata metadata)
    {
        if (!IsFieldLocked(nameof(ExternalIds)) && metadata.ExternalIds is { Count: > 0 })
        {
            foreach (var externalId in metadata.ExternalIds)
            {
                if (!ExternalIds.Any(e => e.ProviderName == externalId.ProviderName && e.Value == externalId.Value))
                {
                    ExternalIds.Add(externalId);
                }
            }
        }
    }

    private void ApplyPictures(ExternalMusicAlbumMetadata metadata)
    {
        if (metadata.Pictures is { Count: > 0 })
        {
            foreach (var pic in metadata.Pictures)
            {
                if (IsPictureTypeLocked(pic.Type))
                    continue;

                var hasLocalCover = Pictures.Any(p =>
                    p.Type == MetadataPictureType.Cover
                    && !string.IsNullOrWhiteSpace(p.LocalPath)
                    && File.Exists(p.LocalPath));
                if (hasLocalCover && pic.Type == MetadataPictureType.Cover)
                    continue;

                if (pic.OriginalRemoteUri is not null
                    && !Pictures.Any(p => p.OriginalRemoteUri == pic.OriginalRemoteUri))
                {
                    RemovePicturesOfType(pic.Type);
                    Pictures.Add(pic);
                }
            }
        }
    }
}
