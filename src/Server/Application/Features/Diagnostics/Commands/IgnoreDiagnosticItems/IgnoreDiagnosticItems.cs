using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Diagnostics.Queries.GetDiagnosticItems;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;
using K7.Shared.Diagnostics;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.Features.Diagnostics.Commands.IgnoreDiagnosticItems;

/// <summary>Takes lines out of the diagnostics for good, or puts them back. Answers how many.</summary>
[Authorize(Roles = Roles.Administrator)]
public record IgnoreDiagnosticItemsCommand : IRequest<int>
{
    public required DiagnosticIssue Issue { get; init; }

    /// <summary>Null for every line of the issue the filters below leave.</summary>
    public IReadOnlyList<Guid>? EntityIds { get; init; }
    public Guid? LibraryId { get; init; }
    public string? Search { get; init; }
    public required bool Ignored { get; init; }
}

public class IgnoreDiagnosticItemsCommandHandler(
    IApplicationDbContext context,
    IOptions<PathsConfiguration> pathsOptions)
    : IRequestHandler<IgnoreDiagnosticItemsCommand, int>
{
    public async Task<int> Handle(IgnoreDiagnosticItemsCommand request, CancellationToken cancellationToken)
    {
        var issue = DiagnosticIssueTaxonomy.Canonicalize(request.Issue);
        var all = request.EntityIds is null;
        var rows = await new GetDiagnosticItemsQueryHandler(context, pathsOptions).ListRowsAsync(
            new GetDiagnosticItemsQuery
            {
                Issue = issue,
                LibraryId = all ? request.LibraryId : null,
                Search = all ? request.Search : null,
                Ignored = !request.Ignored,
                PageNumber = 1,
                PageSize = 1
            },
            cancellationToken);
        if (request.EntityIds is { } ids)
            rows = await SelectAsync(rows, ids.ToHashSet(), issue, cancellationToken);
        if (rows.Count == 0)
            return 0;

        if (request.Ignored)
            await AddAsync(rows, issue, cancellationToken);
        else
            await RemoveAsync(rows, issue, cancellationToken);

        return rows.Count;
    }

    /// <summary>
    /// The lines asked for. Copies go together: the one left would have no other to
    /// be compared with.
    /// </summary>
    private async Task<List<GetDiagnosticItemsQueryHandler.RowKey>> SelectAsync(
        List<GetDiagnosticItemsQueryHandler.RowKey> rows,
        HashSet<Guid> ids,
        DiagnosticIssue issue,
        CancellationToken cancellationToken)
    {
        if (issue == DiagnosticIssue.DuplicateExternalId)
        {
            var groups = (await DuplicateMediaDiagnosticHelper.GetDuplicateExternalIdGroupsAsync(context, cancellationToken))
                .Select(g => g.MediaIds)
                .Concat((await DuplicateMediaDiagnosticHelper.GetDuplicatePersonExternalIdGroupsAsync(context, cancellationToken))
                    .Select(g => g.PersonIds))
                .ToList();
            foreach (var group in groups.Where(g => g.Any(ids.Contains)))
                ids.UnionWith(group);
        }

        if (issue != DiagnosticIssue.SuspectedDuplicateMedia)
            return rows.FindAll(row => ids.Contains(row.EntityId));

        foreach (var (movieId, episodeId) in await DuplicateMediaDiagnosticHelper.GetMovieSpecialPairsAsync(context, cancellationToken))
        {
            if (ids.Contains(movieId) || ids.Contains(episodeId))
                ids.UnionWith([movieId, episodeId]);
        }

        var names = rows.Where(row => ids.Contains(row.EntityId)).Select(NameKey).ToHashSet();
        return rows.FindAll(row => ids.Contains(row.EntityId) || names.Contains(NameKey(row)));

        static (GetDiagnosticItemsQueryHandler.RowSource, string) NameKey(GetDiagnosticItemsQueryHandler.RowKey row) =>
            (row.Source, row.Name.Trim().ToUpperInvariant());
    }

    private async Task AddAsync(
        List<GetDiagnosticItemsQueryHandler.RowKey> rows,
        DiagnosticIssue issue,
        CancellationToken cancellationToken)
    {
        var folderIds = rows.Where(row => row.Source == GetDiagnosticItemsQueryHandler.RowSource.ScanIssue).Select(row => row.EntityId).ToList();
        var folders = await context.ScanIssues
            .AsNoTracking()
            .Where(s => folderIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);
        context.IgnoredDiagnostics.AddRange(rows
            .Select(row => row.Source switch
            {
                GetDiagnosticItemsQueryHandler.RowSource.IndexedFile => new IgnoredDiagnostic { Issue = issue, IndexedFileId = row.EntityId },
                GetDiagnosticItemsQueryHandler.RowSource.Person => new IgnoredDiagnostic { Issue = issue, PersonId = row.EntityId },
                GetDiagnosticItemsQueryHandler.RowSource.ScanIssue => new IgnoredDiagnostic
                {
                    Issue = issue,
                    LibraryId = folders.GetValueOrDefault(row.EntityId)?.LibraryId,
                    Path = folders.GetValueOrDefault(row.EntityId)?.Path
                },
                _ => new IgnoredDiagnostic { Issue = issue, MediaId = row.EntityId }
            }));
        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task RemoveAsync(
        List<GetDiagnosticItemsQueryHandler.RowKey> rows,
        DiagnosticIssue issue,
        CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.EntityId).ToHashSet();
        var folders = (await context.ScanIssues
                .AsNoTracking()
                .Where(s => ids.Contains(s.Id))
                .Select(s => new { s.LibraryId, s.Path })
                .ToListAsync(cancellationToken))
            .Select(s => ((Guid?)s.LibraryId, (string?)s.Path))
            .ToHashSet();
        var ignored = await context.IgnoredDiagnostics.Where(i => i.Issue == issue).ToListAsync(cancellationToken);
        context.IgnoredDiagnostics.RemoveRange(ignored.Where(i =>
            (i.MediaId ?? i.PersonId ?? i.IndexedFileId) is { } id && ids.Contains(id)
            || folders.Contains((i.LibraryId, i.Path))));
        await context.SaveChangesAsync(cancellationToken);
    }
}
