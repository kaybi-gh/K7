using K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Users;

public class GetSettingOverrides : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/me/preferences/overrides", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetSettingOverridesQuery(), cancellationToken)))
        .Produces<IReadOnlyList<SettingOverrideDto>>()
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
