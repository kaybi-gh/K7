using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Requests;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// The filters and the sort of the reports, for a server without paging. Same rules as
/// <c>GetClientDiagnosticReportsPageQueryHandler</c>: change both together.
/// </summary>
public static class DiagnosticReportListFilter
{
    // Such a server sends neither the ids nor the choices of the filters on them: the page hides both.
    public static IReadOnlyList<ClientDiagnosticReportListItemDto> Apply(
        IEnumerable<ClientDiagnosticReportListItemDto> reports, ClientDiagnosticReportsPageRequest request)
    {
        var search = request.Search?.Trim();
        var kept = reports.Where(r => string.IsNullOrEmpty(search)
            || Contains(r.UserName, search)
            || Contains(r.DeviceName, search)
            || Contains(r.ClientVersion, search)
            || Contains(r.Platform, search));

        return request.Sort switch
        {
            ClientDiagnosticReportsOrderingOption.CreatedAsc => [.. kept.OrderBy(r => r.CreatedAt)],
            ClientDiagnosticReportsOrderingOption.SizeDesc =>
                [.. kept.OrderByDescending(r => r.SizeBytes).ThenByDescending(r => r.CreatedAt)],
            _ => [.. kept.OrderByDescending(r => r.CreatedAt)]
        };
    }

    private static bool Contains(string? value, string search) =>
        value is not null && value.Contains(search, StringComparison.OrdinalIgnoreCase);
}
