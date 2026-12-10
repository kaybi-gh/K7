using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <summary>
/// The quality profiles, root folders and metadata profiles of a saved service, kept a minute:
/// the destination settings read them once per service for every library, and the request
/// dialog of an account that may choose its profile reads them on each title. A read that
/// failed is not kept, so trying again asks the service again.
/// </summary>
public sealed class ArrOptionsReader(ArrApiClient api, MediaServiceSnapshotCache snapshots)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    /// <param name="service">A saved service, with its key in clear.</param>
    public async Task<ArrConnectionResultDto> ReadAsync(MediaServiceDto service, CancellationToken cancellationToken = default)
    {
        try
        {
            return await snapshots.GetOrReadAsync(
                ArrFulfillerBase.SnapshotKeyOf(service) + "options",
                Lifetime,
                async token =>
                {
                    var result = await api.ReadOptionsAsync(
                        new ArrConnection(service.BaseUrl, service.ApiKey, ArrConnection.ApiVersionOf(service.Kind)), token);
                    return result.Success ? result : throw new FailedReadException(result);
                },
                cancellationToken);
        }
        catch (FailedReadException failed)
        {
            return failed.Result;
        }
    }

    private sealed class FailedReadException(ArrConnectionResultDto result) : Exception(result.Error)
    {
        public ArrConnectionResultDto Result { get; } = result;
    }
}
