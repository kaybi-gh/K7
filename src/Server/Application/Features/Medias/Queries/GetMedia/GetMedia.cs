using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.QueryExtensions;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Helpers;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Entities.Users;

namespace K7.Server.Application.Features.Medias.Queries.GetMedia;

public record GetMediaResult(
    BaseMedia Media,
    int TotalPlayCount,
    Guid? LibraryId,
    IReadOnlyDictionary<Guid, ItemPlaybackBookmark> ItemBookmarks);

public record GetMediaQuery(Guid Id) : IRequest<GetMediaResult>;

public class GetMediaQueryHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IMediaAccessGuard accessGuard,
    IPlaybackBookmarkService bookmarkService)
    : IRequestHandler<GetMediaQuery, GetMediaResult>
{
    public async Task<GetMediaResult> Handle(GetMediaQuery request, CancellationToken cancellationToken)
    {
        await accessGuard.EnsureAccessAsync(request.Id, cancellationToken);

        Guid? userId = currentUser.Id;
        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);

        var query = context.Medias
            .AsNoTracking()
            .IncludeMetadataTagsForMapping()
            .Include(x => x.ExternalIds)
            .Include(x => x.Pictures)
                .ThenInclude(p => p.Variants)
            .Include(x => x.Ratings)
            .Include(x => x.PersonRoles)
                .ThenInclude(x => x.PortraitPicture)
            .Include(x => x.PersonRoles)
                .ThenInclude(x => x.Person)
                    .ThenInclude(x => x.PortraitPicture)
            .Include(x => x.IndexedFiles)
                .ThenInclude(x => x.FileMetadata)
                    .ThenInclude(x => (x as AudioFileMetadata)!.AudioTrack)
            .Include(x => x.IndexedFiles)
                .ThenInclude(x => x.FileMetadata)
                    .ThenInclude(x => (x as VideoFileMetadata)!.AudioTracks)
            .Include(x => x.IndexedFiles)
                .ThenInclude(x => x.FileMetadata)
                    .ThenInclude(x => (x as VideoFileMetadata)!.SubtitleTracks)
            .Include(x => x.IndexedFiles)
                .ThenInclude(x => x.FileMetadata)
                    .ThenInclude(x => (x as VideoFileMetadata)!.VideoTracks)
            .Include(x => x.IndexedFiles)
                .ThenInclude(x => x.FileMetadata)
                    .ThenInclude(x => (x as VideoFileMetadata)!.Thumbnails)
            .Include(x => x.RemoteIndexedFiles)
                .ThenInclude(f => f.PeerServer)
            .Include(x => (x as MusicAlbum)!.Tracks)
                .ThenInclude(t => t.Pictures)
                    .ThenInclude(p => p.Variants)
            .Include(x => (x as MusicAlbum)!.Tracks)
                .ThenInclude(t => t.IndexedFiles)
                    .ThenInclude(f => f.FileMetadata)
            .Include(x => (x as MusicAlbum)!.Tracks)
                .ThenInclude(t => t.RemoteIndexedFiles)
                    .ThenInclude(f => f.PeerServer)
            .Include(x => (x as MusicAlbum)!.Tracks)
                .ThenInclude(t => t.AudioAnalysis)
            .Include(x => (x as MusicAlbum)!.Tracks)
                .ThenInclude(t => t.ArtistCredits)
                    .ThenInclude(c => c.MusicArtist)
            .Include(x => (x as MusicAlbum)!.Tracks)
                .ThenInclude(t => t.Ratings)
            .Include(x => (x as MusicAlbum)!.Artist)
            .Include(x => (x as MusicTrack)!.AudioAnalysis)
            .Include(x => (x as MusicTrack)!.Artist)
            // MusicTrack: its cover, album title and fallback artist come from the album
            .Include(x => (x as MusicTrack)!.Album)
                .ThenInclude(a => a.Pictures)
                    .ThenInclude(p => p.Variants)
            .Include(x => (x as MusicTrack)!.Album)
                .ThenInclude(a => a.Artist)
            // Serie: include seasons with their pictures and episode counts
            .Include(x => (x as Serie)!.Seasons)
                .ThenInclude(s => s.Pictures)
                    .ThenInclude(p => p.Variants)
            .Include(x => (x as Serie)!.Seasons)
                .ThenInclude(s => s.Episodes)
                    .ThenInclude(e => e.IndexedFiles)
            .Include(x => (x as Serie)!.Seasons)
                .ThenInclude(s => s.Episodes)
                    .ThenInclude(e => e.RemoteIndexedFiles)
                        .ThenInclude(f => f.PeerServer)
            // SerieSeason: include episodes with their pictures, indexed files, and user states
            .Include(x => (x as SerieSeason)!.Episodes)
                .ThenInclude(e => e.Pictures)
                    .ThenInclude(p => p.Variants)
            .Include(x => (x as SerieSeason)!.Episodes)
                .ThenInclude(e => e.IndexedFiles)
                    .ThenInclude(f => f.FileMetadata)
            .Include(x => (x as SerieSeason)!.Episodes)
                .ThenInclude(e => e.RemoteIndexedFiles)
                    .ThenInclude(f => f.PeerServer)
            .Include(x => (x as SerieSeason)!.Episodes)
                .ThenInclude(e => e.Ratings)
            .Include(x => (x as SerieSeason)!.Serie)
            // SerieEpisode: include serie and season for context
            .Include(x => (x as SerieEpisode)!.Serie)
            .Include(x => (x as SerieEpisode)!.Season)
            // MusicArtist: include albums with tracks
            .Include(x => (x as MusicArtist)!.Albums)
                .ThenInclude(a => a.Tracks)
                    .ThenInclude(t => t.Pictures)
                        .ThenInclude(p => p.Variants)
            .Include(x => (x as MusicArtist)!.Albums)
                .ThenInclude(a => a.Tracks)
                    .ThenInclude(t => t.IndexedFiles)
            .Include(x => (x as MusicArtist)!.Albums)
                .ThenInclude(a => a.Tracks)
                    .ThenInclude(t => t.ArtistCredits)
                        .ThenInclude(c => c.MusicArtist)
            .Include(x => (x as MusicArtist)!.Albums)
                .ThenInclude(a => a.Pictures)
                    .ThenInclude(p => p.Variants)
            .Include(x => (x as MusicArtist)!.Albums)
                .ThenInclude(a => a.Ratings)
            .AsQueryable();

        if (userId.HasValue)
        {
            query = query
                .Include(x => x.UserMediaStates.Where(s => s.UserId == userId.Value))
                .Include(x => (x as Serie)!.Seasons)
                    .ThenInclude(s => s.Episodes)
                        .ThenInclude(e => e.UserMediaStates.Where(s => s.UserId == userId.Value))
                .Include(x => (x as SerieSeason)!.Episodes)
                    .ThenInclude(e => e.UserMediaStates.Where(s => s.UserId == userId.Value));
        }

        var entity = await query
            .AsSplitQuery()
            .Where(x => x.Id == request.Id)
            .SingleOrDefaultAsync(cancellationToken);

        Guard.Against.NotFound(request.Id, entity);

        // Never send other users' ratings: the DTO carries the whole ratings list.
        MediaRatingScope.ScopeToUser(entity, userId);

        if (userId is { } exclusionUserId)
            await MediaGraphExclusionFilter.ApplyAsync(context, entity, exclusionUserId, cancellationToken);

        if (entity is MusicArtist artist)
            await PruneUnplayableAlbumsAsync(artist, userId, cancellationToken);

        if (sharedProfileId is { } profileId && userId is { } actingUserId)
        {
            await SharedProfileUserStateOverlay.ApplyAsync(
                context,
                entity,
                profileId,
                actingUserId,
                cancellationToken);
        }

        var totalPlayCount = await context.UserMediaStates
            .Where(s => s.MediaId == request.Id && s.PlayCount > 0)
            .SumAsync(s => s.PlayCount, cancellationToken);

        var libraryId = await MediaLibraryLinkageHelper.FindLibraryIdAsync(context, entity, cancellationToken);

        var mediaIds = SharedProfileUserStateOverlay.CollectGraphMediaIds(entity);
        var bookmarkUserId = sharedProfileId is null ? userId : null;
        var itemBookmarks = userId.HasValue
            ? await bookmarkService.GetItemBookmarksAsync(
                bookmarkUserId,
                sharedProfileId,
                mediaIds,
                cancellationToken)
            : [];

        return new GetMediaResult(entity, totalPlayCount, libraryId, itemBookmarks);
    }

    private async Task PruneUnplayableAlbumsAsync(
        MusicArtist artist,
        Guid? userId,
        CancellationToken cancellationToken)
    {
        if (artist.Albums.Count == 0)
            return;

        HashSet<Guid>? excludedLibraryIds = null;
        if (userId is Guid exclusionUserId)
        {
            excludedLibraryIds = await context.UserLibraryExclusions
                .AsNoTracking()
                .Where(e => e.UserId == exclusionUserId && (e.IsAdminExcluded || e.IsSelfExcluded))
                .Select(e => e.LibraryId)
                .ToHashSetAsync(cancellationToken);
        }

        var playableIds = await CatalogMediaAvailabilityHelper.GetPlayableAlbumIdsAsync(
            context,
            artist.Albums.Select(a => a.Id).ToList(),
            excludedLibraryIds,
            cancellationToken);

        artist.Albums = artist.Albums.Where(a => playableIds.Contains(a.Id)).ToList();
    }
}
