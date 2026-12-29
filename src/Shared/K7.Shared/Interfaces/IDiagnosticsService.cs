using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Requests;

namespace K7.Shared.Interfaces;

public interface IDiagnosticsService
{
    Task<List<LibraryHealthSummaryDto>> GetDiagnosticsSummaryAsync(CancellationToken cancellationToken = default);
    Task<PaginatedListDto<DiagnosticItemDto>> GetDiagnosticItemsAsync(Guid? libraryId = null, DiagnosticEntityType? entityType = null, DiagnosticIssue? issue = null, IReadOnlyCollection<DiagnosticIssue>? issues = null, int pageNumber = 1, int pageSize = 20, DiagnosticSeverity? severity = null, string? search = null, bool ignored = false, CancellationToken cancellationToken = default);
    Task<int> FixDiagnosticItemsAsync(IReadOnlyList<Guid> entityIds, DiagnosticFixAction action, Guid? keepEntityId = null, CancellationToken cancellationToken = default);
    /// <summary>What is fine and what is not, each element once. Null from a server that predates it.</summary>
    Task<DiagnosticsStateDto?> GetDiagnosticsStateAsync(Guid? libraryId = null, CancellationToken cancellationToken = default);

    /// <summary>The entries that share a provider id, group by group.</summary>
    Task<DuplicateGroupsDto> GetDuplicateGroupsAsync(Guid? libraryId = null, CancellationToken cancellationToken = default);
    Task<int> QueueDiagnosticFixesAsync(DiagnosticIssue issue, Guid? libraryId = null, CancellationToken cancellationToken = default);
    /// <summary>Takes lines out of the lists for good, or puts them back. Answers how many.</summary>
    Task<int> IgnoreDiagnosticItemsAsync(IgnoreDiagnosticItemsRequest request, CancellationToken cancellationToken = default);
    Task<string?> GetDiagnosticRedactionKeyAsync(CancellationToken cancellationToken = default);
    Task<byte[]> SubmitDiagnosticReportAsync(ClientDiagnosticReportPayload payload, CancellationToken cancellationToken = default);

    /// <summary>Sends a report the server keeps, and answers its id instead of the archive.</summary>
    Task<Guid> StoreDiagnosticReportAsync(ClientDiagnosticReportPayload payload, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ClientDiagnosticReportListItemDto>> ListDiagnosticReportsAsync(CancellationToken cancellationToken = default);

    /// <summary>One page of the reports. See <see cref="PaginatedListDto{T}.FilteredByServer"/> for older servers.</summary>
    Task<PaginatedListDto<ClientDiagnosticReportListItemDto>> GetDiagnosticReportsPageAsync(ClientDiagnosticReportsPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>What the reports can be filtered on. Null from a server that predates the filters.</summary>
    Task<ClientDiagnosticReportFiltersDto?> GetDiagnosticReportFiltersAsync(CancellationToken cancellationToken = default);
    Task<byte[]> DownloadDiagnosticReportAsync(Guid id, CancellationToken cancellationToken = default);
    Task DeleteDiagnosticReportAsync(Guid id, CancellationToken cancellationToken = default);
    Task<byte[]> DownloadServerDiagnosticReportAsync(CancellationToken cancellationToken = default);
}
