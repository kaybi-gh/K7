using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Settings;

namespace K7.Server.Application.Features.MediaRequests.Commands.MarkMyMediaRequestsSeen;

/// <summary>
/// The account opened "My requests": what happened to its requests until now is no longer news
/// (<see cref="Services.MediaRequestNews"/>). Stored with the account, so the count clears on
/// every device.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record MarkMyMediaRequestsSeenCommand : IRequest;

public class MarkMyMediaRequestsSeenCommandHandler(
    IUser currentUser,
    IUserSettingsService userSettings,
    TimeProvider timeProvider)
    : IRequestHandler<MarkMyMediaRequestsSeenCommand>
{
    public async Task Handle(MarkMyMediaRequestsSeenCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        await userSettings.SetAsync<DateTimeOffset?>(
            userId, UserSettingKeys.MediaRequestsSeenAt, timeProvider.GetUtcNow(), cancellationToken);
    }
}
