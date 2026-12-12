using K7.Server.Application.Features.Medias.Commands.SetEpisodeMetadataSource;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Medias;

public class SetEpisodeMetadataSource : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/medias/{id}/metadata-source", async (
            [FromServices] ISender sender,
            Guid id,
            [FromBody] SetEpisodeMetadataSourceRequest request,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(
                new SetEpisodeMetadataSourceCommand(id, request.ProviderName, request.SeasonNumber, request.EpisodeNumber),
                cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
