using K7.Server.Application.Features.UserSettings.Commands.PatchUserSettings;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Users;

public class PatchUserSettings : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPatch("/api/users/me/preferences/{section}", async (
            string section,
            [FromBody] SettingsPatchDto patch,
            [FromQuery] Guid? libraryId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(
                new PatchUserSettingsCommand { Section = section, LibraryId = libraryId, Patch = patch },
                cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
