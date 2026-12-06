using K7.Server.Application.Features.Medias.Queries.GetMediaSuggestions;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Medias;

public class GetMediaSuggestions : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/medias/{id}/suggestions", async (
            [FromServices] ISender sender,
            Guid id,
            [FromQuery] bool? similar,
            [FromQuery] bool? samePerson,
            CancellationToken cancellationToken) =>
        {
            var result = await sender.Send(
                new GetMediaSuggestionsQuery
                {
                    MediaId = id,
                    IncludeSimilar = similar ?? true,
                    IncludeSamePerson = samePerson ?? true
                },
                cancellationToken);
            return Results.Ok(result);
        })
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
