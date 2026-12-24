using K7.Server.Application.Features.Retrospectives.Commands.CreateRetrospectiveLink;
using K7.Server.Application.Features.Retrospectives.Commands.OpenRetrospectiveLink;
using K7.Server.Application.Features.Retrospectives.Commands.RegenerateRetrospectiveLink;
using K7.Server.Application.Features.Retrospectives.Commands.RevokeRetrospectiveLink;
using K7.Server.Application.Features.Retrospectives.Commands.SetMyTimeZone;
using K7.Server.Application.Features.Retrospectives.Queries.GetMyRetrospective;
using K7.Server.Application.Features.Retrospectives.Queries.GetRetrospectiveAvailability;
using K7.Server.Application.Features.Retrospectives.Queries.GetRetrospectiveLinks;
using K7.Server.Application.Features.Retrospectives.Queries.GetRetrospectiveLinksPage;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Server.Web.Infrastructure;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Retrospectives;

/// <summary>
/// Retrospectives of the signed-in user, their public links, and the anonymous opening of a
/// link. Like public shares, a link token travels in the body, never in the URL.
/// </summary>
public class RetrospectiveEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/retrospectives/availability", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetRetrospectiveAvailabilityQuery(), cancellationToken)))
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName("GetRetrospectiveAvailability")
        .WithTags(groupName);

        endpointRouteBuilder.MapGet("/api/retrospectives/me", async (
            [FromServices] ISender sender,
            [FromQuery] int? year,
            [FromQuery] DateOnly? from,
            [FromQuery] DateOnly? to,
            [FromQuery] string? timeZone,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(
                new GetMyRetrospectiveQuery { Year = year, From = from, To = to, TimeZoneId = timeZone },
                cancellationToken);
            return Results.Ok(result);
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName("GetMyRetrospective")
        .WithTags(groupName);

        endpointRouteBuilder.MapPut("/api/users/me/time-zone", async (
            [FromBody] UpdateTimeZoneRequest request,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new SetMyTimeZoneCommand(request.TimeZoneId), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName("SetMyTimeZone")
        .WithTags(groupName);

        endpointRouteBuilder.MapGet("/api/retrospectives/links", async (
            [FromServices] ISender sender,
            [FromQuery] bool? all,
            [FromQuery] Guid? id,
            [FromQuery] Guid? userId,
            [FromQuery] RetrospectiveLinkStatus? status,
            [FromQuery] string? search,
            [FromQuery] RetrospectiveLinksOrderingOption? sort,
            [FromQuery] int? pageNumber,
            [FromQuery] int? pageSize,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            // Only the list of every user grows: nobody pages through their own links.
            if (all == true && PagedArray.IsAsked(pageNumber, pageSize))
            {
                return PagedArray.Ok(response, await sender.Send(
                    new GetRetrospectiveLinksPageQuery
                    {
                        Id = id,
                        UserId = userId,
                        Status = status,
                        Search = search,
                        Sort = sort ?? default,
                        PageNumber = pageNumber ?? 1,
                        PageSize = pageSize ?? PagedArray.DefaultPageSize
                    },
                    cancellationToken));
            }

            return Results.Ok(await sender.Send(new GetRetrospectiveLinksQuery(all ?? false), cancellationToken));
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName("GetRetrospectiveLinks")
        .WithTags(groupName);

        endpointRouteBuilder.MapPost("/api/retrospectives/links", async (
            [FromBody] CreateRetrospectiveLinkRequest request,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(
                new CreateRetrospectiveLinkCommand
                {
                    From = request.From,
                    To = request.To,
                    TimeZoneId = request.TimeZoneId,
                    ExpiresAt = request.ExpiresAt
                },
                cancellationToken);
            return Results.Ok(result);
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName("CreateRetrospectiveLink")
        .WithTags(groupName);

        endpointRouteBuilder.MapPost("/api/retrospectives/links/{linkId:guid}/revoke", async (
            Guid linkId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new RevokeRetrospectiveLinkCommand(linkId), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName("RevokeRetrospectiveLink")
        .WithTags(groupName);

        endpointRouteBuilder.MapPost("/api/retrospectives/links/{linkId:guid}/regenerate", async (
            Guid linkId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new RegenerateRetrospectiveLinkCommand(linkId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName("RegenerateRetrospectiveLink")
        .WithTags(groupName);

        endpointRouteBuilder.MapPost("/api/public/retrospectives/open", async (
            [FromBody] OpenRetrospectiveLinkRequest request,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new OpenRetrospectiveLinkCommand(request.Token), cancellationToken)))
        .AllowAnonymous()
        .RequireRateLimiting(RateLimitingExtensions.ShareOpenPolicy)
        .WithName("OpenPublicRetrospective")
        .WithTags(groupName);
    }
}
