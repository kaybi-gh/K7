using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <summary>
/// Hands series requests to Sonarr. Sonarr knows a series by its TVDB identifier, which the
/// metadata provider gives along with its own. Sonarr monitors season by season: a request for
/// some seasons monitors those and searches them, and leaves the monitoring of the others as
/// it was. A request for the whole series monitors every season, the ones to come included.
/// </summary>
public sealed class SonarrFulfiller(ArrApiClient api, MediaServiceSnapshotCache snapshots) : ArrFulfillerBase(api, snapshots)
{
    public override string Kind => MediaServiceKinds.Sonarr;

    protected override string QueueTitleField => "seriesId";

    /// <summary>Sonarr 3 gives the season of a line only within its episode.</summary>
    protected override string QueuePath => "queue/details?includeEpisode=true";

    public override async Task<string> SubmitAsync(
        MediaServiceDto service, MediaServiceRouteDto route, FulfillmentTarget target, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(target.TvdbId))
            throw new InvalidOperationException($"Sonarr needs a TVDB identifier, and '{target.Title}' has none.");

        var connection = Connect(service);
        var tvdbId = Uri.EscapeDataString(target.TvdbId);
        var seasons = target.Seasons is { Count: > 0 } asked ? asked.ToHashSet() : null;

        // A series Sonarr already follows is searched again instead of being added twice.
        var existing = await Api.GetAsync(connection, $"series?tvdbId={tvdbId}", cancellationToken);
        if (existing is JsonArray { Count: > 0 } known && known[0] is { } knownSeries)
        {
            var seriesId = knownSeries["id"]!.GetValue<int>();

            // Sonarr only fetches what it monitors: the series and the seasons asked for.
            var updated = knownSeries.DeepClone().AsObject();
            var changed = knownSeries["monitored"]?.GetValue<bool>() == false;
            updated["monitored"] = true;
            changed |= MonitorSeasons(updated, seasons, keepOthers: true);
            if (changed)
                await Api.PutAsync(connection, $"series/{Uri.EscapeDataString(FormatId(knownSeries))}", updated, cancellationToken);

            if (seasons is null)
            {
                await Api.PostAsync(
                    connection,
                    "command",
                    new JsonObject { ["name"] = "SeriesSearch", ["seriesId"] = seriesId },
                    cancellationToken);
            }
            else
            {
                foreach (var season in seasons.Order())
                {
                    await Api.PostAsync(
                        connection,
                        "command",
                        new JsonObject { ["name"] = "SeasonSearch", ["seriesId"] = seriesId, ["seasonNumber"] = season },
                        cancellationToken);
                }
            }

            return FormatId(knownSeries);
        }

        var lookup = await Api.GetAsync(connection, $"series/lookup?term=tvdb:{tvdbId}", cancellationToken);
        var series = (lookup as JsonArray)?.FirstOrDefault() as JsonObject
            ?? throw new InvalidOperationException($"Sonarr does not know the series '{target.Title}'.");

        // A node belongs to one parent: it is copied out of the lookup answer before it is sent.
        series = series.DeepClone().AsObject();
        series["qualityProfileId"] = route.QualityProfileId;
        series["rootFolderPath"] = route.RootFolderPath;
        series["seriesType"] = SonarrSeriesTypes.Normalize(route.SeriesType);
        series["monitored"] = true;
        series["seasonFolder"] = true;
        if (seasons is null)
        {
            series["addOptions"] = new JsonObject { ["monitor"] = "all", ["searchForMissingEpisodes"] = true };
        }
        else
        {
            // Without a monitoring choice, Sonarr follows the flag of each season.
            MonitorSeasons(series, seasons, keepOthers: false);
            series["addOptions"] = new JsonObject { ["searchForMissingEpisodes"] = true, ["ignoreEpisodesWithFiles"] = true };
        }

        // Sonarr 3 refuses a series without a language profile; Sonarr 4 ignores the field.
        if (series["languageProfileId"] is null || series["languageProfileId"]!.GetValue<int>() == 0)
            series["languageProfileId"] = 1;

        return FormatId(await Api.PostAsync(connection, "series", series, cancellationToken));
    }

    // Monitors the seasons asked for, every season but the specials when none is named. A season
    // not asked for keeps its flag on a series Sonarr already has, and is left alone on a new one.
    // Returns true when a flag changed.
    private static bool MonitorSeasons(JsonObject series, HashSet<int>? asked, bool keepOthers)
    {
        if (series["seasons"] is not JsonArray seasons)
            return false;

        var changed = false;
        foreach (var season in seasons.OfType<JsonObject>())
        {
            var number = season["seasonNumber"]?.GetValue<int>() ?? 0;
            var wanted = asked is null ? number > 0 : asked.Contains(number);
            var current = season["monitored"]?.GetValue<bool>() ?? false;
            var monitored = wanted || (keepOthers && current);
            if (monitored != current || season["monitored"] is null)
                changed = true;
            season["monitored"] = monitored;
        }

        return changed;
    }

    public override async Task<FulfillmentProgress?> GetProgressAsync(
        MediaServiceDto service, string reference, CancellationToken cancellationToken = default)
    {
        var connection = Connect(service);
        var series = await Api.GetAsync(connection, $"series/{Uri.EscapeDataString(reference)}", cancellationToken);
        if (series is null || series["id"]?.GetValue<int>() is not { } seriesId)
            return null;

        var statistics = series["statistics"];
        var episodes = IntOf(statistics?["episodeCount"]);
        var files = IntOf(statistics?["episodeFileCount"]);
        var activity = episodes > 0 && files >= episodes
            ? ArrActivity.Empty
            : await ReadActivityAsync(service, cancellationToken);
        var queue = activity.Queue.Where(item => item.TitleId == seriesId).ToList();
        var seasons = ReadSeasons(series, seriesId, queue, activity.Commands);

        if (episodes > 0 && files >= episodes)
            return new FulfillmentProgress(MediaRequestProgressStates.Imported, 100, null, seasons);

        var searching = activity.Commands.Any(command => IsSearchFor(command, seriesId));

        // Nothing is downloading: the share of episodes already there is the only figure.
        var percent = episodes > 0 && files > 0 ? files * 100.0 / episodes : (double?)null;
        return Pending(queue, searching, percent) with { Seasons = seasons };
    }

    // Each season Sonarr monitors, has episodes of or downloads, specials aside: what it
    // expects, what it has, what is in the queue, and a search running for it.
    private static List<FulfillmentSeasonProgress> ReadSeasons(
        JsonNode series, int seriesId, IReadOnlyList<ArrQueueItem> queue, IReadOnlyList<ArrCommand> commands)
    {
        var seasons = new List<FulfillmentSeasonProgress>();
        foreach (var season in (series["seasons"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var number = IntOf(season["seasonNumber"]);
            if (number <= 0)
                continue;

            var episodes = IntOf(season["statistics"]?["episodeCount"]);
            var files = IntOf(season["statistics"]?["episodeFileCount"]);
            var lines = queue.Where(item => item.SeasonNumber == number).ToList();
            if (!IsTrue(season["monitored"]) && files == 0 && lines.Count == 0)
                continue;

            var downloading = lines.Select((line, index) => line.EpisodeId ?? -index - 1).Distinct().Count();
            var summary = ArrActivity.Summarize(lines);
            var complete = episodes > 0 && files >= episodes;
            var searching = commands.Any(command => command.Name switch
            {
                "SeriesSearch" => command.ParentId == seriesId,
                "SeasonSearch" => command.ParentId == seriesId && command.SeasonNumber == number,
                "MissingEpisodeSearch" => command.ParentId is null || command.ParentId == seriesId,
                _ => false
            });

            var state = summary?.State
                ?? (complete
                    ? MediaRequestProgressStates.Imported
                    : searching ? MediaRequestProgressStates.Searching : MediaRequestProgressStates.Waiting);

            // An episode being downloaded counts for the part of it that arrived.
            var fraction = (summary?.Percent ?? 0) / 100;
            double? percent = episodes > 0
                ? Math.Clamp((files + Math.Min(downloading, Math.Max(0, episodes - files)) * fraction) / episodes * 100, 0, 100)
                : summary?.Percent;

            seasons.Add(new FulfillmentSeasonProgress(number, episodes, files, downloading, state, percent, summary?.EstimatedCompletion));
        }

        return seasons;
    }

    /// <summary>
    /// The series Sonarr monitors and has no episode of. Sonarr names a series by its TVDB id;
    /// only Sonarr 4 also gives the TMDb id K7 knows a series by, so a Sonarr 3 lists none.
    /// A series with some episodes is left to the catalog, which has it.
    /// </summary>
    public override Task<IReadOnlyList<MediaServiceTitle>> ReadWantedAsync(
        MediaServiceDto service, CancellationToken cancellationToken = default) =>
        ReadWantedAsync(
            service,
            "series",
            series => IsTrue(series["monitored"])
                && IntOf(series["statistics"]?["episodeFileCount"]) == 0
                && IntOf(series["tmdbId"]) is > 0 and var tmdbId
                    ? new MediaServiceTitle(MediaType.Serie, tmdbId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    : null,
            cancellationToken);

    // A search of this series or of one of its seasons, or of every missing episode.
    private static bool IsSearchFor(ArrCommand command, int seriesId) => command.Name switch
    {
        "SeriesSearch" or "SeasonSearch" => command.ParentId == seriesId,
        "MissingEpisodeSearch" => command.ParentId is null || command.ParentId == seriesId,
        _ => false
    };
}
