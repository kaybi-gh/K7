using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Helpers;

namespace K7.Server.Domain.Entities.Medias;

public class SerieEpisode() : BaseMedia(MediaType.SerieEpisode)
{
    public Guid SerieId { get; set; }
    public Serie Serie { get; set; } = null!;
    public Guid SeasonId { get; set; }
    public SerieSeason Season { get; set; } = null!;

    public int EpisodeNumber { get; set; }
    public string? Overview { get; set; }
    public int? AbsoluteNumber { get; set; }
    public DateOnly? AirDate { get; set; }
    public int? Runtime { get; set; }

    /// <summary>
    /// Version of the intro/outro detection that last analysed this episode to the end, whether
    /// or not it found segments. Null until then. An episode analysed by the current version and
    /// still without an intro or outro has none to find, and is no longer reported as missing.
    /// </summary>
    public int? SegmentDetectionVersion { get; set; }

    /// <summary>
    /// The provider this episode reads its metadata from, when it is not the episode of the same
    /// number at the provider that numbers the series: chosen by hand, or found for a special
    /// whose length matches another provider only. Null reads the episode of its own number.
    /// </summary>
    public string? MetadataProviderName { get; private set; }

    /// <summary>The season of the episode at <see cref="MetadataProviderName"/>.</summary>
    public int? MetadataSeasonNumber { get; private set; }

    /// <summary>The number of the episode at <see cref="MetadataProviderName"/>.</summary>
    public int? MetadataEpisodeNumber { get; private set; }

    public bool HasMetadataSource => MetadataProviderName is not null
        && MetadataSeasonNumber is not null
        && MetadataEpisodeNumber is not null;

    /// <summary>Reads the metadata of this episode from that episode of that provider from now on.</summary>
    public void UseMetadataSource(string providerName, int seasonNumber, int episodeNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerName);
        ArgumentOutOfRangeException.ThrowIfNegative(seasonNumber);
        ArgumentOutOfRangeException.ThrowIfNegative(episodeNumber);

        MetadataProviderName = providerName.Trim().ToLowerInvariant();
        MetadataSeasonNumber = seasonNumber;
        MetadataEpisodeNumber = episodeNumber;
    }

    /// <summary>Goes back to the episode of the same number at the provider that numbers the series.</summary>
    public void ClearMetadataSource()
    {
        MetadataProviderName = null;
        MetadataSeasonNumber = null;
        MetadataEpisodeNumber = null;
    }

    public void ApplyMetadata(ExternalEpisodeMetadata metadata)
    {
        if (!IsFieldLocked(nameof(Title)))
            Title = metadata.Title ?? Title;
        if (!IsFieldLocked(nameof(SortTitle)))
            SortTitle = metadata.SortTitle ?? SortTitle;
        if (!IsFieldLocked(nameof(Overview)))
            Overview = metadata.Overview ?? Overview;
        if (!IsFieldLocked(nameof(AirDate)))
            AirDate = metadata.AirDate ?? AirDate;
        if (!IsFieldLocked(nameof(Runtime)))
            Runtime = metadata.Runtime ?? Runtime;

        if (!IsFieldLocked(nameof(ExternalIds)))
            MediaExternalIdRules.Replace(ExternalIds, metadata.ExternalIds);
    }
}
