using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Settings;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.AudioPlayerSettings.Commands.UpdateUserAudioPlayerSettings;

[Authorize]
public record UpdateUserAudioPlayerSettingsCommand : IRequest
{
    public required AudioPlayerSettingsDto Settings { get; init; }
}

public class UpdateUserAudioPlayerSettingsCommandHandler(IInheritedSettingsService inheritedSettings, IUser currentUser)
    : IRequestHandler<UpdateUserAudioPlayerSettingsCommand>
{
    public async Task Handle(UpdateUserAudioPlayerSettingsCommand request, CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        await inheritedSettings.ReplaceAsync(
            InheritedSettingsSections.AudioPlayer, new SettingsScope(userId), request.Settings, cancellationToken);
    }
}
