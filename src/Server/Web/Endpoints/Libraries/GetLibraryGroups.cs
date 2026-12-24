using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.LibraryGroups.Queries.GetLibraryGroups;
using K7.Server.Application.Features.LibraryGroups.Queries.GetLibraryGroupsPage;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Libraries;

public class GetLibraryGroups : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        string groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/library-groups", async (
            [FromServices] ISender sender,
            [FromQuery] Guid? id,
            [FromQuery] LibraryMediaType? mediaType,
            [FromQuery] string? search,
            [FromQuery] int? pageNumber,
            [FromQuery] int? pageSize,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            if (PagedArray.IsAsked(pageNumber, pageSize))
            {
                var page = await sender.Send(new GetLibraryGroupsPageQuery
                {
                    Id = id,
                    MediaType = mediaType,
                    Search = search,
                    PageNumber = pageNumber ?? 1,
                    PageSize = pageSize ?? PagedArray.DefaultPageSize
                }, cancellationToken);
                return PagedArray.Ok(response, page);
            }

            var groups = await sender.Send(new GetLibraryGroupsQuery(), cancellationToken);
            return Results.Ok(groups.Select(g => g.ToLibraryGroupDto()));
        })
        .Produces<IEnumerable<LibraryGroupDto>>()
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
