using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Diagnostics.Services;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Navigation;

namespace K7.Server.Application.Features.Diagnostics.Queries.GetDuplicateGroups;

/// <summary>
/// The entries that share a provider id, for an administrator who settles them one by one.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetDuplicateGroupsQuery : IRequest<DuplicateGroupsDto>
{
    public const int MaxGroups = 100;

    public Guid? LibraryId { get; init; }
}

public class GetDuplicateGroupsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetDuplicateGroupsQuery, DuplicateGroupsDto>
{
    private static readonly MediaType[] MergeableTypes =
    [
        MediaType.Movie,
        MediaType.Serie,
        MediaType.MusicAlbum,
        MediaType.MusicTrack,
        MediaType.MusicArtist
    ];

    public async Task<DuplicateGroupsDto> Handle(GetDuplicateGroupsQuery request, CancellationToken cancellationToken)
    {
        var groups = await ListMediaGroupsAsync(request.LibraryId, cancellationToken);
        groups.AddRange(await ListPersonGroupsAsync(request.LibraryId, cancellationToken));

        // A new copy brings back the group it joins, whole.
        var ignored = await IgnoredDiagnosticReader.ReadAsync(context, cancellationToken);
        groups.RemoveAll(g => g.Ids.All(id => ignored.Contains((id, DiagnosticIssue.DuplicateExternalId))));
        var shown = groups.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).Take(GetDuplicateGroupsQuery.MaxGroups).ToList();

        var mediaIds = shown.Where(g => !g.IsPerson).SelectMany(g => g.Ids).ToHashSet();
        var personIds = shown.Where(g => g.IsPerson).SelectMany(g => g.Ids).ToHashSet();
        var pictures = await DiagnosticPictureReader.ReadAsync(context, mediaIds, personIds, cancellationToken);
        var entries = await ReadMediaEntriesAsync(mediaIds, cancellationToken);
        foreach (var person in await ReadPersonEntriesAsync(personIds, cancellationToken))
            entries[person.Id] = person;

        return new DuplicateGroupsDto
        {
            TotalCount = groups.Count,
            Groups = shown
                .Select(g => new DuplicateGroupDto
                {
                    CanMerge = g.CanMerge,
                    Entries = g.Ids
                        .Where(entries.ContainsKey)
                        .Select(id => entries[id] with { Picture = pictures.GetValueOrDefault(id) })
                        .OrderByDescending(e => e.ContentCount ?? e.FileCount)
                        .ThenByDescending(e => e.PlayedByCount)
                        .ThenBy(e => e.Id)
                        .ToList()
                })
                .Where(g => g.Entries.Count > 1)
                .ToList()
        };
    }

    private async Task<List<EntryGroup>> ListMediaGroupsAsync(Guid? libraryId, CancellationToken cancellationToken)
    {
        var sets = DuplicateExternalIdMergeHelper.CollapseOverlappingGroups(
            await DuplicateMediaDiagnosticHelper.GetDuplicateExternalIdGroupsAsync(context, cancellationToken));
        var ids = sets.SelectMany(s => s).ToHashSet();
        var medias = await context.Medias
            .AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .Select(m => new { m.Id, m.Title, m.Type })
            .ToDictionaryAsync(m => m.Id, cancellationToken);
        var albumByTrack = await context.Medias
            .OfType<MusicTrack>()
            .AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.AlbumId })
            .ToDictionaryAsync(t => t.Id, t => t.AlbumId, cancellationToken);

        if (libraryId is not null)
        {
            var inLibrary = await DuplicateMediaDiagnosticHelper.GetDuplicateExternalIdArtistIdsAsync(
                context, libraryId, cancellationToken);
            inLibrary.UnionWith(await context.MediaLibraryAvailabilities
                .AsNoTracking()
                .Where(a => a.LibraryId == libraryId && ids.Contains(a.MediaId))
                .Select(a => a.MediaId)
                .ToListAsync(cancellationToken));
            sets.RemoveAll(set => !set.Any(inLibrary.Contains));
        }

        return sets
            .Select(set => set.Where(medias.ContainsKey).ToList())
            .Where(set => set.Count > 1)
            .SelectMany(set =>
            {
                var types = set.Select(id => medias[id].Type).Distinct().ToList();
                var name = medias[set[0]].Title ?? "";

                // The merge works album by album.
                var parts = types.Count == 1 && MergeableTypes.Contains(types[0])
                    ? set.GroupBy(id => albumByTrack.GetValueOrDefault(id)).Select(g => g.ToList()).Where(g => g.Count > 1).ToList()
                    : [];
                return parts.Count == 0
                    ? [new EntryGroup(set, name, IsPerson: false, CanMerge: false)]
                    : parts.ConvertAll(part => new EntryGroup(part, name, IsPerson: false, CanMerge: true));
            })
            .ToList();
    }

    private async Task<List<EntryGroup>> ListPersonGroupsAsync(Guid? libraryId, CancellationToken cancellationToken)
    {
        var groups = await DuplicateMediaDiagnosticHelper.GetDuplicatePersonExternalIdGroupsAsync(context, cancellationToken);
        var sets = DuplicateExternalIdMergeHelper.CollapseOverlappingGroups(groups
            .Where(g => libraryId is not { } id || g.LibraryIds.Contains(id))
            .Select(g => new DuplicateMediaDiagnosticHelper.DuplicateExternalIdGroup(
                g.ProviderName, g.Value, g.PeerServerId, g.PersonIds))
            .ToList());
        var ids = sets.SelectMany(s => s).ToHashSet();
        var names = await context.Persons
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name })
            .ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        return sets.ConvertAll(set => new EntryGroup(set, names.GetValueOrDefault(set[0], ""), IsPerson: true, CanMerge: true));
    }

    private async Task<Dictionary<Guid, DuplicateEntryDto>> ReadMediaEntriesAsync(
        HashSet<Guid> ids,
        CancellationToken cancellationToken)
    {
        var medias = await context.Medias
            .AsNoTracking()
            .Where(m => ids.Contains(m.Id))
            .Select(m => new
            {
                m.Id,
                m.Title,
                m.Type,
                m.ReleaseDate,
                PlayedBy = m.UserMediaStates.Count(s => s.PlayCount > 0),
                Reviews = context.MediaReviews.Count(r => r.MediaId == m.Id),
                LibraryId = context.MediaLibraryAvailabilities
                    .Where(a => a.MediaId == m.Id)
                    .Select(a => (Guid?)a.LibraryId)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
        var files = (await context.IndexedFiles
                .AsNoTracking()
                .Where(f => f.MediaId != null && ids.Contains(f.MediaId.Value))
                .Select(f => new { f.Id, MediaId = f.MediaId!.Value, f.Name, f.Size })
                .ToListAsync(cancellationToken))
            .ToLookup(f => f.MediaId);
        var firstFiles = files.Select(g => g.OrderBy(f => f.Name, StringComparer.Ordinal).First().Id).ToList();
        var resolutions = await context.IndexedFiles
            .AsNoTracking()
            .Where(f => firstFiles.Contains(f.Id) && f.FileMetadata != null)
            .Join(
                context.FileMetadatas.OfType<VideoFileMetadata>(),
                f => f.FileMetadata!.Id,
                v => v.Id,
                (f, v) => new { f.Id, v.VideoResolution })
            .ToDictionaryAsync(x => x.Id, x => x.VideoResolution, cancellationToken);

        var contents = await CountContentsAsync(ids, cancellationToken);
        var albumByTrack = await context.Medias
            .OfType<MusicTrack>()
            .AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.AlbumId })
            .ToDictionaryAsync(t => t.Id, t => (Guid?)t.AlbumId, cancellationToken);

        return medias.ToDictionary(m => m.Id, m =>
        {
            var own = files[m.Id].OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
            return new DuplicateEntryDto
            {
                Id = m.Id,
                Name = m.Title ?? "(untitled)",
                Year = m.ReleaseDate?.Year,
                MediaType = m.Type,
                LibraryId = m.LibraryId,
                Url = MediaPageUrls.Build(m.Type, m.Id, null, null, null, albumByTrack.GetValueOrDefault(m.Id)),
                FileName = own.FirstOrDefault()?.Name,
                VideoResolution = own.Count > 0 && resolutions.TryGetValue(own[0].Id, out var resolution) ? resolution : null,
                FilesSizeBytes = own.Sum(f => f.Size),
                FileCount = own.Count,
                ContentCount = m.Type is not (MediaType.Serie or MediaType.MusicAlbum or MediaType.MusicArtist) ? null : contents.GetValueOrDefault(m.Id),
                PlayedByCount = m.PlayedBy,
                ReviewCount = m.Reviews
            };
        });
    }

    private async Task<Dictionary<Guid, int>> CountContentsAsync(HashSet<Guid> ids, CancellationToken cancellationToken)
    {
        var episodes = context.Medias.OfType<SerieEpisode>().AsNoTracking()
            .Where(e => ids.Contains(e.SerieId)).Select(e => e.SerieId);
        var tracks = context.Medias.OfType<MusicTrack>().AsNoTracking()
            .Where(t => ids.Contains(t.AlbumId)).Select(t => t.AlbumId);
        var albums = context.Medias.OfType<MusicAlbum>().AsNoTracking()
            .Where(a => a.ArtistId != null && ids.Contains(a.ArtistId.Value)).Select(a => a.ArtistId!.Value);

        var counts = new Dictionary<Guid, int>();
        foreach (var query in new[] { episodes, tracks, albums })
        {
            var rows = await query
                .GroupBy(id => id)
                .Select(g => new { Id = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
                counts[row.Id] = row.Count;
        }

        return counts;
    }

    private async Task<List<DuplicateEntryDto>> ReadPersonEntriesAsync(
        HashSet<Guid> ids,
        CancellationToken cancellationToken) =>
        await context.Persons
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new DuplicateEntryDto
            {
                Id = p.Id,
                Name = p.Name,
                Url = "/persons/" + p.Id,
                ContentCount = context.PersonRoles.Count(r => r.PersonId == p.Id)
            })
            .ToListAsync(cancellationToken);

    private sealed record EntryGroup(List<Guid> Ids, string Name, bool IsPerson, bool CanMerge);
}
