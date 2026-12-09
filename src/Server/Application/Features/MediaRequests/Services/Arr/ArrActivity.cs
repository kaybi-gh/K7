using System.Globalization;
using System.Text.Json.Nodes;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <summary>One line of the download queue of a service.</summary>
/// <param name="TitleId">The movie, the series or the album at the service.</param>
/// <param name="SeasonNumber">For an episode: its season.</param>
/// <param name="EpisodeId">For an episode: its id at the service.</param>
/// <param name="DownloadId">The download the line belongs to: the episodes of a season pack share one.</param>
/// <param name="Status">The state of the download client (<c>queued</c>, <c>paused</c>, <c>downloading</c>...).</param>
/// <param name="TrackedState">What the service does with it (<c>downloading</c>, <c>importPending</c>, <c>importBlocked</c>...).</param>
/// <param name="TrackedStatus"><c>ok</c>, <c>warning</c> or <c>error</c>.</param>
public sealed record ArrQueueItem(
    int? TitleId,
    int? SeasonNumber,
    int? EpisodeId,
    string? DownloadId,
    double Size,
    double SizeLeft,
    string? Status,
    string? TrackedState,
    string? TrackedStatus,
    DateTimeOffset? EstimatedCompletion);

/// <summary>A command the service has queued or is running: a search, mostly.</summary>
/// <param name="Ids">The titles a search names (<c>movieIds</c>, <c>albumIds</c>).</param>
/// <param name="ParentId">The series or the artist a search names (<c>seriesId</c>, <c>artistId</c>).</param>
public sealed record ArrCommand(string Name, IReadOnlyList<int> Ids, int? ParentId, int? SeasonNumber);

/// <summary>
/// What a service is doing now, for every title at once: its download queue and the commands
/// it runs. Read once for every request it fetches, and kept a few seconds.
/// </summary>
public sealed record ArrActivity(IReadOnlyList<ArrQueueItem> Queue, IReadOnlyList<ArrCommand> Commands)
{
    public static readonly ArrActivity Empty = new([], []);

    /// <summary>Reads <c>queue/details</c>. <paramref name="titleIdField"/> names the title of a line.</summary>
    public static IReadOnlyList<ArrQueueItem> ReadQueue(JsonNode? queue, string titleIdField)
    {
        if (queue is not JsonArray items)
            return [];

        var lines = new List<ArrQueueItem>(items.Count);
        foreach (var item in items)
        {
            if (item is null)
                continue;

            var estimated = Text(item["estimatedCompletionTime"]);
            lines.Add(new ArrQueueItem(
                Int(item[titleIdField]),
                Int(item["seasonNumber"]) ?? Int(item["episode"]?["seasonNumber"]),
                Int(item["episodeId"]),
                Text(item["downloadId"]),
                Number(item["size"]),
                Number(item["sizeleft"]),
                Text(item["status"]),
                Text(item["trackedDownloadState"]),
                Text(item["trackedDownloadStatus"]),
                DateTimeOffset.TryParse(estimated, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                    ? parsed
                    : null));
        }

        return lines;
    }

    /// <summary>Reads <c>command</c>, keeping the commands that are queued or running.</summary>
    public static IReadOnlyList<ArrCommand> ReadCommands(JsonNode? commands)
    {
        if (commands is not JsonArray items)
            return [];

        var running = new List<ArrCommand>();
        foreach (var item in items)
        {
            if (item is null || Text(item["status"]) is not ("queued" or "started"))
                continue;

            var name = Text(item["name"]) ?? Text(item["commandName"]);
            if (string.IsNullOrEmpty(name))
                continue;

            var body = item["body"];
            var ids = (body?["movieIds"] ?? body?["albumIds"]) is JsonArray list
                ? list.Select(Int).OfType<int>().ToList()
                : [];
            running.Add(new ArrCommand(
                name,
                ids,
                Int(body?["seriesId"]) ?? Int(body?["artistId"]),
                Int(body?["seasonNumber"])));
        }

        return running;
    }

    /// <summary>
    /// What one line says, from the point of view of whoever waits for the title: a failed or
    /// blocked line is a <see cref="MediaRequestProgressStates.Warning"/> before anything else.
    /// </summary>
    public static string StateOf(ArrQueueItem item)
    {
        if (item.TrackedState is "importBlocked" or "failedPending" or "failed"
            || item.TrackedStatus is "warning" or "error")
            return MediaRequestProgressStates.Warning;

        if (item.TrackedState is "importPending" or "importing" or "imported")
            return MediaRequestProgressStates.Importing;

        return item.Status switch
        {
            "paused" => MediaRequestProgressStates.Paused,
            "queued" or "delay" => MediaRequestProgressStates.Queued,
            "completed" => MediaRequestProgressStates.Importing,
            "warning" or "failed" or "downloadClientUnavailable" => MediaRequestProgressStates.Warning,
            _ => MediaRequestProgressStates.Downloading
        };
    }

    // The state of several lines is the one that moves the most: one episode downloading
    // while another waits is downloading.
    private static readonly string[] _statePriority =
    [
        MediaRequestProgressStates.Downloading,
        MediaRequestProgressStates.Importing,
        MediaRequestProgressStates.Queued,
        MediaRequestProgressStates.Paused,
        MediaRequestProgressStates.Warning
    ];

    /// <summary>
    /// Sums up the lines of one title. Sizes are added once per download (a season pack is one
    /// download for many lines) and the latest end is kept. Null when there is no line.
    /// </summary>
    public static (string State, double? Percent, DateTimeOffset? EstimatedCompletion)? Summarize(IReadOnlyCollection<ArrQueueItem> items)
    {
        if (items.Count == 0)
            return null;

        var states = items.Select(StateOf).ToHashSet();
        var state = _statePriority.First(states.Contains);

        double size = 0;
        double left = 0;
        foreach (var download in items.GroupBy(i => i.DownloadId ?? Guid.NewGuid().ToString("N")))
        {
            var first = download.First();
            size += first.Size;
            left += first.SizeLeft;
        }

        if (state == MediaRequestProgressStates.Importing)
            return (state, 100, null);

        var percent = size > 0 ? Math.Clamp((size - left) / size * 100, 0, 100) : (double?)null;
        var end = state == MediaRequestProgressStates.Downloading
            ? items.Select(i => i.EstimatedCompletion).Max()
            : null;
        return (state, percent, end);
    }

    private static int? Int(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;

    private static double Number(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<double>(out var number) ? number : 0;

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
