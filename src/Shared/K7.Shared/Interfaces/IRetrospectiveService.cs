using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;

namespace K7.Shared.Interfaces;

/// <summary>The retrospective of the signed-in user and the public links that show it.</summary>
public interface IRetrospectiveService
{
    Task<RetrospectiveAvailabilityDto> GetRetrospectiveAvailabilityAsync(CancellationToken cancellationToken = default);

    /// <summary>Null when the server has no retrospective for this user.</summary>
    Task<RetrospectiveDto?> GetMyRetrospectiveAsync(int year, string? timeZoneId = null, CancellationToken cancellationToken = default);

    /// <summary>Tells the server which time zone the user lives in: shared views are read in it.</summary>
    Task SetMyTimeZoneAsync(string timeZoneId, CancellationToken cancellationToken = default);

    Task<List<RetrospectiveLinkDto>> GetRetrospectiveLinksAsync(bool all = false, CancellationToken cancellationToken = default);

    /// <summary>The token is only given here: the server keeps a hash of it.</summary>
    /// <summary>
    /// Administrators only: one page of the links of every user. See
    /// <see cref="PaginatedListDto{T}.FilteredByServer"/> for older servers.
    /// </summary>
    Task<PaginatedListDto<RetrospectiveLinkDto>> GetRetrospectiveLinksPageAsync(RetrospectiveLinksPageRequest request, int pageNumber, int pageSize, CancellationToken cancellationToken = default);

    Task<RetrospectiveLinkCreatedDto> CreateRetrospectiveLinkAsync(CreateRetrospectiveLinkRequest request, CancellationToken cancellationToken = default);

    Task RevokeRetrospectiveLinkAsync(Guid linkId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives a link a new address and closes the old one: the only way to read the address
    /// of a link again, as the server never kept it.
    /// </summary>
    Task<RetrospectiveLinkCreatedDto> RegenerateRetrospectiveLinkAsync(Guid linkId, CancellationToken cancellationToken = default);
}
