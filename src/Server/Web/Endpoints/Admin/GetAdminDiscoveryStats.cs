using K7.Server.Application.Features.Stats.Queries.GetDiscoveryStats;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Admin;

public class GetAdminDiscoveryStats : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/admin/stats/discovery", async (
            [FromServices] ISender sender,
            [FromQuery] string period = "month",
            [FromQuery] Guid? userId = null,
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            CancellationToken cancellationToken = default) =>
        {
            return await sender.Send(new GetDiscoveryStatsQuery(period, userId, GlobalStats: true, from, to), cancellationToken);
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
