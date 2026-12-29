using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Diagnostics.Queries.GetDiagnosticItems;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Diagnostics;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.Features.Diagnostics.Queries.GetDiagnosticsState;

[Authorize(Roles = Roles.Administrator)]
public record GetDiagnosticsStateQuery : IRequest<DiagnosticsStateDto>
{
    public Guid? LibraryId { get; init; }
}

public class GetDiagnosticsStateQueryHandler(
    IApplicationDbContext context,
    IOptions<PathsConfiguration> pathsOptions)
    : IRequestHandler<GetDiagnosticsStateQuery, DiagnosticsStateDto>
{
    public async Task<DiagnosticsStateDto> Handle(GetDiagnosticsStateQuery request, CancellationToken cancellationToken)
    {
        // Same rows as the list, so that both pages agree.
        var (rows, ignored) = await new GetDiagnosticItemsQueryHandler(context, pathsOptions).ListSplitRowsAsync(
            new GetDiagnosticItemsQuery { LibraryId = request.LibraryId, PageNumber = 1, PageSize = 1 },
            cancellationToken);

        // The issues of a file count for its title.
        var titleByFile = await LinkedFiles(request.LibraryId)
            .Select(f => new { f.Id, MediaId = f.MediaId!.Value })
            .ToDictionaryAsync(f => f.Id, f => f.MediaId, cancellationToken);
        var severities = rows
            .GroupBy(row => titleByFile.GetValueOrDefault(row.EntityId, row.EntityId))
            .ToDictionary(g => g.Key, g => g.Max(row => row.Severity));

        var availability = context.MediaLibraryAvailabilities
            .AsNoTracking()
            .Where(a => !context.Libraries.Any(l => l.Id == a.LibraryId && l.PeerServerId != null))
            .WhereAlbumRowHasFiles(context);
        if (request.LibraryId is { } libraryId)
            availability = availability.Where(a => a.LibraryId == libraryId);

        var titles = (await availability.Select(a => a.MediaId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        titles.UnionWith(titleByFile.Values);

        return new DiagnosticsStateDto
        {
            HealthyCount = titles.Count(id => !severities.ContainsKey(id)),
            ToCompleteCount = severities.Values.Count(s => s == DiagnosticSeverity.Info),
            ToCheckCount = severities.Values.Count(s => s == DiagnosticSeverity.Warning),
            BlockedCount = severities.Values.Count(s => s == DiagnosticSeverity.Error),
            IgnoredCount = ignored.Count
        };
    }

    private IQueryable<Domain.Entities.IndexedFile> LinkedFiles(Guid? libraryId)
    {
        var files = context.IndexedFiles
            .AsNoTracking()
            .Where(f => f.MediaId != null)
            .Where(f => !context.Libraries.Any(l => l.Id == f.LibraryId && l.PeerServerId != null));
        return libraryId is { } id ? files.Where(f => f.LibraryId == id) : files;
    }
}
