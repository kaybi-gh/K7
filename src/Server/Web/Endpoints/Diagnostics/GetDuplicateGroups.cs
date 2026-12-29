using K7.Server.Application.Features.Diagnostics.Queries.GetDuplicateGroups;
using K7.Server.Domain.Constants;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Diagnostics;

public class GetDuplicateGroups : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/diagnostics/duplicates", async (
            [FromServices] ISender sender,
            [FromQuery] Guid? libraryId,
            CancellationToken cancellationToken) =>
            await sender.Send(new GetDuplicateGroupsQuery { LibraryId = libraryId }, cancellationToken))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
