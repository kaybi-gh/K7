using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.CardPages.Commands.DeleteUserCardPageLayout;

[Authorize]
public record DeleteUserCardPageLayoutCommand(CardPage Page) : IRequest;

public class DeleteUserCardPageLayoutCommandHandler(
    IUserSettingsService userSettingsService,
    IUser currentUser,
    IUserCardPagesNotifier cardPagesNotifier)
    : IRequestHandler<DeleteUserCardPageLayoutCommand>
{
    public async Task Handle(DeleteUserCardPageLayoutCommand request, CancellationToken cancellationToken)
    {
        await userSettingsService.RemoveAsync(Guard.Against.Null(currentUser.Id), CardPageLayouts.UserKey(request.Page), cancellationToken);

        if (currentUser.IdentityId is { } identityId)
            await cardPagesNotifier.NotifyCardPagesUpdatedAsync(identityId, cancellationToken);
    }
}
