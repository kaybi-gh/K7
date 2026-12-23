using K7.Server.Application.Features.CardPages.Commands.UpdateUserCardPageLayout;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Users;

public class UpdateUserCardPageLayout : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/users/me/preferences/card-pages/{page}", async (
            [FromRoute] CardPage page,
            [FromBody] CardPageLayoutDto layout,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdateUserCardPageLayoutCommand { Page = page, Layout = layout }, cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
