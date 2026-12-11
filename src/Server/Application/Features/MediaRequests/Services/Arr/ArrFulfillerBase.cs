using System.Globalization;
using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <summary>What Radarr, Sonarr and Lidarr have in common: the settings and how a download queue reads.</summary>
public abstract class ArrFulfillerBase(ArrApiClient api, MediaServiceSnapshotCache snapshots) : IMediaServiceDriver
{
    /// <summary>
    /// How long the queue and the commands of a service are kept: every page that follows a
    /// download reads the same answer, and the service is asked at most once in that time.
    /// </summary>
    public static readonly TimeSpan ActivityLifetime = TimeSpan.FromSeconds(5);

    protected ArrApiClient Api { get; } = api;

    public abstract string Kind { get; }

    /// <summary>The field of a line of the queue that names its title: <c>movieId</c>, <c>seriesId</c> or <c>albumId</c>.</summary>
    protected abstract string QueueTitleField { get; }

    /// <summary>The address of the whole download queue.</summary>
    protected virtual string QueuePath => "queue/details";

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

    public abstract Task<IReadOnlyList<MediaServiceTitle>> ReadWantedAsync(
        MediaServiceDto service, CancellationToken cancellationToken = default);

    /// <summary>Reads a whole list of the service, and keeps the titles <paramref name="wanted"/> picks.</summary>
    protected async Task<IReadOnlyList<MediaServiceTitle>> ReadWantedAsync(
        MediaServiceDto service, string path, Func<JsonNode, MediaServiceTitle?> wanted, CancellationToken cancellationToken)
    {
        var items = await Api.GetAsync(Connect(service), path, cancellationToken) as JsonArray
            ?? throw new InvalidOperationException($"The service gave no list at '{path}'.");

        return items.OfType<JsonNode>().Select(wanted).OfType<MediaServiceTitle>().ToList();
    }

    protected static bool IsTrue(JsonNode? node) => node is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    protected static int IntOf(JsonNode? node) => node is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;

    protected static string? TextOf(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    protected ArrConnection Connect(MediaServiceDto service) =>
        new(service.BaseUrl, service.ApiKey, ArrConnection.ApiVersionOf(Kind));

    /// <summary>The key of everything kept for one service, its address included: a new address is a new service.</summary>
    public static string SnapshotKeyOf(MediaServiceDto service) => $"arr|{service.Id}|{service.BaseUrl}|";

    /// <summary>
    /// The download queue and the running commands of the service, for all its titles at once,
    /// shared between the requests and the viewers for <see cref="ActivityLifetime"/>.
    /// </summary>
    protected Task<ArrActivity> ReadActivityAsync(MediaServiceDto service, CancellationToken cancellationToken) =>
        snapshots.GetOrReadAsync(
            SnapshotKeyOf(service) + "activity",
            ActivityLifetime,
            async token =>
            {
                var connection = Connect(service);
                var queue = await Api.GetAsync(connection, QueuePath, token);

                // Without the commands, a search running reads as waiting: the queue still counts.
                JsonNode? commands = null;
                try
                {
                    commands = await Api.GetAsync(connection, "command", token);
                }
                catch (HttpRequestException)
                {
                }

                return new ArrActivity(ArrActivity.ReadQueue(queue, QueueTitleField), ArrActivity.ReadCommands(commands, DateTimeOffset.UtcNow));
            },
            cancellationToken);

    /// <summary>
    /// Where a title that is not on the disk of the service stands: its downloads when some are
    /// queued, else a search the service runs for it, else waiting for a release to appear.
    /// </summary>
    protected static FulfillmentProgress Pending(IReadOnlyCollection<ArrQueueItem> queue, bool searching, double? percentThere = null)
    {
        if (ArrActivity.Summarize(queue) is { } downloading)
            return new FulfillmentProgress(downloading.State, downloading.Percent, downloading.EstimatedCompletion);

        return new FulfillmentProgress(
            searching ? MediaRequestProgressStates.Searching : MediaRequestProgressStates.Waiting,
            percentThere,
            null);
    }

    protected static string FormatId(JsonNode? node) =>
        node?["id"]?.GetValue<int>().ToString(CultureInfo.InvariantCulture)
        ?? throw new InvalidOperationException("The service returned no identifier.");
}
