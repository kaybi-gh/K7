using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.CardPages.Commands.DeleteDefaultCardPageLayout;

[Authorize(Roles = Roles.Administrator)]
public record DeleteDefaultCardPageLayoutCommand(CardPage Page) : IRequest;

public class DeleteDefaultCardPageLayoutCommandHandler(IServerSettingsService serverSettingsService)
    : IRequestHandler<DeleteDefaultCardPageLayoutCommand>
{
    public async Task Handle(DeleteDefaultCardPageLayoutCommand request, CancellationToken cancellationToken) =>
        await serverSettingsService.RemoveAsync(CardPageLayouts.ServerKey(request.Page), cancellationToken);
}
