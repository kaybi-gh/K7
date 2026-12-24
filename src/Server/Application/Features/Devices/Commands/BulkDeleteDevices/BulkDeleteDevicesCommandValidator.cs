namespace K7.Server.Application.Features.Devices.Commands.BulkDeleteDevices;

public class BulkDeleteDevicesCommandValidator : AbstractValidator<BulkDeleteDevicesCommand>
{
    public const int MaxIds = 500;

    public BulkDeleteDevicesCommandValidator()
    {
        RuleFor(x => x.Ids).NotEmpty();
        RuleFor(x => x.Ids.Count).LessThanOrEqualTo(MaxIds).When(x => x.Ids is not null);
    }
}
