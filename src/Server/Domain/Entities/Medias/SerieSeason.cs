using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Helpers;

namespace K7.Server.Domain.Entities.Medias;

public class SerieSeason() : BaseMedia(MediaType.SerieSeason)
{
    public Guid SerieId { get; set; }
    public Serie Serie { get; set; } = null!;
    public IList<SerieEpisode> Episodes { get; set; } = [];

    public int SeasonNumber { get; set; }
    public string? Overview { get; set; }



    public void ApplyMetadata(ExternalSeasonMetadata metadata)
    {
        if (!IsFieldLocked(nameof(Title)))
            Title = metadata.Title ?? Title;
        if (!IsFieldLocked(nameof(SortTitle)))
            SortTitle = metadata.SortTitle ?? SortTitle;
        if (!IsFieldLocked(nameof(Overview)))
            Overview = metadata.Overview ?? Overview;
        if (!IsFieldLocked(nameof(ReleaseDate)))
            ReleaseDate = metadata.AirDate ?? ReleaseDate;

        if (!IsFieldLocked(nameof(ExternalIds)))
            MediaExternalIdRules.Replace(ExternalIds, metadata.ExternalIds);

        if (metadata.Pictures?.Count > 0)
            ApplyMetadataPictures(metadata.Pictures);
    }
}
