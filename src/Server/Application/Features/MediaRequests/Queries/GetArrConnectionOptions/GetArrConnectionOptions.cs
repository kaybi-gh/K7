using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.MediaRequests.Services.Arr;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Queries.GetArrConnectionOptions;

/// <summary>
/// Tests an address and a key against a Radarr, Sonarr or Lidarr instance, and returns the
/// quality profiles and root folders to choose from, with the metadata profiles of a Lidarr.
/// The values come from the form: nothing is saved.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record GetArrConnectionOptionsQuery(string BaseUrl, string ApiKey, string? Kind = null) : IRequest<ArrConnectionResultDto>;

public class GetArrConnectionOptionsQueryHandler(ArrApiClient api)
    : IRequestHandler<GetArrConnectionOptionsQuery, ArrConnectionResultDto>
{
    public Task<ArrConnectionResultDto> Handle(GetArrConnectionOptionsQuery request, CancellationToken cancellationToken) =>
        api.ReadOptionsAsync(
            new ArrConnection(
                (request.BaseUrl ?? string.Empty).Trim().TrimEnd('/'),
                (request.ApiKey ?? string.Empty).Trim(),
                ArrConnection.ApiVersionOf(request.Kind)),
            cancellationToken);
}
