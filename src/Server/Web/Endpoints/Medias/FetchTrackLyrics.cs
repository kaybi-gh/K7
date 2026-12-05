using K7.Server.Application.Features.Medias.Commands.FetchTrackLyrics;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Medias;

public class FetchTrackLyrics : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/medias/{id:guid}/lyrics", async (
            [FromServices] ISender sender,
            Guid id,
            CancellationToken cancellationToken) =>
        {
            var lyrics = await sender.Send(
                new FetchTrackLyricsCommand { MediaId = id, EnforceUserAccess = true },
                cancellationToken);
            return Results.Ok(lyrics);
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
