using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Common.Models;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Diagnostics.Services;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Enums;
using K7.Shared.Diagnostics;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Entities;
using K7.Shared.Navigation;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.Features.Diagnostics.Queries.GetDiagnosticItems;

[Authorize(Roles = Roles.Administrator)]
public record GetDiagnosticItemsQuery : IRequest<PaginatedList<DiagnosticItemDto>>
{
    public Guid? LibraryId { get; init; }
    public DiagnosticEntityType? EntityType { get; init; }
    public DiagnosticIssue? Issue { get; init; }
    public IReadOnlyCollection<DiagnosticIssue>? Issues { get; init; }
    /// <summary>
    /// When set, keeps only rows whose severity matches.
    /// </summary>
    public DiagnosticSeverity? Severity { get; init; }
    /// <summary>When set, keeps only rows whose name contains it.</summary>
    public string? Search { get; init; }
    /// <summary>Lists what an administrator chose to ignore, and only that.</summary>
    public bool Ignored { get; init; }
    public required int PageNumber { get; init; } = 1;
    public required int PageSize { get; init; } = PagingDefaults.DefaultPageSize;
}

public class GetDiagnosticItemsQueryHandler : IRequestHandler<GetDiagnosticItemsQuery, PaginatedList<DiagnosticItemDto>>
{
    private readonly IApplicationDbContext _context;
    private readonly PathsConfiguration _paths;

    public GetDiagnosticItemsQueryHandler(
        IApplicationDbContext context,
        IOptions<PathsConfiguration> pathsOptions)
    {
        _context = context;
        _paths = pathsOptions.Value;
    }

    public async Task<PaginatedList<DiagnosticItemDto>> Handle(GetDiagnosticItemsQuery request, CancellationToken cancellationToken)
    {
        var keys = await ListRowsAsync(request, cancellationToken);
        var page = keys
            .OrderByDescending(key => key.Severity)
            .ThenBy(key => key.Name)
            .ThenBy(key => key.Issues[0])
            .ThenBy(key => key.EntityId)
            .Skip((request.PageNumber - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToList();

        var items = await ReadRowsAsync(request, page, cancellationToken);
        items = await AddPicturesAsync(items, cancellationToken);
        return new PaginatedList<DiagnosticItemDto>(items, keys.Count, request.PageNumber, request.PageSize);
    }

    /// <summary>Every row the filters leave, with what places it in the list.</summary>
    internal async Task<List<RowKey>> ListRowsAsync(GetDiagnosticItemsQuery request, CancellationToken cancellationToken)
    {
        var (shown, ignored) = await ListSplitRowsAsync(request, cancellationToken);
        return request.Ignored ? ignored : shown;
    }

    /// <summary>The rows to deal with, and the ones an administrator chose to ignore. A media can be in both, for different issues.</summary>
    internal async Task<(List<RowKey> Shown, List<RowKey> Ignored)> ListSplitRowsAsync(
        GetDiagnosticItemsQuery request,
        CancellationToken cancellationToken)
    {
        var ignored = await IgnoredDiagnosticReader.ReadAsync(_context, cancellationToken);
        // The rows are listed exactly before they are cut into pages. A page that loses rows afterwards
        // holds fewer than the total promises, and a virtualized list waits for them forever.
        var wanted = GetWantedIssues(request);
        if (request.Ignored)
            wanted.IntersectWith(ignored.Select(i => i.Issue));

        var keys = new List<RowKey>();
        if (wanted.Count > 0)
        {
            if (request.EntityType is not (DiagnosticEntityType.Library or DiagnosticEntityType.Media))
                keys.AddRange(await ListIndexedFileRowsAsync(request, wanted, cancellationToken));

            if (request.EntityType is not (DiagnosticEntityType.IndexedFile or DiagnosticEntityType.Media))
                keys.AddRange(await ListScanIssueRowsAsync(request, wanted, cancellationToken));

            if (request.EntityType is not (DiagnosticEntityType.IndexedFile or DiagnosticEntityType.Library))
            {
                keys.AddRange(await ListMediaRowsAsync(request, wanted, cancellationToken));
                keys.AddRange(await ListPersonRowsAsync(request, wanted, cancellationToken));
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var search = request.Search.Trim();
            keys.RemoveAll(key => !key.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase));
        }

        return ignored.Count == 0 ? (keys, []) : (Keep(isIgnored: false), Keep(isIgnored: true));

        List<RowKey> Keep(bool isIgnored) => keys
            .Select(key => key with { Issues = key.Issues.FindAll(issue => ignored.Contains((key.EntityId, issue)) == isIgnored) })
            .Where(key => key.Issues.Count > 0)
            .ToList();
    }

    /// <summary>The issues the filters leave, whichever kind of row carries them.</summary>
    private static HashSet<DiagnosticIssue> GetWantedIssues(GetDiagnosticItemsQuery request)
    {
        var wanted = DiagnosticIssueTaxonomy.SurfacedIssues.ToHashSet();
        if (request.Issue is { } single)
            wanted.IntersectWith([DiagnosticIssueTaxonomy.Canonicalize(single)]);

        if (request.Issues is { Count: > 0 })
            wanted.IntersectWith(request.Issues.Select(DiagnosticIssueTaxonomy.Canonicalize));

        // One entity can mix severities: only the issues of the requested one stay on its row.
        if (request.Severity is { } severity)
            wanted.RemoveWhere(issue => GetIssueSeverity(issue) != severity);

        return wanted;
    }

    private async Task<List<RowKey>> ListIndexedFileRowsAsync(
        GetDiagnosticItemsQuery request,
        HashSet<DiagnosticIssue> wanted,
        CancellationToken cancellationToken)
    {
        // One row per issue: the actions of a file depend on the issue.
        var rows = await BuildIndexedFileIssueRowsQuery(request, wanted)
            .Select(row => new { row.EntityId, row.EntityName, row.Issue })
            .ToListAsync(cancellationToken);
        return rows.ConvertAll(row => new RowKey(RowSource.IndexedFile, row.EntityId, row.EntityName, [row.Issue]));
    }

    private async Task<List<RowKey>> ListScanIssueRowsAsync(
        GetDiagnosticItemsQuery request,
        HashSet<DiagnosticIssue> wanted,
        CancellationToken cancellationToken)
    {
        if (!wanted.Contains(DiagnosticIssue.InaccessiblePath))
            return [];

        var query = _context.ScanIssues
            .AsNoTracking()
            .Where(s => !_context.Libraries.Any(l => l.Id == s.LibraryId && l.PeerServerId != null));
        if (request.LibraryId.HasValue)
            query = query.Where(s => s.LibraryId == request.LibraryId.Value);

        var rows = await query.Select(s => new { s.Id, s.Path }).ToListAsync(cancellationToken);
        return rows.ConvertAll(row =>
            new RowKey(RowSource.ScanIssue, row.Id, row.Path, [DiagnosticIssue.InaccessiblePath]));
    }

    /// <summary>Medias and artists: one row each, with all their issues.</summary>
    private async Task<IEnumerable<RowKey>> ListMediaRowsAsync(
        GetDiagnosticItemsQuery request,
        HashSet<DiagnosticIssue> wanted,
        CancellationToken cancellationToken)
    {
        var libraryId = request.LibraryId;
        var rows = new Dictionary<Guid, RowKey>();

        var availability = _context.MediaLibraryAvailabilities
            .Where(a => !_context.Libraries.Any(l => l.Id == a.LibraryId && l.PeerServerId != null))
            .WhereAlbumRowHasFiles(_context);
        if (libraryId.HasValue)
            availability = availability.Where(a => a.LibraryId == libraryId.Value);

        var all = _context.Medias.AsNoTracking();
        var medias = all.Where(m => availability.Any(a => a.MediaId == m.Id));
        var artists = all.OfType<MusicArtist>();

        // The order of these blocks is the order of the issues on a row.
        if (wanted.Contains(DiagnosticIssue.MissingPictures))
        {
            await AddAsync(DiagnosticIssue.MissingPictures, medias.Where(m =>
                (m.Type == MediaType.Movie || m.Type == MediaType.Serie)
                    && (!_context.MetadataPictures.Any(p => p.MediaId == m.Id && p.Type == MetadataPictureType.Poster)
                        || !_context.MetadataPictures.Any(p => p.MediaId == m.Id && p.Type == MetadataPictureType.Backdrop))
                || m.Type == MediaType.SerieSeason
                    && !_context.MetadataPictures.Any(p => p.MediaId == m.Id && p.Type == MetadataPictureType.Poster)
                || m.Type == MediaType.SerieEpisode
                    && !_context.MetadataPictures.Any(p => p.MediaId == m.Id && p.Type == MetadataPictureType.Still)
                || m.Type == MediaType.MusicAlbum
                    && !_context.MetadataPictures.Any(p => p.MediaId == m.Id && p.Type == MetadataPictureType.Cover)));
        }

        if (wanted.Contains(DiagnosticIssue.MissingMembers))
        {
            await AddAsync(
                DiagnosticIssue.MissingMembers,
                artists.Where(a => !a.PersonRoles.Any()).WhereArtistHasIndexedCatalog(_context, libraryId));
        }

        if (wanted.Contains(DiagnosticIssue.MissingExternalId))
        {
            // "Keep local" is the administrator saying no provider id exists for this album.
            await AddAsync(DiagnosticIssue.MissingExternalId, medias
                .Where(m => m.Type == MediaType.Movie || m.Type == MediaType.Serie || m.Type == MediaType.MusicAlbum)
                .Where(m => !m.ExternalIds.Any())
                .Where(m => !_context.Medias.OfType<MusicAlbum>().Any(a =>
                    a.Id == m.Id && a.IdentificationSource == MusicIdentificationSource.Local)));
        }

        if (wanted.Contains(DiagnosticIssue.MissingMetadata))
        {
            // Episodes, seasons, and music tracks do not carry genres. Those live on the
            // serie / album, and the metadata editor does not show a genre field for them.
            await AddAsync(DiagnosticIssue.MissingMetadata, medias
                .Where(m => m.Type != MediaType.SerieEpisode
                    && m.Type != MediaType.SerieSeason
                    && m.Type != MediaType.MusicArtist
                    && m.Type != MediaType.MusicTrack)
                .Where(m => m.MetadataTags.Count(mt => mt.MetadataTag.Kind == MetadataTagKind.Genre) == 0)
                .Where(m => m.ExternalIds.Any(e => e.ProviderName.ToLower() != "spotify")));
            await AddAsync(
                DiagnosticIssue.MissingMetadata,
                artists.Where(a => a.ReleaseDate == null).WhereArtistHasIndexedCatalog(_context, libraryId));
        }

        if (wanted.Contains(DiagnosticIssue.StaleMetadata))
        {
            var staleIds = await GetStaleRefreshableMediaIdsAsync(availability, cancellationToken);
            await AddIdsAsync(DiagnosticIssue.StaleMetadata, staleIds);
        }

        if (wanted.Contains(DiagnosticIssue.MissingAudioAnalysis))
            await AddAsync(DiagnosticIssue.MissingAudioAnalysis, QueryMusicTracksMissingAudioAnalysis(libraryId));

        // Theme songs and intro/outro need more than a query: the candidates of the database alone count
        // series that already have a theme, and episodes the detection is done with.
        if (wanted.Contains(DiagnosticIssue.MissingThemeSong))
        {
            await AddIdsAsync(
                DiagnosticIssue.MissingThemeSong,
                await ThemeSongDiagnosticHelper.GetMissingThemeSerieIdsAsync(
                    _context, _paths, libraryId, limitToSerieIds: null, verifyOnDisk: false, cancellationToken));
        }

        if (wanted.Contains(DiagnosticIssue.MissingIntroOutro))
        {
            await AddIdsAsync(
                DiagnosticIssue.MissingIntroOutro,
                await IntroOutroDiagnosticHelper.GetMissingIntroOutroEpisodeIdsAsync(
                    _context, libraryId, limitToEpisodeIds: null, verifyOnDisk: false, cancellationToken));
        }

        // Duplicate detection is a signal-only safety net: media creation is a find-or-create
        // over a fuzzy identity, so duplicates cannot be prevented by construction. See
        // DuplicateMediaDiagnosticHelper for the rationale and the two heuristics.
        if (wanted.Contains(DiagnosticIssue.DuplicateExternalId))
        {
            var duplicateIds = await DuplicateMediaDiagnosticHelper.GetDuplicateExternalIdMediaIdsAsync(
                _context, limitToMediaIds: null, cancellationToken);
            if (duplicateIds.Count > 0)
            {
                var duplicates = all.Where(m => duplicateIds.Contains(m.Id) && m.Type != MediaType.MusicArtist);
                if (libraryId.HasValue)
                {
                    duplicates = duplicates.Where(m => _context.MediaLibraryAvailabilities.Any(a =>
                        a.MediaId == m.Id && a.LibraryId == libraryId.Value));
                }

                await AddAsync(DiagnosticIssue.DuplicateExternalId, duplicates);
            }

            await AddIdsAsync(
                DiagnosticIssue.DuplicateExternalId,
                await DuplicateMediaDiagnosticHelper.GetDuplicateExternalIdArtistIdsAsync(
                    _context, libraryId, cancellationToken));
        }

        if (wanted.Contains(DiagnosticIssue.SuspectedDuplicateMedia))
        {
            await AddIdsAsync(
                DiagnosticIssue.SuspectedDuplicateMedia,
                await DuplicateMediaDiagnosticHelper.GetSuspectedDuplicateMediaIdsAsync(
                    _context, libraryId, limitToMediaIds: null, cancellationToken));
        }

        if (wanted.Contains(DiagnosticIssue.MusicIdentificationReview))
        {
            await AddAsync(DiagnosticIssue.MusicIdentificationReview, medias
                .Where(m => _context.Medias.OfType<MusicAlbum>().Any(a =>
                    a.Id == m.Id && a.IdentificationReviewReason != null)));
        }

        return rows.Values;

        async Task AddAsync(DiagnosticIssue issue, IQueryable<BaseMedia> query)
        {
            var found = await query.Select(m => new { m.Id, m.Title, m.Type }).ToListAsync(cancellationToken);
            foreach (var media in found)
            {
                if (!rows.TryGetValue(media.Id, out var row))
                {
                    var source = media.Type == MediaType.MusicArtist ? RowSource.Artist : RowSource.Media;
                    rows[media.Id] = row = new RowKey(source, media.Id, media.Title ?? "(untitled)", []);
                }

                if (!row.Issues.Contains(issue))
                    row.Issues.Add(issue);
            }
        }

        async Task AddIdsAsync(DiagnosticIssue issue, IReadOnlyCollection<Guid> ids)
        {
            if (ids.Count > 0)
                await AddAsync(issue, all.Where(m => ids.Contains(m.Id)));
        }
    }

    private async Task<List<RowKey>> ListPersonRowsAsync(
        GetDiagnosticItemsQuery request,
        HashSet<DiagnosticIssue> wanted,
        CancellationToken cancellationToken)
    {
        var duplicateIds = wanted.Contains(DiagnosticIssue.DuplicateExternalId)
            ? await DuplicateMediaDiagnosticHelper.GetDuplicateExternalIdPersonIdsAsync(
                _context, request.LibraryId, cancellationToken)
            : [];
        var suspectedIds = wanted.Contains(DiagnosticIssue.SuspectedDuplicateMedia)
            ? await DuplicateMediaDiagnosticHelper.GetSuspectedDuplicatePersonIdsAsync(
                _context, request.LibraryId, cancellationToken)
            : [];

        var ids = suspectedIds.Union(duplicateIds).ToList();
        if (ids.Count == 0)
            return [];

        var persons = await _context.Persons
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name })
            .ToListAsync(cancellationToken);

        return persons.ConvertAll(person =>
        {
            var issues = new List<DiagnosticIssue>();
            if (duplicateIds.Contains(person.Id))
                issues.Add(DiagnosticIssue.DuplicateExternalId);
            if (suspectedIds.Contains(person.Id))
                issues.Add(DiagnosticIssue.SuspectedDuplicateMedia);
            return new RowKey(RowSource.Person, person.Id, person.Name, issues);
        });
    }

    /// <summary>What the rows of one page show, in the order of the page.</summary>
    private async Task<List<DiagnosticItemDto>> ReadRowsAsync(
        GetDiagnosticItemsQuery request,
        List<RowKey> page,
        CancellationToken cancellationToken)
    {
        var read = new Dictionary<(RowSource Source, Guid EntityId, DiagnosticIssue Issue), DiagnosticItemDto>();
        foreach (var group in page.GroupBy(key => key.Source))
        {
            var items = group.Key switch
            {
                RowSource.IndexedFile => await ReadIndexedFileRowsAsync(request, [.. group], cancellationToken),
                RowSource.ScanIssue => await ReadScanIssueRowsAsync([.. group], cancellationToken),
                RowSource.Person => await ReadPersonRowsAsync(request, [.. group], cancellationToken),
                RowSource.Artist => await ReadArtistRowsAsync(request, IssuesById(group), cancellationToken),
                _ => await ReadMediaRowsAsync(request, IssuesById(group), cancellationToken)
            };
            foreach (var item in items)
                read[(group.Key, item.EntityId, item.Issues[0])] = item;
        }

        // A row deleted since it was listed is the only one that can be missing here.
        return page
            .Select(key => read.GetValueOrDefault((key.Source, key.EntityId, key.Issues[0])))
            .OfType<DiagnosticItemDto>()
            .ToList();

        static Dictionary<Guid, IReadOnlyList<DiagnosticIssue>> IssuesById(IEnumerable<RowKey> keys) =>
            keys.ToDictionary(key => key.EntityId, IReadOnlyList<DiagnosticIssue> (key) => key.Issues);
    }

    private async Task<List<DiagnosticItemDto>> ReadIndexedFileRowsAsync(
        GetDiagnosticItemsQuery request,
        List<RowKey> keys,
        CancellationToken cancellationToken)
    {
        var ids = keys.Select(key => key.EntityId).Distinct().ToList();
        var issues = keys.Select(key => key.Issues[0]).Distinct().ToList();
        var rows = await BuildIndexedFileIssueRowsQuery(request, issues)
            .Where(row => ids.Contains(row.EntityId))
            .ToListAsync(cancellationToken);
        var identificationById = await LoadIdentificationsByIndexedFileIdAsync(ids, cancellationToken);
        return rows.ConvertAll(row => MapIndexedFileIssue(row, identificationById.GetValueOrDefault(row.EntityId)));
    }

    private async Task<List<DiagnosticItemDto>> ReadScanIssueRowsAsync(
        List<RowKey> keys,
        CancellationToken cancellationToken)
    {
        var ids = keys.ConvertAll(key => key.EntityId);
        return await _context.ScanIssues
            .AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .Select(s => new DiagnosticItemDto
            {
                EntityId = s.Id,
                EntityName = s.Path,
                EntityType = DiagnosticEntityType.Library,
                LibraryId = s.LibraryId,
                LibraryTitle = _context.Libraries.Where(l => l.Id == s.LibraryId).Select(l => l.Title).FirstOrDefault() ?? "",
                Issues = new List<DiagnosticIssue> { DiagnosticIssue.InaccessiblePath },
                Severity = DiagnosticSeverity.Error,
                DetailText = s.ErrorMessage
            })
            .ToListAsync(cancellationToken);
    }

    private async Task<List<DiagnosticItemDto>> ReadPersonRowsAsync(
        GetDiagnosticItemsQuery request,
        List<RowKey> keys,
        CancellationToken cancellationToken)
    {
        var libraryId = request.LibraryId ?? Guid.Empty;
        var libraryTitle = request.LibraryId is Guid selectedLibraryId
            ? await _context.Libraries
                .Where(l => l.Id == selectedLibraryId)
                .Select(l => l.Title)
                .FirstOrDefaultAsync(cancellationToken) ?? ""
            : "";

        return keys.ConvertAll(key => new DiagnosticItemDto
        {
            EntityId = key.EntityId,
            EntityName = key.Name,
            EntityType = DiagnosticEntityType.Person,
            LibraryId = libraryId,
            LibraryTitle = libraryTitle,
            Issues = key.Issues,
            Severity = key.Severity,
            MediaUrl = $"/persons/{key.EntityId}"
        });
    }

    private async Task<List<DiagnosticItemDto>> AddPicturesAsync(
        List<DiagnosticItemDto> items,
        CancellationToken cancellationToken)
    {
        var fileIds = items.Where(i => i.EntityType == DiagnosticEntityType.IndexedFile).Select(i => i.EntityId).ToList();
        var mediaByFile = await _context.IndexedFiles
            .AsNoTracking()
            .Where(f => fileIds.Contains(f.Id) && f.MediaId != null)
            .Select(f => new { f.Id, MediaId = f.MediaId!.Value })
            .ToDictionaryAsync(f => f.Id, f => f.MediaId, cancellationToken);
        var mediaIds = items
            .Where(i => i.EntityType == DiagnosticEntityType.Media)
            .Select(i => i.EntityId)
            .Concat(mediaByFile.Values)
            .ToHashSet();
        var personIds = items.Where(i => i.EntityType == DiagnosticEntityType.Person).Select(i => i.EntityId).ToHashSet();
        var pictures = await DiagnosticPictureReader.ReadAsync(_context, mediaIds, personIds, cancellationToken);

        return items.ConvertAll(item => item with
        {
            Picture = pictures.GetValueOrDefault(mediaByFile.GetValueOrDefault(item.EntityId, item.EntityId))
        });
    }

    private IQueryable<IndexedFileIssueRow> BuildIndexedFileIssueRowsQuery(
        GetDiagnosticItemsQuery request,
        IReadOnlyCollection<DiagnosticIssue> wanted)
    {
        var files = _context.IndexedFiles
            .AsNoTracking()
            .Where(f => !_context.Libraries.Any(l => l.Id == f.LibraryId && l.PeerServerId != null));

        if (request.LibraryId.HasValue)
            files = files.Where(f => f.LibraryId == request.LibraryId.Value);

        var flags = files.Select(f => new
        {
            f.Id,
            f.Name,
            f.Path,
            f.LibraryId,
            LibraryTitle = _context.Libraries.Where(l => l.Id == f.LibraryId).Select(l => l.Title).FirstOrDefault() ?? "",
            IsMergedOrphan = f.MediaId == null,
            HasNoFileMetadata = f.FileMetadata == null,
            HasNoHlsSegments = f.FileMetadata != null
                && f.FileMetadata.Type == FileType.Video
                && _context.Libraries.Any(l => l.Id == f.LibraryId && l.TransmuxingEnabled)
                && !_context.HlsSegments.Any(s => s.IndexedFileId == f.Id),
            HasNoChapters = f.FileMetadata != null
                && f.FileMetadata.Type == FileType.Video
                && _context.Libraries.Any(l => l.Id == f.LibraryId && l.ChapterExtractionEnabled)
                && _context.FileMetadatas.OfType<VideoFileMetadata>()
                    .Any(m => m.Id == f.FileMetadata.Id && m.Chapters == null)
        });

        var query = flags.Where(f => f.IsMergedOrphan).Select(f => new IndexedFileIssueRow
        {
            EntityId = f.Id,
            EntityName = f.Name,
            Path = f.Path,
            LibraryId = f.LibraryId,
            LibraryTitle = f.LibraryTitle,
            Issue = DiagnosticIssue.OrphanFile,
            Severity = DiagnosticSeverity.Error
        })
        .Concat(flags.Where(f => f.HasNoFileMetadata).Select(f => new IndexedFileIssueRow
        {
            EntityId = f.Id,
            EntityName = f.Name,
            Path = f.Path,
            LibraryId = f.LibraryId,
            LibraryTitle = f.LibraryTitle,
            Issue = DiagnosticIssue.MissingFileMetadata,
            Severity = DiagnosticSeverity.Error
        }))
        .Concat(flags.Where(f => f.HasNoHlsSegments).Select(f => new IndexedFileIssueRow
        {
            EntityId = f.Id,
            EntityName = f.Name,
            Path = f.Path,
            LibraryId = f.LibraryId,
            LibraryTitle = f.LibraryTitle,
            Issue = DiagnosticIssue.MissingHlsSegments,
            Severity = DiagnosticSeverity.Info
        }))
        .Concat(flags.Where(f => f.HasNoChapters).Select(f => new IndexedFileIssueRow
        {
            EntityId = f.Id,
            EntityName = f.Name,
            Path = f.Path,
            LibraryId = f.LibraryId,
            LibraryTitle = f.LibraryTitle,
            Issue = DiagnosticIssue.MissingChapters,
            Severity = DiagnosticSeverity.Info
        }));

        return query.Where(row => wanted.Contains(row.Issue));
    }

    private static DiagnosticItemDto MapIndexedFileIssue(
        IndexedFileIssueRow row,
        MediaIdentificationDto? identification = null) => new()
        {
            EntityId = row.EntityId,
            EntityName = row.EntityName,
            EntityType = DiagnosticEntityType.IndexedFile,
            LibraryId = row.LibraryId,
            LibraryTitle = row.LibraryTitle,
            Issues = [row.Issue],
            Severity = row.Severity,
            DetailText = row.Path,
            Identification = identification
        };

    private async Task<Dictionary<Guid, MediaIdentificationDto?>> LoadIdentificationsByIndexedFileIdAsync(
        IEnumerable<Guid> indexedFileIds,
        CancellationToken cancellationToken)
    {
        var ids = indexedFileIds.Distinct().ToList();
        if (ids.Count == 0)
            return [];

        var rows = await _context.IndexedFiles
            .AsNoTracking()
            .Where(f => ids.Contains(f.Id))
            .Select(f => new { f.Id, f.Identification })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            row => row.Id,
            row => row.Identification?.ToMediaIdentificationDto());
    }

    private static DiagnosticSeverity GetIssueSeverity(DiagnosticIssue issue) =>
        DiagnosticIssueTaxonomy.GetSeverity(issue);

    private async Task<List<DiagnosticItemDto>> ReadMediaRowsAsync(
        GetDiagnosticItemsQuery request,
        IReadOnlyDictionary<Guid, IReadOnlyList<DiagnosticIssue>> issuesById,
        CancellationToken cancellationToken)
    {
        var mediaIds = issuesById.Keys.ToHashSet();
        var libraryMediaQuery = _context.MediaLibraryAvailabilities
            .Where(a => !_context.Libraries.Any(l => l.Id == a.LibraryId && l.PeerServerId != null))
            .WhereAlbumRowHasFiles(_context)
            .AsQueryable();

        if (request.LibraryId.HasValue)
        {
            libraryMediaQuery = libraryMediaQuery.Where(a => a.LibraryId == request.LibraryId.Value);
        }

        libraryMediaQuery = libraryMediaQuery.Where(a => mediaIds.Contains(a.MediaId));

        var libraryMediaPairs = await libraryMediaQuery
            .Select(a => new { MediaId = a.MediaId, a.LibraryId })
            .Distinct()
            .ToListAsync(cancellationToken);

        var mediaToLibrary = libraryMediaPairs
            .DistinctBy(x => x.MediaId)
            .ToDictionary(x => x.MediaId, x => x.LibraryId);

        // Music tracks are usually linked through IndexedFiles, not MediaLibraryAvailability.
        var missingIds = mediaIds.Where(id => !mediaToLibrary.ContainsKey(id)).ToList();
        if (missingIds.Count > 0)
        {
            var fromFiles = await _context.IndexedFiles
                .AsNoTracking()
                .Where(f => f.MediaId != null && missingIds.Contains(f.MediaId.Value))
                .Where(f => !_context.Libraries.Any(l => l.Id == f.LibraryId && l.PeerServerId != null))
                .Select(f => new { MediaId = f.MediaId!.Value, f.LibraryId })
                .ToListAsync(cancellationToken);

            foreach (var pair in fromFiles.DistinctBy(x => x.MediaId))
                mediaToLibrary[pair.MediaId] = pair.LibraryId;

            await AddImportedShellLibrariesAsync(request.LibraryId, missingIds, mediaToLibrary, cancellationToken);
        }

        var libraryInfo = await _context.Libraries
            .Where(l => mediaToLibrary.Values.Distinct().Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => new { l.Title, l.MetadataRefreshIntervalDays }, cancellationToken);

        var medias = await _context.Medias
            .AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id))
            .Select(m => new
            {
                m.Id,
                m.Title,
                m.Type,
                m.LastMetadataRefreshedAt
            })
            .ToListAsync(cancellationToken);

        var episodeNavById = await _context.Medias.OfType<SerieEpisode>()
            .Where(e => mediaIds.Contains(e.Id))
            .Select(e => new { e.Id, e.SerieId, SeasonNumber = e.Season.SeasonNumber, e.EpisodeNumber })
            .ToDictionaryAsync(e => e.Id, cancellationToken);

        var seasonNavById = await _context.Medias.OfType<SerieSeason>()
            .Where(s => mediaIds.Contains(s.Id))
            .Select(s => new { s.Id, s.SerieId, s.SeasonNumber })
            .ToDictionaryAsync(s => s.Id, cancellationToken);

        var trackNavById = await _context.Medias.OfType<MusicTrack>()
            .Where(t => mediaIds.Contains(t.Id))
            .Select(t => new { t.Id, t.AlbumId, AlbumTitle = t.Album!.Title })
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        var pictureTypes = await _context.MetadataPictures
            .Where(p => p.MediaId != null && mediaIds.Contains(p.MediaId.Value))
            .Select(p => new { Id = p.MediaId!.Value, p.Type })
            .ToListAsync(cancellationToken);

        var picturesByMedia = pictureTypes
            .GroupBy(p => p.Id)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Type).Distinct().ToList());

        var episodeIds = issuesById
            .Where(pair => pair.Value.Contains(DiagnosticIssue.MissingIntroOutro))
            .Select(pair => pair.Key)
            .ToList();
        // Match summary counts (verifyOnDisk: false).
        var missingIntroOutroTypesByEpisode = episodeIds.Count == 0
            ? new Dictionary<Guid, IReadOnlyList<string>>()
            : await IntroOutroDiagnosticHelper.GetMissingIntroOutroTypesByEpisodeAsync(
                _context,
                request.LibraryId,
                episodeIds,
                verifyOnDisk: false,
                cancellationToken);

        // Albums whose identification waits for an administrator (candidate to pick, or local tags to keep).
        var albumsToReview = await _context.Medias.OfType<MusicAlbum>()
            .AsNoTracking()
            .Where(a => mediaIds.Contains(a.Id) && a.IdentificationReviewReason != null)
            .ToListAsync(cancellationToken);
        var identificationReviewByAlbum = albumsToReview
            .ToDictionary(a => a.Id, a => a.ToMusicIdentificationReviewDto());

        var specialTwins = await ReadSpecialTwinsAsync(
            issuesById.Where(pair => pair.Value.Contains(DiagnosticIssue.SuspectedDuplicateMedia)).Select(pair => pair.Key).ToHashSet(),
            cancellationToken);

        return medias.Select(m =>
        {
            var libraryId = mediaToLibrary.GetValueOrDefault(m.Id);
            var libInfo = libraryInfo.GetValueOrDefault(libraryId);
            var threshold = libInfo?.MetadataRefreshIntervalDays;

            var mediaPictureTypes = picturesByMedia.GetValueOrDefault(m.Id, []);
            var expectedPictures = GetExpectedPictureTypes(m.Type);
            var missingPictures = expectedPictures.Except(mediaPictureTypes).ToList();

            var issues = issuesById[m.Id];
            missingIntroOutroTypesByEpisode.TryGetValue(m.Id, out var missingIntroOutroTypes);
            var identificationReview = issues.Contains(DiagnosticIssue.MusicIdentificationReview)
                ? identificationReviewByAlbum.GetValueOrDefault(m.Id)
                : null;

            episodeNavById.TryGetValue(m.Id, out var episodeNav);
            seasonNavById.TryGetValue(m.Id, out var seasonNav);
            trackNavById.TryGetValue(m.Id, out var trackNav);
            specialTwins.TryGetValue(m.Id, out var specialTwin);

            return new DiagnosticItemDto
            {
                EntityId = m.Id,
                // Copies of a track carry the same title: the album tells them apart.
                EntityName = trackNav is not null && issues.Contains(DiagnosticIssue.SuspectedDuplicateMedia)
                    ? TrackOnAlbum(m.Title, trackNav.AlbumTitle)
                    : m.Title ?? "(untitled)",
                EntityType = DiagnosticEntityType.Media,
                LibraryId = libraryId,
                LibraryTitle = libInfo?.Title ?? "",
                Issues = issues,
                Severity = issues.Max(GetIssueSeverity),
                MediaType = m.Type,
                MediaUrl = MediaPageUrls.Build(
                    m.Type,
                    m.Id,
                    episodeNav?.SerieId ?? seasonNav?.SerieId,
                    episodeNav?.SeasonNumber ?? seasonNav?.SeasonNumber,
                    episodeNav?.EpisodeNumber,
                    trackNav?.AlbumId),
                MissingPictureTypes = missingPictures.Count > 0
                    ? missingPictures.Select(p => p.ToString()).ToList()
                    : null,
                MissingIntroOutroTypes = missingIntroOutroTypes is { Count: > 0 }
                    ? missingIntroOutroTypes
                    : null,
                LastMetadataRefreshedAt = m.LastMetadataRefreshedAt,
                MetadataRefreshIntervalDays = threshold,
                MusicIdentificationReview = identificationReview,
                SpecialTwin = specialTwin
            };
        })
        .ToList();
    }

    /// <summary>The movies filed as a special too, and the specials filed as a movie too, with the other copy.</summary>
    private async Task<Dictionary<Guid, SpecialTwinDto>> ReadSpecialTwinsAsync(
        HashSet<Guid> mediaIds,
        CancellationToken cancellationToken)
    {
        if (mediaIds.Count == 0)
            return [];

        var twins = new Dictionary<Guid, SpecialTwinDto>();
        var pairs = (await DuplicateMediaDiagnosticHelper.GetMovieSpecialPairsAsync(_context, cancellationToken))
            .Where(p => mediaIds.Contains(p.MovieId) || mediaIds.Contains(p.EpisodeId))
            .ToList();
        var episodeIds = pairs.Select(p => p.EpisodeId).ToHashSet();
        var movieIds = pairs.Select(p => p.MovieId).ToHashSet();
        var episodes = await _context.Medias.OfType<SerieEpisode>()
            .AsNoTracking()
            .Where(e => episodeIds.Contains(e.Id))
            .Select(e => new { e.Id, SerieTitle = e.Serie.Title, e.SerieId, e.Season.SeasonNumber, e.EpisodeNumber })
            .ToDictionaryAsync(e => e.Id, cancellationToken);
        var movies = await _context.Medias
            .AsNoTracking()
            .Where(m => movieIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Title })
            .ToDictionaryAsync(m => m.Id, m => m.Title, cancellationToken);
        foreach (var (movieId, episodeId) in pairs)
        {
            var episode = episodes[episodeId];
            twins.TryAdd(movieId, new SpecialTwinDto
            {
                IsSpecial = true,
                Name = $"{episode.SerieTitle} - S{episode.SeasonNumber:00}E{episode.EpisodeNumber:00}",
                Url = MediaPageUrls.Build(MediaType.SerieEpisode, episodeId, episode.SerieId, episode.SeasonNumber, episode.EpisodeNumber)
            });
            twins.TryAdd(episodeId, new SpecialTwinDto
            {
                IsSpecial = false,
                Name = movies.GetValueOrDefault(movieId) ?? "(untitled)",
                Url = MediaPageUrls.Build(MediaType.Movie, movieId)
            });
        }

        return twins;
    }

    /// <summary>
    /// The library of imported albums without a file, and of their tracks: the one of the playable
    /// album they copy.
    /// </summary>
    private async Task AddImportedShellLibrariesAsync(
        Guid? libraryId,
        List<Guid> candidateIds,
        Dictionary<Guid, Guid> mediaToLibrary,
        CancellationToken cancellationToken)
    {
        var missing = candidateIds.Where(id => !mediaToLibrary.ContainsKey(id)).ToList();
        if (missing.Count == 0)
            return;

        var albumByMedia = await _context.Medias
            .OfType<MusicTrack>()
            .AsNoTracking()
            .Where(t => missing.Contains(t.Id))
            .Select(t => new { t.Id, t.AlbumId })
            .ToDictionaryAsync(t => t.Id, t => t.AlbumId, cancellationToken);
        var albumIds = missing.Select(id => albumByMedia.GetValueOrDefault(id, id)).Distinct().ToList();

        var pairs = await ImportedMusicShellReattachHelper.FindPairsAsync(
            _context, libraryId, albumIds, cancellationToken);
        var libraryByAlbum = new Dictionary<Guid, Guid>();
        foreach (var pair in pairs.Where(p => p.LibraryIds.Count > 0))
        {
            libraryByAlbum.TryAdd(pair.ShellAlbumId, pair.LibraryIds[0]);
            libraryByAlbum.TryAdd(pair.PlayableAlbumId, pair.LibraryIds[0]);
        }

        foreach (var id in missing)
        {
            if (libraryByAlbum.TryGetValue(albumByMedia.GetValueOrDefault(id, id), out var library))
                mediaToLibrary[id] = library;
        }
    }

    private async Task<List<DiagnosticItemDto>> ReadArtistRowsAsync(
        GetDiagnosticItemsQuery request,
        IReadOnlyDictionary<Guid, IReadOnlyList<DiagnosticIssue>> issuesById,
        CancellationToken cancellationToken)
    {
        var artistIds = issuesById.Keys.ToHashSet();
        var artists = await _context.Medias.OfType<MusicArtist>()
            .AsNoTracking()
            .Where(a => artistIds.Contains(a.Id))
            .Select(a => new { a.Id, a.Title, a.LastMetadataRefreshedAt })
            .ToListAsync(cancellationToken);

        // Library comes from a file on the album or on one of its tracks.
        var artistLibraryPairs = await CatalogMediaAvailabilityHelper
            .SelectArtistLibrariesFromIndexedFiles(_context)
            .Where(p => artistIds.Contains(p.ArtistId))
            .Distinct()
            .ToListAsync(cancellationToken);

        var artistToLibrary = artistLibraryPairs
            .DistinctBy(x => x.ArtistId)
            .ToDictionary(x => x.ArtistId, x => x.LibraryId);

        var libraryIds = artistToLibrary.Values.Where(id => id != Guid.Empty).Distinct().ToList();
        if (request.LibraryId is Guid selectedLibraryId && !libraryIds.Contains(selectedLibraryId))
            libraryIds.Add(selectedLibraryId);

        var libraryInfo = await _context.Libraries
            .Where(l => libraryIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Title, cancellationToken);

        return artists.Select(a =>
        {
            var issues = issuesById[a.Id];
            var libraryId = artistToLibrary.GetValueOrDefault(a.Id);
            if (libraryId == Guid.Empty && request.LibraryId is Guid fallbackLibraryId)
                libraryId = fallbackLibraryId;

            return new DiagnosticItemDto
            {
                EntityId = a.Id,
                EntityName = a.Title ?? "(untitled)",
                EntityType = DiagnosticEntityType.Media,
                LibraryId = libraryId,
                LibraryTitle = libraryInfo.GetValueOrDefault(libraryId, ""),
                Issues = issues,
                Severity = issues.Max(GetIssueSeverity),
                MediaType = MediaType.MusicArtist,
                MediaUrl = MediaPageUrls.Build(MediaType.MusicArtist, a.Id),
                LastMetadataRefreshedAt = a.LastMetadataRefreshedAt
            };
        })
        .ToList();
    }

    private async Task<IReadOnlyCollection<Guid>> GetStaleRefreshableMediaIdsAsync(
        IQueryable<MediaLibraryAvailability> availability,
        CancellationToken cancellationToken)
    {
        var pairs = await availability
            .Join(
                _context.Libraries.AsNoTracking(),
                a => a.LibraryId,
                l => l.Id,
                (a, l) => new { a.MediaId, l.MetadataRefreshIntervalDays })
            .Where(x => x.MetadataRefreshIntervalDays != null && x.MetadataRefreshIntervalDays > 0)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (pairs.Count == 0)
            return [];

        var mediaIds = pairs.Select(p => p.MediaId).Distinct().ToList();
        var medias = await _context.Medias
            .AsNoTracking()
            .Where(m => mediaIds.Contains(m.Id))
            .Where(m => m.Type == MediaType.Movie
                || m.Type == MediaType.Serie
                || m.Type == MediaType.MusicAlbum
                || m.Type == MediaType.MusicArtist)
            .Select(m => new { m.Id, m.LastMetadataRefreshedAt })
            .ToListAsync(cancellationToken);

        var intervalByMedia = pairs
            .GroupBy(p => p.MediaId)
            .ToDictionary(g => g.Key, g => g.Min(x => x.MetadataRefreshIntervalDays!.Value));

        var utcNow = DateTimeOffset.UtcNow;
        return medias
            .Where(m => intervalByMedia.TryGetValue(m.Id, out var days)
                && MetadataStalenessHelper.IsStale(m.LastMetadataRefreshedAt, days, utcNow))
            .Select(m => m.Id)
            .ToList();
    }

    private IQueryable<BaseMedia> QueryMusicTracksMissingAudioAnalysis(Guid? libraryId)
    {
        var tracks = _context.Medias
            .OfType<MusicTrack>()
            .AsNoTracking()
            .Where(t => t.AudioAnalysis == null);

        if (libraryId.HasValue)
        {
            return tracks
                .Where(t => _context.IndexedFiles.Any(f => f.MediaId == t.Id && f.LibraryId == libraryId.Value));
        }

        return tracks
            .Where(t => _context.IndexedFiles.Any(f =>
                f.MediaId == t.Id
                && _context.Libraries.Any(l =>
                    l.Id == f.LibraryId
                    && l.MediaType == LibraryMediaType.Music
                    && l.PeerServerId == null)));
    }

    private static string TrackOnAlbum(string? title, string? albumTitle)
    {
        var trackTitle = string.IsNullOrWhiteSpace(title) ? "(untitled)" : title;
        return string.IsNullOrWhiteSpace(albumTitle) ? trackTitle : $"{trackTitle} - {albumTitle}";
    }

    private static IReadOnlyList<MetadataPictureType> GetExpectedPictureTypes(MediaType type) => type switch
    {
        MediaType.Movie => [MetadataPictureType.Poster, MetadataPictureType.Backdrop],
        MediaType.Serie => [MetadataPictureType.Poster, MetadataPictureType.Backdrop],
        MediaType.SerieSeason => [MetadataPictureType.Poster],
        MediaType.SerieEpisode => [MetadataPictureType.Still],
        MediaType.MusicAlbum => [MetadataPictureType.Cover],
        _ => []
    };

    private sealed class IndexedFileIssueRow
    {
        public required Guid EntityId { get; init; }
        public required string EntityName { get; init; }
        public required string Path { get; init; }
        public required Guid LibraryId { get; init; }
        public required string LibraryTitle { get; init; }
        public required DiagnosticIssue Issue { get; init; }
        public required DiagnosticSeverity Severity { get; init; }
    }

    internal enum RowSource
    {
        IndexedFile,
        ScanIssue,
        Media,
        Artist,
        Person
    }

    /// <summary>What places a row in the list. The rest is read for the page shown only.</summary>
    internal sealed record RowKey(RowSource Source, Guid EntityId, string Name, List<DiagnosticIssue> Issues)
    {
        public DiagnosticSeverity Severity => Issues.Max(GetIssueSeverity);
    }
}
