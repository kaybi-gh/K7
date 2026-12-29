using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Commands.UploadDiscoveryCardPicture;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryCard;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryCard;

/// <summary>Null puts the picture, the color or the text back to the automatic one.</summary>
[Authorize(Roles = Roles.Administrator)]
public record UpdateDiscoveryCardCommand(Guid? PictureId, string? Color, string? Description = null) : IRequest;

public class UpdateDiscoveryCardCommandHandler(
    IApplicationDbContext context,
    IServerSettingsService serverSettingsService,
    ICoverPictureUploadService coverUpload)
    : IRequestHandler<UpdateDiscoveryCardCommand>
{
    public async Task Handle(UpdateDiscoveryCardCommand request, CancellationToken cancellationToken)
    {
        if (request.PictureId is { } pictureId
            && !await context.MetadataPictures.AnyAsync(picture => picture.Id == pictureId, cancellationToken))
            throw new NotFoundException(pictureId.ToString(), nameof(request.PictureId));

        var previous = GetDiscoveryCardQueryHandler.Parse(
            await serverSettingsService.GetAsync(ServerSettingKeys.DiscoveryCard, cancellationToken));
        var description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();

        if (request is { PictureId: null, Color: null } && description is null)
        {
            await serverSettingsService.RemoveAsync(ServerSettingKeys.DiscoveryCard, cancellationToken);
        }
        else
        {
            var json = JsonSerializer.Serialize(new UpdateDiscoveryCardRequest
            {
                PictureId = request.PictureId,
                Color = request.Color,
                Description = description
            });
            await serverSettingsService.SetAsync(ServerSettingKeys.DiscoveryCard, json, cancellationToken);
        }

        if (previous?.PictureId is { } previousId && previousId != request.PictureId)
            await RemoveUploadAsync(previousId, cancellationToken);
    }

    // Only a picture imported for this card: one taken from a title stays with its title.
    private async Task RemoveUploadAsync(Guid pictureId, CancellationToken cancellationToken)
    {
        var picture = await context.MetadataPictures
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(p => p.Id == pictureId, cancellationToken);
        if (picture is null || !DiscoveryCardPictures.IsUpload(picture))
            return;

        coverUpload.RemoveExistingCover(picture, DiscoveryCardPictures.Folder, picture.Id);
        await context.SaveChangesAsync(cancellationToken);
    }
}
