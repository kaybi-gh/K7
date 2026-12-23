using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.CardPages.Commands.UpdateUserCardPageLayout;

[Authorize]
public record UpdateUserCardPageLayoutCommand : IRequest
{
    public required CardPage Page { get; init; }

    public required CardPageLayoutDto Layout { get; init; }
}

public class UpdateUserCardPageLayoutCommandHandler(
    IUserSettingsService userSettingsService,
    IUser currentUser,
    IUserCardPagesNotifier cardPagesNotifier)
    : IRequestHandler<UpdateUserCardPageLayoutCommand>
{
    public async Task Handle(UpdateUserCardPageLayoutCommand request, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(request.Layout);
        await userSettingsService.SetAsync(Guard.Against.Null(currentUser.Id), CardPageLayouts.UserKey(request.Page), json, cancellationToken);

        if (currentUser.IdentityId is { } identityId)
            await cardPagesNotifier.NotifyCardPagesUpdatedAsync(identityId, cancellationToken);
    }
}
