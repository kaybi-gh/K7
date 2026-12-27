using K7.Server.Application.Features.Playlists.Commands.UpdatePlaylist;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Playlists;

public class UpdatePlaylist : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        string groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/playlists/{id}", async ([FromServices] ISender sender, Guid id, [FromBody] UpdatePlaylistRequest request, CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdatePlaylistCommand
            {
                Id = id,
                Title = request.Title,
                Description = request.Description,
                MediaType = request.MediaType,
                VisibilityScope = request.VisibilityScope
            }, cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
