using K7.Server.Application.Features.Devices.Commands.EnsureOpenSubsonicDevice;

namespace K7.Server.Application.Features.Devices.Commands.CreateDevice;

public class CreateDeviceCommandValidator : AbstractValidator<CreateDeviceCommand>
{
    public const string ReservedUniqueIdMessage = "This device unique id is reserved.";

    public CreateDeviceCommandValidator()
    {
        RuleFor(x => x.CreateDeviceRequest.DeviceUniqueId)
            .Must(id => !EnsureOpenSubsonicDeviceCommandHandler.IsOpenSubsonicUniqueId(id))
            .WithMessage(ReservedUniqueIdMessage);
    }
}
