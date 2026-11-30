using K7.Server.Application.Features.IndexedFiles.Queries.GetHlsStream;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.IndexedFiles;

public class GetHlsVideoStreamIndex : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        string groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapMethods($"/api/indexed-files/{GetHlsVideoStreamIndexQueryUriBuilder.Route}", ["GET", "HEAD"], async (
            [FromServices] ISender sender, 
            [FromRoute] Guid id, 
            [FromRoute] string quality,
            [FromQuery] Guid streamSessionId,
            [FromQuery] string? TranscodingVideoCodec,
            [FromQuery] int? SubtitleBurnInStreamIndex,
            [FromQuery] double? startSeconds,
            [FromQuery] string? Remux) =>
        {
            return (await sender.Send(new GetHlsVideoStreamIndexQuery(
                id, 
                quality,
                streamSessionId,
                TranscodingVideoCodec,
                SubtitleBurnInStreamIndex,
                startSeconds is > 0 ? startSeconds : null,
                Remux == "1"))).ToIResult();
        })
        .RequireAuthorization(Policies.StreamAccess)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
