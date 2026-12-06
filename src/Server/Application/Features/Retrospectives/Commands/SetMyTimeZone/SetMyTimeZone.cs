using FluentValidation.Results;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Settings;

namespace K7.Server.Application.Features.Retrospectives.Commands.SetMyTimeZone;

/// <summary>
/// Records the time zone the signed-in user lives in, as their client sees it. It dates the
/// retrospective others read, for which no client of the owner is there to tell.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record SetMyTimeZoneCommand(string TimeZoneId) : IRequest;

public class SetMyTimeZoneCommandHandler(IUser currentUser, IUserSettingsService userSettings)
    : IRequestHandler<SetMyTimeZoneCommand>
{
    public async Task Handle(SetMyTimeZoneCommand request, CancellationToken cancellationToken)
    {
        var userId = await currentUser.GetIdAsync(cancellationToken);
        if (userId is not { } id)
            throw new UnauthorizedAccessException();

        if (string.IsNullOrWhiteSpace(request.TimeZoneId)
            || !TimeZoneInfo.TryFindSystemTimeZoneById(request.TimeZoneId.Trim(), out var zone))
            throw new ValidationException([new ValidationFailure(nameof(request.TimeZoneId), "Unknown time zone.")]);

        await userSettings.SetAsync(id, UserSettingKeys.TimeZone, zone.Id, cancellationToken);
    }
}
