using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Diagnostics.Services;

/// <summary>Reads what an administrator chose to ignore, under the ids the diagnostics list.</summary>
internal static class IgnoredDiagnosticReader
{
    public static async Task<HashSet<(Guid EntityId, DiagnosticIssue Issue)>> ReadAsync(
        IApplicationDbContext context,
        CancellationToken cancellationToken)
    {
        var rows = await context.IgnoredDiagnostics
            .AsNoTracking()
            .Select(i => new { i.Issue, EntityId = i.MediaId ?? i.PersonId ?? i.IndexedFileId, i.LibraryId, i.Path })
            .ToListAsync(cancellationToken);
        var ignored = rows
            .Where(row => row.EntityId != null)
            .Select(row => (row.EntityId!.Value, row.Issue))
            .ToHashSet();

        var folders = rows.Where(row => row.Path != null).Select(row => (row.LibraryId, row.Path)).ToHashSet();
        if (folders.Count > 0)
        {
            var scanIssues = await context.ScanIssues
                .AsNoTracking()
                .Select(s => new { s.Id, s.LibraryId, s.Path })
                .ToListAsync(cancellationToken);
            ignored.UnionWith(scanIssues
                .Where(s => folders.Contains((s.LibraryId, s.Path)))
                .Select(s => (s.Id, DiagnosticIssue.InaccessiblePath)));
        }

        return ignored;
    }
}
