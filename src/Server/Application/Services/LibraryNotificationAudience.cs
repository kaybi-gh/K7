using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Services;

/// <summary>
/// Hub group names (identity user ids) that may receive a library event.
/// An excluded user never gets titles or ids for that library. A media we cannot
/// place in any library goes to administrators only.
/// </summary>
public sealed class LibraryNotificationAudience(
    IApplicationDbContext context,
    IIdentityService identityService,
    IBoundedMemoryCache cache) : ILibraryNotificationAudience
{
    private const string MembersKey = "library-notification-audience";
    private static readonly TimeSpan MembershipCacheDuration = TimeSpan.FromSeconds(15);

    public async Task<IReadOnlyList<string>> RecipientsForLibraryAsync(
        Guid libraryId,
        CancellationToken cancellationToken = default)
    {
        var members = await MembersAsync(cancellationToken);
        return members
            .Where(member => !member.ExcludedLibraryIds.Contains(libraryId))
            .Select(member => member.IdentityUserId)
            .ToList();
    }

    public async Task<IReadOnlyList<string>> RecipientsForMediaAsync(
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var members = await MembersAsync(cancellationToken);
        if (members.Count == 0)
            return [];

        var libraries = await LibrariesByMediaAsync([new LibraryNotificationTarget(mediaId, null)], cancellationToken);
        return members
            .Where(member => CanSee(member, libraries[0]))
            .Select(member => member.IdentityUserId)
            .ToList();
    }

    public async Task<IReadOnlyList<LibraryNotificationSlice>> PartitionAsync(
        IReadOnlyList<LibraryNotificationTarget> items,
        CancellationToken cancellationToken = default)
    {
        if (items.Count == 0)
            return [];

        var members = await MembersAsync(cancellationToken);
        if (members.Count == 0)
            return [];

        var libraries = await LibrariesByMediaAsync(items, cancellationToken);
        var slices = new List<LibraryNotificationSlice>();

        foreach (var profile in members.GroupBy(ProfileKey))
        {
            var sample = profile.First();
            var indexes = new List<int>();
            for (var i = 0; i < libraries.Count; i++)
            {
                if (CanSee(sample, libraries[i]))
                    indexes.Add(i);
            }

            if (indexes.Count == 0)
                continue;

            slices.Add(new LibraryNotificationSlice(
                profile.Select(member => member.IdentityUserId).ToList(),
                indexes));
        }

        return slices;
    }

    private async Task<IReadOnlyList<HubMember>> MembersAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(MembersKey, out object? cached) && cached is IReadOnlyList<HubMember> cachedMembers)
            return cachedMembers;

        var users = await context.Users
            .AsNoTracking()
            .Where(user => user.IdentityUserId != null && user.PeerServerId == null && user.DeletedAt == null)
            .Select(user => new { user.Id, user.IdentityUserId })
            .ToListAsync(cancellationToken);

        var identities = users
            .Where(user => user.IdentityUserId is not null)
            .Select(user => (user.Id, IdentityUserId: user.IdentityUserId!))
            .ToList();

        if (identities.Count == 0)
        {
            IReadOnlyList<HubMember> empty = [];
            cache.SetWithSize(MembersKey, empty, MembershipCacheDuration);
            return empty;
        }

        var exclusions = await context.UserLibraryExclusions
            .AsNoTracking()
            .Where(exclusion => exclusion.IsAdminExcluded || exclusion.IsSelfExcluded)
            .Select(exclusion => new { exclusion.UserId, exclusion.LibraryId })
            .ToListAsync(cancellationToken);

        var roles = await identityService.GetRolesAsync(identities.Select(user => user.IdentityUserId));
        var excludedByUser = exclusions
            .GroupBy(exclusion => exclusion.UserId)
            .ToDictionary(group => group.Key, group => group.Select(exclusion => exclusion.LibraryId).ToHashSet());

        var members = identities
            .GroupBy(user => user.IdentityUserId)
            .Select(group => new HubMember(
                group.Key,
                group.Any(user => roles.TryGetValue(user.IdentityUserId, out var userRoles) && userRoles.Contains(Roles.Administrator)),
                group.SelectMany(user => excludedByUser.GetValueOrDefault(user.Id) ?? []).ToHashSet()))
            .ToList();

        cache.SetWithSize(MembersKey, (IReadOnlyList<HubMember>)members, MembershipCacheDuration);
        return members;
    }

    private async Task<List<HashSet<Guid>>> LibrariesByMediaAsync(
        IReadOnlyList<LibraryNotificationTarget> items,
        CancellationToken cancellationToken)
    {
        var byMedia = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var item in items)
        {
            if (!byMedia.TryGetValue(item.MediaId, out var libraries))
            {
                libraries = [];
                byMedia[item.MediaId] = libraries;
            }

            if (item.LibraryId is Guid libraryId)
                libraries.Add(libraryId);
        }

        var mediaIds = byMedia.Keys.ToList();
        await AddDirectLinksAsync(byMedia, mediaIds, cancellationToken);
        await AddParentLinksAsync(byMedia, mediaIds, cancellationToken);

        var perItem = new List<HashSet<Guid>>(items.Count);
        foreach (var item in items)
        {
            var libraries = new HashSet<Guid>(byMedia[item.MediaId]);
            if (item.LibraryId is Guid libraryId)
                libraries.Add(libraryId);
            perItem.Add(libraries);
        }

        return perItem;
    }

    private async Task AddDirectLinksAsync(
        Dictionary<Guid, HashSet<Guid>> byMedia,
        List<Guid> mediaIds,
        CancellationToken cancellationToken)
    {
        var availability = await context.MediaLibraryAvailabilities
            .AsNoTracking()
            .Where(row => mediaIds.Contains(row.MediaId))
            .Select(row => new { row.MediaId, row.LibraryId })
            .ToListAsync(cancellationToken);
        Add(byMedia, availability.Select(row => (row.MediaId, row.LibraryId)));

        var files = await context.IndexedFiles
            .AsNoTracking()
            .Where(file => file.MediaId != null && mediaIds.Contains(file.MediaId.Value))
            .Select(file => new { MediaId = file.MediaId!.Value, file.LibraryId })
            .ToListAsync(cancellationToken);
        Add(byMedia, files.Select(row => (row.MediaId, row.LibraryId)));

        var remoteFiles = await context.RemoteIndexedFiles
            .AsNoTracking()
            .Where(file => mediaIds.Contains(file.MediaId))
            .Select(file => new { file.MediaId, file.LibraryId })
            .ToListAsync(cancellationToken);
        Add(byMedia, remoteFiles.Select(row => (row.MediaId, row.LibraryId)));
    }

    private async Task AddParentLinksAsync(
        Dictionary<Guid, HashSet<Guid>> byMedia,
        List<Guid> mediaIds,
        CancellationToken cancellationToken)
    {
        var tracks = context.Medias.OfType<MusicTrack>();
        var albums = context.Medias.OfType<MusicAlbum>()
            .Where(album => album.ArtistId != null && mediaIds.Contains(album.ArtistId.Value));
        var episodes = context.Medias.OfType<SerieEpisode>()
            .Where(episode => mediaIds.Contains(episode.SerieId) || mediaIds.Contains(episode.SeasonId));

        var albumFiles = await context.IndexedFiles
            .AsNoTracking()
            .Where(file => file.MediaId != null)
            .Join(
                tracks.Where(track => mediaIds.Contains(track.AlbumId)),
                file => file.MediaId!.Value,
                track => track.Id,
                (file, track) => new { MediaId = track.AlbumId, file.LibraryId })
            .ToListAsync(cancellationToken);
        Add(byMedia, albumFiles.Select(row => (row.MediaId, row.LibraryId)));

        var albumRemote = await context.RemoteIndexedFiles
            .AsNoTracking()
            .Join(
                tracks.Where(track => mediaIds.Contains(track.AlbumId)),
                file => file.MediaId,
                track => track.Id,
                (file, track) => new { MediaId = track.AlbumId, file.LibraryId })
            .ToListAsync(cancellationToken);
        Add(byMedia, albumRemote.Select(row => (row.MediaId, row.LibraryId)));

        var artistFiles = await context.IndexedFiles
            .AsNoTracking()
            .Where(file => file.MediaId != null)
            .Join(
                tracks.Where(track => track.ArtistId != null && mediaIds.Contains(track.ArtistId.Value)),
                file => file.MediaId!.Value,
                track => track.Id,
                (file, track) => new { MediaId = track.ArtistId!.Value, file.LibraryId })
            .ToListAsync(cancellationToken);
        Add(byMedia, artistFiles.Select(row => (row.MediaId, row.LibraryId)));

        var artistFromAlbums = await context.IndexedFiles
            .AsNoTracking()
            .Where(file => file.MediaId != null)
            .Join(tracks, file => file.MediaId!.Value, track => track.Id, (file, track) => new { file.LibraryId, track.AlbumId })
            .Join(albums, row => row.AlbumId, album => album.Id, (row, album) => new { MediaId = album.ArtistId!.Value, row.LibraryId })
            .ToListAsync(cancellationToken);
        Add(byMedia, artistFromAlbums.Select(row => (row.MediaId, row.LibraryId)));

        var episodeFiles = await context.IndexedFiles
            .AsNoTracking()
            .Where(file => file.MediaId != null)
            .Join(
                episodes,
                file => file.MediaId!.Value,
                episode => episode.Id,
                (file, episode) => new { file.LibraryId, episode.SerieId, episode.SeasonId })
            .ToListAsync(cancellationToken);
        Add(byMedia, episodeFiles.Select(row => (row.SerieId, row.LibraryId)));
        Add(byMedia, episodeFiles.Select(row => (row.SeasonId, row.LibraryId)));
    }

    private static void Add(Dictionary<Guid, HashSet<Guid>> byMedia, IEnumerable<(Guid MediaId, Guid LibraryId)> links)
    {
        foreach (var (mediaId, libraryId) in links)
        {
            if (byMedia.TryGetValue(mediaId, out var libraries))
                libraries.Add(libraryId);
        }
    }

    private static bool CanSee(HubMember member, HashSet<Guid> libraries)
    {
        if (libraries.Count == 0)
            return member.IsAdministrator;

        foreach (var libraryId in libraries)
        {
            if (!member.ExcludedLibraryIds.Contains(libraryId))
                return true;
        }

        return false;
    }

    private static string ProfileKey(HubMember member)
    {
        var libraries = string.Join(',', member.ExcludedLibraryIds.Order());
        return member.IsAdministrator ? "admin:" + libraries : "user:" + libraries;
    }

    private sealed record HubMember(string IdentityUserId, bool IsAdministrator, HashSet<Guid> ExcludedLibraryIds);
}
