using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaRequests.Services.Arr;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetArrConnectionOptions;

/// <summary>
/// Tests an address and a key against a Radarr, Sonarr or Lidarr instance, and returns the
/// quality profiles and root folders to choose from, with the metadata profiles of a Lidarr.
/// The values come from the form: nothing is saved. A form that has no key to give names the
/// service instead, and the server uses the key it keeps for that address.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetArrConnectionOptionsQuery(string BaseUrl, string ApiKey, string? Kind = null, string? ServiceId = null)
    : IRequest<ArrConnectionResultDto>;

public class GetArrConnectionOptionsQueryHandler(ArrApiClient api, IDiscoverySettingsService settingsService)
    : IRequestHandler<GetArrConnectionOptionsQuery, ArrConnectionResultDto>
{
    public async Task<ArrConnectionResultDto> Handle(GetArrConnectionOptionsQuery request, CancellationToken cancellationToken)
    {
        var asked = new MediaServiceDto
        {
            Id = request.ServiceId ?? string.Empty,
            BaseUrl = (request.BaseUrl ?? string.Empty).Trim().TrimEnd('/'),
            ApiKey = (request.ApiKey ?? string.Empty).Trim()
        };
        if (asked.ApiKey.Length == 0 && asked.Id.Length > 0)
            asked = DiscoverySettingsService.WithKeptKey(asked, (await settingsService.GetAsync(cancellationToken)).Services);

        return await api.ReadOptionsAsync(
            new ArrConnection(asked.BaseUrl, asked.ApiKey, ArrConnection.ApiVersionOf(request.Kind)),
            cancellationToken);
    }
}
