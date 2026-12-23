using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Server.Application.Features.CardPages.Commands.UpdateDefaultCardPageLayout;

[Authorize(Roles = Roles.Administrator)]
public record UpdateDefaultCardPageLayoutCommand : IRequest
{
    public required CardPage Page { get; init; }

    public required CardPageLayoutDto Layout { get; init; }
}

public class UpdateDefaultCardPageLayoutCommandHandler(IServerSettingsService serverSettingsService)
    : IRequestHandler<UpdateDefaultCardPageLayoutCommand>
{
    public async Task Handle(UpdateDefaultCardPageLayoutCommand request, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(request.Layout);
        await serverSettingsService.SetAsync(CardPageLayouts.ServerKey(request.Page), json, cancellationToken);
    }
}
