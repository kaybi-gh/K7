using K7.Server.Application.Features.MediaIssues.Commands.CancelMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.CreateMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.DeleteMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.DismissMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.ReopenMediaIssue;
using K7.Server.Application.Features.MediaIssues.Commands.ResolveMediaIssue;
using K7.Server.Application.Features.MediaIssues.Queries.GetAdminMediaIssues;
using K7.Server.Application.Features.MediaIssues.Queries.GetMyMediaIssues;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.MediaIssues;

public class CreateMediaIssueEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/media-issues", async (
            [FromBody] CreateMediaIssueRequest body,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(
                new CreateMediaIssueCommand(
                    body.MediaId,
                    body.Category,
                    body.Problem,
                    body.TrackIndex,
                    body.TrackLabel,
                    body.Comment,
                    body.ClientReportId),
                cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class CancelMediaIssueEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/media-issues/{id:guid}", async (
            Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new CancelMediaIssueCommand(id), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetMyMediaIssuesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/me/media-issues", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetMyMediaIssuesQuery(), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetAdminMediaIssuesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/admin/media-issues", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetAdminMediaIssuesQuery(), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class ResolveMediaIssueEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/admin/media-issues/{id:guid}/resolve", async (
            Guid id,
            [FromBody] CloseMediaIssueRequest? body,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new ResolveMediaIssueCommand(id, body?.Note), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class DismissMediaIssueEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/admin/media-issues/{id:guid}/dismiss", async (
            Guid id,
            [FromBody] CloseMediaIssueRequest? body,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new DismissMediaIssueCommand(id, body?.Note), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class ReopenMediaIssueEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/admin/media-issues/{id:guid}/reopen", async (
            Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new ReopenMediaIssueCommand(id), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class DeleteMediaIssueEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/admin/media-issues/{id:guid}", async (
            Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new DeleteMediaIssueCommand(id), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
