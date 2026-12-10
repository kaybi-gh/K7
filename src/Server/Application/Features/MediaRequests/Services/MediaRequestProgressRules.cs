using K7.Server.Application.Common.Interfaces;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>How the progress of several downloads or several seasons adds up into one.</summary>
public static class MediaRequestProgressRules
{
    /// <summary>
    /// The states of the download queue, the one that moves the most first: one episode
    /// downloading while another waits is downloading.
    /// </summary>
    public static readonly IReadOnlyList<string> QueueStates =
    [
        MediaRequestProgressStates.Downloading,
        MediaRequestProgressStates.Importing,
        MediaRequestProgressStates.Queued,
        MediaRequestProgressStates.Paused,
        MediaRequestProgressStates.Warning
    ];

    /// <summary>The state of the queue that moves the most among <paramref name="states"/>. Null when none is a state of the queue.</summary>
    public static string? MostActive(IEnumerable<string> states)
    {
        var set = states.ToHashSet(StringComparer.Ordinal);
        return QueueStates.FirstOrDefault(set.Contains);
    }

    /// <summary>
    /// One progress for the seasons a request asks for: a download of any of them comes first,
    /// then all of them on the disk of the service, then a search running for one of them, else
    /// waiting. The share is counted in episodes, so a long season weighs more than a short one.
    /// </summary>
    public static FulfillmentProgress Combine(IReadOnlyList<FulfillmentSeasonProgress> seasons)
    {
        var state = MostActive(seasons.Select(s => s.State))
            ?? (seasons.Count > 0 && seasons.All(s => s.State == MediaRequestProgressStates.Imported)
                ? MediaRequestProgressStates.Imported
                : seasons.Any(s => s.State == MediaRequestProgressStates.Searching)
                    ? MediaRequestProgressStates.Searching
                    : MediaRequestProgressStates.Waiting);

        var episodes = seasons.Sum(s => s.EpisodeCount);
        double? percent;
        if (state == MediaRequestProgressStates.Imported)
            percent = 100;
        else if (episodes > 0)
            percent = Math.Clamp(seasons.Sum(s => (s.Percent ?? 0) / 100 * s.EpisodeCount) / episodes * 100, 0, 100);
        else
        {
            var known = seasons.Select(s => s.Percent).OfType<double>().ToList();
            percent = known.Count > 0 ? known.Average() : null;
        }

        var end = state == MediaRequestProgressStates.Downloading
            ? seasons.Where(s => s.State == MediaRequestProgressStates.Downloading).Select(s => s.EstimatedCompletion).Max()
            : null;

        return new FulfillmentProgress(state, percent, end, seasons);
    }
}
