using K7.Server.Application.Features.Playlists.Commands.SetPlaylistOrder;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Playlists;

public class SetPlaylistOrder : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();

        endpointRouteBuilder.MapPut("/api/playlists/{playlistId}/items/order", async ([FromServices] ISender sender, Guid playlistId, [FromBody] SetPlaylistOrderRequest request, CancellationToken cancellationToken) =>
        {
            await sender.Send(new SetPlaylistOrderCommand
            {
                PlaylistId = playlistId,
                ItemIds = request.ItemIds
            }, cancellationToken);

            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(type.Namespace!.Split('.').Last());
    }
}
