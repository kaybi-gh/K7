using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.Libraries.Queries.GetLibraries;
using K7.Server.Application.Features.Libraries.Queries.GetLibrariesPage;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Libraries;

public class GetLibraries : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        string groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/libraries", async (
            [FromServices] ISender sender,
            [FromQuery] Guid? id,
            [FromQuery] LibraryMediaType? mediaType,
            [FromQuery] bool? isRemote,
            [FromQuery] string? search,
            [FromQuery] int? pageNumber,
            [FromQuery] int? pageSize,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            if (PagedArray.IsAsked(pageNumber, pageSize))
            {
                var page = await sender.Send(new GetLibrariesPageQuery
                {
                    Id = id,
                    MediaType = mediaType,
                    IsRemote = isRemote,
                    Search = search,
                    PageNumber = pageNumber ?? 1,
                    PageSize = pageSize ?? PagedArray.DefaultPageSize
                }, cancellationToken);
                return PagedArray.Ok(response, page.WithItems([.. page.Items.Select(l => l.ToLibraryDto())]));
            }

            var libraries = await sender.Send(new GetLibrariesQuery(), cancellationToken);
            return Results.Ok(libraries.Select(l => l.ToLibraryDto()));
        })
        .Produces<IEnumerable<LibraryDto>>()
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
