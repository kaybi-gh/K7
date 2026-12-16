using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.QueryExtensions;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MusicIntelligence.Services;

/// <summary>
/// Works out how many "newest" albums AudioMuse must read so that every album with file activity
/// since its last analysis is in the list. AudioMuse takes that many albums from the OpenSubsonic
/// "newest" list, either unfiltered or one music folder after the other.
/// </summary>
public static class MusicIntelligenceAnalysisScope
{
    public static async Task<int> CountRecentAlbumsAsync(
        IApplicationDbContext context,
        DateTimeOffset since,
        CancellationToken cancellationToken = default)
    {
        var albums = context.Medias.AsNoTracking().OfType<MusicAlbum>();

        // Unfiltered list: the albums changed since the last analysis are exactly its head.
        var changedAnywhere = await albums.WhereFileActivityAfter(since).CountAsync(cancellationToken);
        if (changedAnywhere == 0)
            return 0;

        var libraryIds = await context.Libraries
            .AsNoTracking()
            .Where(l => l.MediaType == LibraryMediaType.Music && l.PeerServerId == null)
            .OrderBy(l => l.Title)
            .Select(l => l.Id)
            .ToListAsync(cancellationToken);

        if (libraryIds.Count <= 1)
            return changedAnywhere;

        // Folder by folder, in the getMusicFolders order: AudioMuse joins the folders' lists and
        // keeps the first N, so N must reach the changed albums of the last folder that has some.
        var limit = 0;
        var albumsBefore = 0;
        foreach (var libraryId in libraryIds)
        {
            var inLibrary = albums.Where(a => context.MediaLibraryAvailabilities
                .Any(m => m.MediaId == a.Id && m.LibraryId == libraryId));

            var changed = await inLibrary.WhereFileActivityAfter(since).CountAsync(cancellationToken);
            if (changed > 0)
                limit = albumsBefore + changed;

            albumsBefore += await inLibrary.CountAsync(cancellationToken);
        }

        return Math.Max(limit, changedAnywhere);
    }

    /// <summary>
    /// True while audio files indexed after <paramref name="indexedAfter"/> still wait for their
    /// album: an analysis started now would miss them. Other files of a music library (a video
    /// clip) never get a track and must not hold the analysis back.
    /// </summary>
    public static Task<bool> HasFilesWaitingForAlbumAsync(
        IApplicationDbContext context,
        DateTimeOffset indexedAfter,
        CancellationToken cancellationToken = default)
    {
        var audioExtensions = Constants.AudioFileExtensions.ToList();
        return context.IndexedFiles
            .AsNoTracking()
            .AnyAsync(f => f.MediaId == null
                && f.Created > indexedAfter
                && audioExtensions.Contains(f.Extension.ToLower())
                && context.Libraries.Any(l => l.Id == f.LibraryId
                    && l.MediaType == LibraryMediaType.Music
                    && l.PeerServerId == null),
                cancellationToken);
    }
}
