using K7.Server.Application.Features.MediaRequests.Commands.UpdateLibraryDestinations;
using K7.Server.Application.Features.MediaRequests.Queries.GetDestinationProfiles;
using K7.Server.Application.Features.MediaRequests.Queries.GetRequestDestinations;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.MediaRequests;

/// <summary>Every library with where its requests go, for the administrator.</summary>
public class GetRequestDestinationsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/admin/media-requests/destinations", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetRequestDestinationsQuery(), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

/// <summary>Replaces the destinations of one type of library.</summary>
public class UpdateLibraryDestinationsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/admin/media-requests/destinations/{mediaType}", async (
            LibraryMediaType mediaType,
            [FromBody] UpdateLibraryDestinationsRequest body,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdateLibraryDestinationsCommand(mediaType, body.Destinations), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

/// <summary>The quality profiles a requester with the advanced right may choose for a library.</summary>
public class GetDestinationProfilesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/media-requests/destinations/{libraryId:guid}/profiles", async (
            Guid libraryId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetDestinationProfilesQuery(libraryId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
