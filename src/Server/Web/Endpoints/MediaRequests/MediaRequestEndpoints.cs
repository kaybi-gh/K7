using K7.Server.Application.Features.MediaRequests.Commands.ApproveMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.DeclineMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.DeleteMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.UnfollowArtist;
using K7.Server.Application.Features.MediaRequests.Commands.UpdateUserMediaRequestPolicy;
using K7.Server.Application.Features.MediaRequests.Queries.GetAdminMediaRequests;
using K7.Server.Application.Features.MediaRequests.Queries.GetMyMediaRequests;
using K7.Server.Application.Features.MediaRequests.Queries.GetUserMediaRequestPolicy;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.MediaRequests;

public class CreateMediaRequestEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/media-requests/{mediaType}/{externalId}", async (
            MediaType mediaType,
            string externalId,
            [FromBody] MediaRequestOptions? options,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new CreateMediaRequestCommand(mediaType, externalId, options), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetMyMediaRequestsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/me/media-requests", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetMyMediaRequestsQuery(), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class DeleteMediaRequestEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/media-requests/{id:guid}", async (
            Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new DeleteMediaRequestCommand(id), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class UnfollowArtistEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/media-requests/{id:guid}/follow", async (
            Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UnfollowArtistCommand(id), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetAdminMediaRequestsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/admin/media-requests", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetAdminMediaRequestsQuery(), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class ApproveMediaRequestEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/admin/media-requests/{id:guid}/approve", async (
            Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new ApproveMediaRequestCommand(id), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class DeclineMediaRequestEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/admin/media-requests/{id:guid}/decline", async (
            Guid id,
            [FromBody] DeclineMediaRequestRequest? body,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new DeclineMediaRequestCommand(id, body?.Reason), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetUserMediaRequestPolicyEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/admin/media-requests/users/{userId:guid}", async (
            Guid userId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetUserMediaRequestPolicyQuery(userId), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class UpdateUserMediaRequestPolicyEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/admin/media-requests/users/{userId:guid}", async (
            Guid userId,
            [FromBody] UserMediaRequestPolicyDto policy,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdateUserMediaRequestPolicyCommand(userId, policy), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
