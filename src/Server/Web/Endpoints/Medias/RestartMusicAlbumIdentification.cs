using K7.Server.Application.Features.Medias.Commands.RestartMusicAlbumIdentification;
using K7.Server.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Medias;

public class RestartMusicAlbumIdentification : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        string groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/medias/{id}/identification/restart", async (
            [FromServices] ISender sender,
            Guid id,
            CancellationToken cancellationToken) =>
        {
            var queued = await sender.Send(new RestartMusicAlbumIdentificationCommand(id), cancellationToken);
            return Results.Ok(queued);
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
