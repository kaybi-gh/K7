using K7.Shared.Constants;

namespace K7.Server.Application.Features.UserSettings.Commands.ReleaseInterfaceSettings;

public class ReleaseInterfaceSettingsCommandValidator : AbstractValidator<ReleaseInterfaceSettingsCommand>
{
    public ReleaseInterfaceSettingsCommandValidator()
    {
        RuleFor(command => command.Patch.Values)
            .Empty()
            .WithMessage("Interface settings are saved by their own endpoints.");

        RuleForEach(command => command.Patch.FollowServer)
            .Must(name => InterfaceSettingNames.All.Contains(name))
            .WithMessage("Unknown setting.");
    }
}
