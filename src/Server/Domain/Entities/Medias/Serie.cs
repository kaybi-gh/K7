using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Helpers;

namespace K7.Server.Domain.Entities.Medias;

public class Serie() : BaseMedia(MediaType.Serie)
{
    public IList<SerieSeason> Seasons { get; set; } = [];

    public string? Overview { get; set; }
    public string? OriginalLanguage { get; set; }
    public string? Status { get; set; }

    /// <summary>
    /// Effective episode numbering / primary metadata provider for this serie (tmdb or tvdb).
    /// Set by Auto hit-rate selection or forced library provider; used on refresh.
    /// </summary>
    public string? NumberingProviderName { get; set; }

    /// <summary>The movies of the series, as its specials at TheTVDB link them to TMDb.</summary>
    public IList<SerieLinkedMovie> LinkedMovies { get; set; } = [];

    public void ApplyMetadata(ExternalSerieMetadata metadata)
    {
        if (!IsFieldLocked(nameof(Title)))
            Title = metadata.Title ?? Title;
        if (!IsFieldLocked(nameof(SortTitle)))
            SortTitle = metadata.SortTitle ?? SortTitle;
        if (!IsFieldLocked(nameof(OriginalTitle)))
            OriginalTitle = metadata.OriginalTitle ?? OriginalTitle;
        if (!IsFieldLocked(nameof(ReleaseDate)))
            ReleaseDate = metadata.ReleaseDate ?? ReleaseDate;
        if (!IsFieldLocked(nameof(Overview)))
            Overview = metadata.Overview ?? Overview;
        if (!IsFieldLocked(nameof(OriginalLanguage)))
            OriginalLanguage = metadata.OriginalLanguage ?? OriginalLanguage;
        if (!IsFieldLocked(nameof(Status)))
            Status = metadata.Status ?? Status;

        if (!IsFieldLocked(nameof(Trailers)) && metadata.Trailers?.Count > 0)
        {
            Trailers.Clear();
            foreach (var trailer in metadata.Trailers) Trailers.Add(trailer);
        }

        if (!IsFieldLocked(nameof(PersonRoles)) && metadata.PersonRoles?.Count > 0)
        {
            PersonRoles.Clear();
            foreach (var role in metadata.PersonRoles) PersonRoles.Add(role);
        }

        if (!IsFieldLocked(nameof(ExternalIds)))
            MediaExternalIdRules.Replace(ExternalIds, metadata.ExternalIds);

        if (metadata.Pictures?.Count > 0)
            ApplyMetadataPictures(metadata.Pictures);
    }

    /// <summary>
    /// Takes the backdrop of a second provider, and nothing else of its pictures. A lock is kept, and
    /// so is the backdrop in place when the new one is known to be under Full HD.
    /// </summary>
    public void ApplySupplementalBackdrop(IEnumerable<MetadataPicture>? pictures)
    {
        var backdrop = pictures?.FirstOrDefault(picture => picture.Type == MetadataPictureType.Backdrop);
        if (backdrop is null)
            return;

        if (backdrop.OriginalWidth is < 1920 && Pictures.Any(picture => picture.Type == MetadataPictureType.Backdrop))
            return;

        ApplyMetadataPictures([backdrop]);
    }
}
