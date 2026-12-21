using K7.Server.Application.Features.UserSettings.Queries.GetUserSettingOverrides;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Users;

public class GetUserSettingOverrides : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/{id:guid}/preferences/overrides", async (
            [FromRoute] Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetUserSettingOverridesQuery(id), cancellationToken)))
        .Produces<IReadOnlyList<SettingOverrideDto>>()
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
