using K7.Server.Domain.Entities.Metadatas;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Helpers;

namespace K7.Server.Domain.Entities.Medias;

public class Movie() : BaseMedia(MediaType.Movie)
{
    public string? Tagline { get; set; }
    public string? Overview { get; set; }
    public string? OriginalLanguage { get; set; }
    public long? Budget { get; set; }
    public long? Revenue { get; set; }

    public void ApplyMetadata(ExternalMovieMetadata metadata)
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
        if (!IsFieldLocked(nameof(Tagline)))
            Tagline = metadata.Tagline ?? Tagline;
        if (!IsFieldLocked(nameof(OriginalLanguage)))
            OriginalLanguage = metadata.OriginalLanguage ?? OriginalLanguage;
        if (!IsFieldLocked(nameof(Budget)))
            Budget = metadata.Budget ?? Budget;
        if (!IsFieldLocked(nameof(Revenue)))
            Revenue = metadata.Revenue ?? Revenue;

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
}
