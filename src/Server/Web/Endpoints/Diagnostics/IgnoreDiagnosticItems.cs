using K7.Server.Application.Features.Diagnostics.Commands.IgnoreDiagnosticItems;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Diagnostics;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Diagnostics;

public class IgnoreDiagnosticItems : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/diagnostics/ignore", async (
            [FromServices] ISender sender,
            [FromBody] IgnoreDiagnosticItemsRequest request,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new IgnoreDiagnosticItemsCommand
            {
                Issue = request.Issue,
                EntityIds = request.EntityIds,
                LibraryId = request.LibraryId,
                Search = request.Search,
                Ignored = request.Ignored
            }, cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
