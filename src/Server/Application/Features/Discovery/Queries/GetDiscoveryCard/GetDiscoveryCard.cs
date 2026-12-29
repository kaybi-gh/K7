using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Services;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Queries.GetDiscoveryCard;

/// <summary>The picture, the color and the text of the Discover card of Explore.</summary>
public record GetDiscoveryCardQuery : IRequest<DiscoveryCardDto>;

public class GetDiscoveryCardQueryHandler(
    IApplicationDbContext context,
    IServerSettingsService serverSettingsService,
    BackdropPicker backdrops)
    : IRequestHandler<GetDiscoveryCardQuery, DiscoveryCardDto>
{
    public async Task<DiscoveryCardDto> Handle(GetDiscoveryCardQuery request, CancellationToken cancellationToken)
    {
        var chosen = Parse(await serverSettingsService.GetAsync(ServerSettingKeys.DiscoveryCard, cancellationToken));

        // A picture taken from a title goes with it.
        var picture = chosen?.PictureId is { } pictureId
            ? await context.MetadataPictures
                .AsNoTracking()
                .Where(p => p.Id == pictureId)
                .Select(p => new BackdropPick(p.Id, p.DominantColor))
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var latest = await backdrops.LatestAsync(cancellationToken);
        return new DiscoveryCardDto
        {
            PictureId = picture?.Id,
            DominantColor = picture?.DominantColor,
            DefaultPictureId = latest?.Id,
            DefaultDominantColor = latest?.DominantColor,
            Color = chosen?.Color,
            Description = chosen?.Description
        };
    }

    internal static UpdateDiscoveryCardRequest? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize<UpdateDiscoveryCardRequest>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
