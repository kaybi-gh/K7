using K7.Server.Application.Features.CardPages.Commands.UpdateDefaultCardPageLayout;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Admin;

public class UpdateServerCardPageLayout : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/server/preferences/card-pages/{page}", async (
            [FromRoute] CardPage page,
            [FromBody] CardPageLayoutDto layout,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdateDefaultCardPageLayoutCommand { Page = page, Layout = layout }, cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
