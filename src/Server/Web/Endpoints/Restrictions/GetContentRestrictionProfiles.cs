using K7.Server.Application.Common.Mappings;
using K7.Server.Application.Features.Restrictions.Queries.GetContentRestrictionProfiles;
using K7.Server.Application.Features.Restrictions.Queries.GetContentRestrictionProfilesPage;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Restrictions;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Restrictions;

public class GetContentRestrictionProfiles : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        string groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/restriction-profiles", async (
            [FromServices] ISender sender,
            [FromQuery] Guid? id,
            [FromQuery] bool? inUse,
            [FromQuery] string? search,
            [FromQuery] int? pageNumber,
            [FromQuery] int? pageSize,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            if (PagedArray.IsAsked(pageNumber, pageSize))
            {
                var page = await sender.Send(new GetContentRestrictionProfilesPageQuery
                {
                    Id = id,
                    InUse = inUse,
                    Search = search,
                    PageNumber = pageNumber ?? 1,
                    PageSize = pageSize ?? PagedArray.DefaultPageSize
                }, cancellationToken);
                return PagedArray.Ok(response, page.WithItems([.. page.Items.Select(p => p.ToContentRestrictionProfileDto())]));
            }

            var profiles = await sender.Send(new GetContentRestrictionProfilesQuery(), cancellationToken);
            return Results.Ok(profiles.Select(p => p.ToContentRestrictionProfileDto()));
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
