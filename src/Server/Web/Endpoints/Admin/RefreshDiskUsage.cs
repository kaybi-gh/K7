using K7.Server.Application.Features.Admin.Commands.RefreshDiskUsage;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Admin;

public class RefreshDiskUsage : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/admin/disk-usage/refresh", async ([FromServices] ISender sender, CancellationToken cancellationToken) =>
        {
            await sender.Send(new RefreshDiskUsageCommand(), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
