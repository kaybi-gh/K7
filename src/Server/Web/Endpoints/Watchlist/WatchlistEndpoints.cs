using K7.Server.Application.Features.Watchlist.Commands.AddWatchlistItem;
using K7.Server.Application.Features.Watchlist.Commands.RemoveWatchlistItem;
using K7.Server.Application.Features.Watchlist.Queries.GetMyWatchlist;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Watchlist;

public class GetMyWatchlistEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/me/watchlist", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetMyWatchlistQuery(), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class AddWatchlistItemEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/users/me/watchlist/{mediaType}/{externalId}", async (
            MediaType mediaType,
            string externalId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new AddWatchlistItemCommand(mediaType, externalId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class RemoveWatchlistItemEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/users/me/watchlist/{mediaType}/{externalId}", async (
            MediaType mediaType,
            string externalId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new RemoveWatchlistItemCommand(mediaType, externalId), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
