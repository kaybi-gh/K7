using System.Text.Json;
using K7.Server.Application.Features.MediaRequests.Commands.NotifyMediaImported;
using K7.Server.Application.Features.MediaRequests.Queries.GetArrConnectionOptions;
using K7.Server.Application.Features.MediaRequests.Services.Arr;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.MediaRequests;

public class GetArrConnectionOptionsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        // POST: the API key travels in the body, never in the address.
        endpointRouteBuilder.MapPost("/api/admin/discovery/arr-options", async (
            [FromBody] ArrConnectionRequest body,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetArrConnectionOptionsQuery(body.BaseUrl, body.ApiKey, body.Kind, body.ServiceId), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

/// <summary>
/// Target of the "On Import" webhook of Radarr, Sonarr and Lidarr, called with an administrator API key
/// in the X-Api-Key header. Both services send their own payload: only the imported paths are
/// read, and every other event is accepted and ignored so their connection test passes.
/// </summary>
public class NotifyMediaImportedEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/media-requests/import-notifications", async (
            [FromBody] JsonElement body,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            var paths = ArrImportPayload.ReadImportedPaths(body);
            var queued = paths.Count == 0
                ? 0
                : await sender.Send(new NotifyMediaImportedCommand(paths), cancellationToken);
            return Results.Ok(new { queued });
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
