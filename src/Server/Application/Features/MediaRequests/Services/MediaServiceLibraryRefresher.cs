using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Reads the library of every configured service into <see cref="MediaServiceLibraryIndex"/>.
/// A service that does not answer keeps its last list (until it is too old) and logs nothing
/// louder than a debug line: the pages simply do not know.
/// </summary>
public sealed class MediaServiceLibraryRefresher(
    IDiscoverySettingsService settingsService,
    IEnumerable<IMediaServiceDriver> drivers,
    MediaServiceLibraryIndex index,
    ILogger<MediaServiceLibraryRefresher> logger)
{
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        var settings = await settingsService.GetAsync(cancellationToken);
        var keys = new List<string>();

        foreach (var service in settings.Services)
        {
            var driver = drivers.FirstOrDefault(d => d.Kind == service.Kind);
            if (driver is null || string.IsNullOrWhiteSpace(service.BaseUrl) || string.IsNullOrWhiteSpace(service.ApiKey))
                continue;

            var key = MediaServiceLibraryIndex.KeyOf(service);
            keys.Add(key);
            try
            {
                var titles = await driver.ReadWantedAsync(service, cancellationToken);
                index.Set(key, titles);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogDebug(ex, "The library of {Service} could not be read", service.Id);
            }
        }

        index.Retain(keys);
    }
}
