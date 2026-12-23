using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Settings;

namespace K7.Server.Application.Features.GeneralPreferences.Commands.DeleteUserGeneralPreferences;

[Authorize]
public record DeleteUserGeneralPreferencesCommand : IRequest;

public class DeleteUserGeneralPreferencesCommandHandler(
    IUserSettingsService userSettingsService,
    IUser currentUser,
    IUserCardPagesNotifier cardPagesNotifier)
    : IRequestHandler<DeleteUserGeneralPreferencesCommand>
{
    public async Task Handle(DeleteUserGeneralPreferencesCommand request, CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        await userSettingsService.RemoveAsync(userId, UserSettingKeys.GeneralPreferences, cancellationToken);

        // What a click on a category opens belongs to the page of cards.
        if (currentUser.IdentityId is { } identityId)
            await cardPagesNotifier.NotifyCardPagesUpdatedAsync(identityId, cancellationToken);
    }
}
