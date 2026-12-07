using System.Globalization;
using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <summary>What Radarr, Sonarr and Lidarr have in common: the settings and how a download queue reads.</summary>
public abstract class ArrFulfillerBase(ArrApiClient api) : IMediaServiceDriver
{
    protected ArrApiClient Api { get; } = api;

    public abstract string Kind { get; }

    /// <summary>All need an address and a key, and a quality profile and a root folder to add a title.</summary>
    public virtual bool IsReady(MediaServiceDto service, MediaServiceRouteDto route) =>
        !string.IsNullOrWhiteSpace(service.BaseUrl)
        && !string.IsNullOrWhiteSpace(service.ApiKey)
        && route.QualityProfileId > 0
        && !string.IsNullOrWhiteSpace(route.RootFolderPath);

    public abstract Task<string> SubmitAsync(
        MediaServiceDto service, MediaServiceRouteDto route, FulfillmentTarget target, CancellationToken cancellationToken = default);

    public abstract Task<FulfillmentProgress?> GetProgressAsync(
        MediaServiceDto service, string reference, CancellationToken cancellationToken = default);

    protected ArrConnection Connect(MediaServiceDto service) =>
        new(service.BaseUrl, service.ApiKey, ArrConnection.ApiVersionOf(Kind));

    /// <summary>
    /// Reads the downloads of one title. Several can run at once (the episodes of a season):
    /// sizes are added up and the latest end is kept. Null when nothing is queued.
    /// </summary>
    protected static FulfillmentProgress? ReadQueue(JsonNode? queue)
    {
        if (queue is not JsonArray { Count: > 0 } items)
            return null;

        double size = 0;
        double left = 0;
        DateTimeOffset? end = null;
        var importing = true;

        foreach (var item in items)
        {
            if (item is null)
                continue;

            size += item["size"]?.GetValue<double>() ?? 0;
            left += item["sizeleft"]?.GetValue<double>() ?? 0;

            var state = item["trackedDownloadState"]?.GetValue<string>();
            if (state is not ("importPending" or "importing" or "imported"))
                importing = false;

            var estimated = item["estimatedCompletionTime"]?.GetValue<string>();
            if (DateTimeOffset.TryParse(estimated, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                && (end is null || parsed > end))
                end = parsed;
        }

        var percent = size > 0 ? (size - left) / size * 100 : (double?)null;
        return importing
            ? new FulfillmentProgress(MediaRequestProgressStates.Importing, 100, null)
            : new FulfillmentProgress(MediaRequestProgressStates.Downloading, percent, end);
    }

    protected static string FormatId(JsonNode? node) =>
        node?["id"]?.GetValue<int>().ToString(CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException("The service returned no identifier.");
}
