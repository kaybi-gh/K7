using K7.Server.Application.Features.Medias.Queries.GetEpisodeMetadataSource;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Medias;

public class GetEpisodeMetadataSource : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/medias/{id}/metadata-source", async (
            [FromServices] ISender sender,
            Guid id,
            [FromQuery] string? provider,
            [FromQuery] int? season,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetEpisodeMetadataSourceQuery(id, provider, season), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
