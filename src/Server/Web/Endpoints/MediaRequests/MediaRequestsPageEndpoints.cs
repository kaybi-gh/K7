using K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequestsPage;
using K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequestsPage;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.MediaRequests;

/// <summary>The filters of both request lists in the address, all optional.</summary>
public sealed record MediaRequestsPageParameters
{
    public string? Key { get; init; }
    public RequestEntryKind? Kind { get; init; }
    public MediaRequestStatus? Status { get; init; }
    public MediaIssueStatus? IssueStatus { get; init; }
    public MediaType? MediaType { get; init; }
    public Guid? RequesterId { get; init; }
    public int? PeriodDays { get; init; }
    public string? Search { get; init; }
    public MediaRequestsOrderingOption? Sort { get; init; }
    public int? PageNumber { get; init; }
    public int? PageSize { get; init; }

    public MediaRequestsPageRequest ToRequest() => new()
    {
        Key = Key,
        Kind = Kind,
        Status = Status,
        IssueStatus = IssueStatus,
        MediaType = MediaType,
        RequesterId = RequesterId,
        PeriodDays = PeriodDays,
        Search = Search,
        Sort = Sort ?? MediaRequestsOrderingOption.CreatedDesc
    };
}

/// <summary>The requests, wishes, follows and problems of every account, page by page.</summary>
public class GetAdminMediaRequestsPageEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/admin/media-requests/page", async (
            [FromServices] ISender sender,
            [AsParameters] MediaRequestsPageParameters parameters,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(
                new GetAdminMediaRequestsPageQuery
                {
                    Filter = parameters.ToRequest(),
                    PageNumber = parameters.PageNumber ?? 1,
                    PageSize = parameters.PageSize ?? PagedArray.DefaultPageSize
                },
                cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .Produces<MediaRequestsPageDto>()
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

/// <summary>The requests and the problems of the account, page by page.</summary>
public class GetMyMediaRequestsPageEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/me/media-requests/page", async (
            [FromServices] ISender sender,
            [AsParameters] MediaRequestsPageParameters parameters,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(
                new GetMyMediaRequestsPageQuery
                {
                    Filter = parameters.ToRequest(),
                    PageNumber = parameters.PageNumber ?? 1,
                    PageSize = parameters.PageSize ?? PagedArray.DefaultPageSize
                },
                cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .Produces<MediaRequestsPageDto>()
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
