using K7.Server.Application.Features.Recommendations.Queries.GetMyTasteProfile;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Users;

public class GetMyTasteProfile : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/me/taste-profile", async (
            [FromServices] ISender sender,
            [FromQuery] int? maxPerKind,
            CancellationToken cancellationToken) =>
        {
            var query = maxPerKind.HasValue
                ? new GetMyTasteProfileQuery { MaxPerKind = maxPerKind.Value }
                : new GetMyTasteProfileQuery();
            return Results.Ok(await sender.Send(query, cancellationToken));
        })
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
