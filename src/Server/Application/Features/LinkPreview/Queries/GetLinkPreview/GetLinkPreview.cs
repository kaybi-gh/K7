using K7.Server.Application.Features.Retrospectives.Services;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.MediaShares.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.LinkPreview.Queries.GetLinkPreview;

/// <summary>
/// What a pasted link shows of a media. The administrator chooses which parts are shown
/// (<c>LinkPreviewShows*</c> in the feature flags), for media pages and share links alike.
/// </summary>
/// <param name="Title">Empty when the title is withheld: <paramref name="GenericType"/> then says what to name instead.</param>
/// <param name="Description">Null for the description of the server.</param>
/// <param name="PictureId">Null for the card of the server.</param>
/// <param name="GenericType">Set when only the type of the media may be named.</param>
/// <param name="Retrospective">Set for a public retrospective link: the host words its title.</param>
public sealed record LinkPreview(
    string Title,
    string? Description,
    Guid? PictureId,
    MediaType? GenericType = null,
    RetrospectiveLinkPreview? Retrospective = null);

/// <summary>Whose retrospective a public link shows, and over which period.</summary>
public sealed record RetrospectiveLinkPreview(string? OwnerDisplayName, int? Year, DateOnly From, DateOnly To);

public record GetLinkPreviewQuery(string Path) : IRequest<LinkPreview?>;

public class GetLinkPreviewQueryHandler(
    IApplicationDbContext context,
    IMediaShareManager shareManager,
    IServerSettingsService serverSettings,
    IRetrospectivePolicy retrospectivePolicy,
    TimeProvider timeProvider)
    : IRequestHandler<GetLinkPreviewQuery, LinkPreview?>
{
    private const int DescriptionMaxLength = 300;

    private static readonly MetadataPictureType[] PosterFirst =
        [MetadataPictureType.Poster, MetadataPictureType.Cover, MetadataPictureType.Still];
    private static readonly MetadataPictureType[] CoverFirst =
        [MetadataPictureType.Cover, MetadataPictureType.Poster];
    private static readonly MetadataPictureType[] StillFirst =
        [MetadataPictureType.Still, MetadataPictureType.Poster, MetadataPictureType.Cover];

    public async Task<LinkPreview?> Handle(GetLinkPreviewQuery request, CancellationToken cancellationToken)
    {
        if (!LinkPreviewRoute.TryParse(request.Path, out var target))
            return null;

        var flags = await serverSettings.GetFeatureFlagsAsync(cancellationToken);
        if (target.Kind is LinkPreviewKind.Share or LinkPreviewKind.Retrospective && !flags.ShareLinkPreviewsEnabled)
            return null;

        // Every builder below names the type of its media in GenericType: it is kept only
        // when the title is withheld.
        var preview = target.Kind switch
        {
            LinkPreviewKind.Season => await GetSeasonAsync(target, cancellationToken),
            LinkPreviewKind.Episode => await GetEpisodeAsync(target, cancellationToken),
            LinkPreviewKind.Share => await GetShareAsync(target.Id, cancellationToken),
            LinkPreviewKind.Retrospective => await GetRetrospectiveAsync(target.Id, cancellationToken),
            _ => await GetMediaAsync(target, cancellationToken)
        };
        if (preview is null)
            return null;

        return new LinkPreview(
            flags.LinkPreviewShowsTitle ? preview.Title : string.Empty,
            flags.LinkPreviewShowsDescription ? preview.Description : null,
            flags.LinkPreviewShowsArtwork ? preview.PictureId : null,
            flags.LinkPreviewShowsTitle ? null : preview.GenericType,
            flags.LinkPreviewShowsTitle ? preview.Retrospective : null);
    }

    /// <summary>
    /// A public retrospective link previews as "the retrospective of this person for this
    /// year": no figure, no title, no artwork. The path only carries the link id, never the
    /// token. A link that no longer opens has no preview.
    /// </summary>
    private async Task<LinkPreview?> GetRetrospectiveAsync(Guid linkId, CancellationToken cancellationToken)
    {
        if (!await retrospectivePolicy.ArePublicLinksEnabledAsync(cancellationToken))
            return null;

        var link = await context.RetrospectiveLinks
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == linkId, cancellationToken);

        if (link is null
            || link.GetStatus(timeProvider.GetUtcNow()) != RetrospectiveLinkStatus.Active
            || !await retrospectivePolicy.HasRetrospectiveAsync(link.UserId, cancellationToken))
            return null;

        var ownerName = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == link.UserId)
            .Select(u => u.DisplayName)
            .FirstOrDefaultAsync(cancellationToken);

        var period = new RetrospectivePeriod(link.PeriodFrom, link.PeriodTo, TimeZoneInfo.Utc);
        return new LinkPreview(
            string.Empty,
            null,
            null,
            Retrospective: new RetrospectiveLinkPreview(ownerName, period.Year, link.PeriodFrom, link.PeriodTo));
    }

    private async Task<LinkPreview?> GetMediaAsync(LinkPreviewTarget target, CancellationToken cancellationToken)
    {
        var expected = target.Kind switch
        {
            LinkPreviewKind.Movie => MediaType.Movie,
            LinkPreviewKind.Serie => MediaType.Serie,
            LinkPreviewKind.Album => MediaType.MusicAlbum,
            LinkPreviewKind.Artist => MediaType.MusicArtist,
            _ => (MediaType?)null
        };
        if (expected is not { } expectedType)
            return null;

        var media = await context.Medias
            .AsNoTracking()
            .Include(m => m.Pictures)
            .FirstOrDefaultAsync(m => m.Id == target.Id && m.Type == expectedType, cancellationToken);

        if (media is null || string.IsNullOrWhiteSpace(media.Title))
            return null;

        return new LinkPreview(
            media.Title,
            Truncate(OverviewOf(media)),
            PictureId(media.Pictures, target.Kind),
            expectedType);
    }

    private async Task<LinkPreview?> GetSeasonAsync(LinkPreviewTarget target, CancellationToken cancellationToken)
    {
        if (target.SeasonNumber is not { } seasonNumber)
            return null;

        var season = await SeasonQuery()
            .FirstOrDefaultAsync(
                s => s.SerieId == target.Id && s.SeasonNumber == seasonNumber,
                cancellationToken);

        return BuildSeasonPreview(season);
    }

    private async Task<LinkPreview?> GetEpisodeAsync(LinkPreviewTarget target, CancellationToken cancellationToken)
    {
        if (target.SeasonNumber is not { } seasonNumber || target.EpisodeNumber is not { } episodeNumber)
            return null;

        var episode = await EpisodeQuery()
            .FirstOrDefaultAsync(
                e => e.SerieId == target.Id
                    && e.Season.SeasonNumber == seasonNumber
                    && e.EpisodeNumber == episodeNumber,
                cancellationToken);

        return BuildEpisodePreview(episode);
    }

    /// <summary>
    /// A public share previews its root media. The path only carries the share id, never the
    /// link token, so this gives away nothing more than the title and artwork of what the
    /// link opens. A share that no longer opens, or that asks for a password, has no preview.
    /// </summary>
    private async Task<LinkPreview?> GetShareAsync(Guid shareId, CancellationToken cancellationToken)
    {
        var share = await context.MediaShares
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == shareId, cancellationToken);

        if (share is null || share.HasPassword || !await shareManager.IsEnabledAsync(cancellationToken))
            return null;

        var canShare =await shareManager.CanUserShareAsync(share.CreatedByUserId, cancellationToken);
        if (MediaShareManager.ResolveStatus(share, canShare, DateTimeOffset.UtcNow) != MediaShareStatus.Active)
            return null;

        var rootId = share.RootMediaId;
        var rootType = await context.Medias
            .AsNoTracking()
            .Where(m => m.Id == rootId)
            .Select(m => (MediaType?)m.Type)
            .FirstOrDefaultAsync(cancellationToken);

        return rootType switch
        {
            MediaType.Movie => await GetMediaAsync(new(LinkPreviewKind.Movie, rootId), cancellationToken),
            MediaType.Serie => await GetMediaAsync(new(LinkPreviewKind.Serie, rootId), cancellationToken),
            MediaType.MusicAlbum => await GetMediaAsync(new(LinkPreviewKind.Album, rootId), cancellationToken),
            MediaType.MusicArtist => await GetMediaAsync(new(LinkPreviewKind.Artist, rootId), cancellationToken),
            MediaType.SerieSeason => BuildSeasonPreview(
                await SeasonQuery().FirstOrDefaultAsync(s => s.Id == rootId, cancellationToken)),
            MediaType.SerieEpisode => BuildEpisodePreview(
                await EpisodeQuery().FirstOrDefaultAsync(e => e.Id == rootId, cancellationToken)),
            MediaType.MusicTrack => await GetTrackAsync(rootId, cancellationToken),
            _ => null
        };
    }

    private async Task<LinkPreview?> GetTrackAsync(Guid trackId, CancellationToken cancellationToken)
    {
        var track = await context.Medias
            .OfType<MusicTrack>()
            .AsNoTracking()
            .Include(t => t.Pictures)
            .Include(t => t.Artist)
            .Include(t => t.Album)
                .ThenInclude(a => a.Pictures)
            .Include(t => t.Album)
                .ThenInclude(a => a.Artist)
            .FirstOrDefaultAsync(t => t.Id == trackId, cancellationToken);

        if (track is null || string.IsNullOrWhiteSpace(track.Title))
            return null;

        // A track has no overview: say who plays it and where it comes from.
        var artist = track.Artist?.Title ?? track.Album?.Artist?.Title;
        var description = string.Join(
            " - ",
            new[] { artist, track.Album?.Title }.Where(part => !string.IsNullOrWhiteSpace(part)));

        // The cover belongs to the album.
        var pictureId = PictureId(track.Album?.Pictures, LinkPreviewKind.Album)
            ?? PictureId(track.Pictures, LinkPreviewKind.Album);

        return new LinkPreview(track.Title, Truncate(description), pictureId, MediaType.MusicTrack);
    }

    private IQueryable<SerieSeason> SeasonQuery() =>
        context.Medias
            .OfType<SerieSeason>()
            .AsNoTracking()
            .Include(s => s.Pictures)
            .Include(s => s.Serie)
                .ThenInclude(s => s.Pictures);

    private IQueryable<SerieEpisode> EpisodeQuery() =>
        context.Medias
            .OfType<SerieEpisode>()
            .AsNoTracking()
            .Include(e => e.Pictures)
            .Include(e => e.Season)
                .ThenInclude(s => s.Pictures)
            .Include(e => e.Serie)
                .ThenInclude(s => s.Pictures);

    private static LinkPreview? BuildSeasonPreview(SerieSeason? season)
    {
        if (season is null)
            return null;

        var seasonNumber = season.SeasonNumber;
        var serieTitle = season.Serie?.Title;
        var title = !string.IsNullOrWhiteSpace(season.Title)
            ? string.IsNullOrWhiteSpace(serieTitle) ? season.Title : $"{serieTitle}: {season.Title}"
            : string.IsNullOrWhiteSpace(serieTitle) ? $"S{seasonNumber}" : $"{serieTitle} S{seasonNumber}";

        var pictureId = PictureId(season.Pictures, LinkPreviewKind.Season)
            ?? PictureId(season.Serie?.Pictures, LinkPreviewKind.Serie);

        return new LinkPreview(
            title,
            Truncate(season.Overview ?? season.Serie?.Overview),
            pictureId,
            MediaType.SerieSeason);
    }

    private static LinkPreview? BuildEpisodePreview(SerieEpisode? episode)
    {
        if (episode is null)
            return null;

        var seasonNumber = episode.Season?.SeasonNumber ?? 0;
        var episodeNumber = episode.EpisodeNumber;
        var serieTitle = episode.Serie?.Title;
        var title = !string.IsNullOrWhiteSpace(episode.Title)
            ? string.IsNullOrWhiteSpace(serieTitle) ? episode.Title : $"{serieTitle} - {episode.Title}"
            : string.IsNullOrWhiteSpace(serieTitle)
                ? $"S{seasonNumber}E{episodeNumber}"
                : $"{serieTitle} S{seasonNumber}E{episodeNumber}";

        var pictureId = PictureId(episode.Pictures, LinkPreviewKind.Episode)
            ?? PictureId(episode.Season?.Pictures, LinkPreviewKind.Season)
            ?? PictureId(episode.Serie?.Pictures, LinkPreviewKind.Serie);

        return new LinkPreview(title, Truncate(episode.Overview), pictureId, MediaType.SerieEpisode);
    }

    private static string? OverviewOf(BaseMedia media) => media switch
    {
        Movie movie => movie.Overview,
        Serie serie => serie.Overview,
        MusicAlbum album => album.Overview,
        MusicArtist artist => artist.Biography,
        _ => null
    };

    private static Guid? PictureId(IEnumerable<MetadataPicture>? pictures, LinkPreviewKind kind)
    {
        if (pictures is null)
            return null;

        var preferred = kind switch
        {
            LinkPreviewKind.Album or LinkPreviewKind.Artist => CoverFirst,
            LinkPreviewKind.Episode => StillFirst,
            _ => PosterFirst
        };

        foreach (var type in preferred)
        {
            var match = pictures.FirstOrDefault(p => p.Type == type && p.LocalPath is not null);
            if (match is not null)
                return match.Id;
        }

        return pictures.FirstOrDefault(p => p.LocalPath is not null)?.Id;
    }

    private static string? Truncate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var trimmed = text.Trim();
        if (trimmed.Length <= DescriptionMaxLength)
            return trimmed;

        return trimmed[..DescriptionMaxLength].TrimEnd();
    }
}
