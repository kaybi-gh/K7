using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <summary>
/// Hands series requests to Sonarr. Sonarr knows a series by its TVDB identifier, which the
/// metadata provider gives along with its own. The whole series is asked for.
/// </summary>
public sealed class SonarrFulfiller(ArrApiClient api) : ArrFulfillerBase(api)
{
    public override string Kind => MediaServiceKinds.Sonarr;

    public override async Task<string> SubmitAsync(
        MediaServiceDto service, MediaServiceRouteDto route, FulfillmentTarget target, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(target.TvdbId))
            throw new InvalidOperationException($"Sonarr needs a TVDB identifier, and '{target.Title}' has none.");

        var connection = Connect(service);
        var tvdbId = Uri.EscapeDataString(target.TvdbId);

        // A series Sonarr already follows is searched again instead of being added twice.
        var existing = await Api.GetAsync(connection, $"series?tvdbId={tvdbId}", cancellationToken);
        if (existing is JsonArray { Count: > 0 } known && known[0] is { } knownSeries)
        {
            // Sonarr only fetches a series it monitors.
            if (knownSeries["monitored"]?.GetValue<bool>() == false)
            {
                var monitored = knownSeries.DeepClone().AsObject();
                monitored["monitored"] = true;
                await Api.PutAsync(connection, $"series/{Uri.EscapeDataString(FormatId(knownSeries))}", monitored, cancellationToken);
            }

            await Api.PostAsync(
                connection,
                "command",
                new JsonObject { ["name"] = "SeriesSearch", ["seriesId"] = knownSeries["id"]!.GetValue<int>() },
                cancellationToken);
            return FormatId(knownSeries);
        }

        var lookup = await Api.GetAsync(connection, $"series/lookup?term=tvdb:{tvdbId}", cancellationToken);
        var series = (lookup as JsonArray)?.FirstOrDefault() as JsonObject
            ?? throw new InvalidOperationException($"Sonarr does not know the series '{target.Title}'.");

        // A node belongs to one parent: it is copied out of the lookup answer before it is sent.
        series = series.DeepClone().AsObject();
        series["qualityProfileId"] = route.QualityProfileId;
        series["rootFolderPath"] = route.RootFolderPath;
        series["monitored"] = true;
        series["seasonFolder"] = true;
        series["addOptions"] = new JsonObject { ["monitor"] = "all", ["searchForMissingEpisodes"] = true };

        // Sonarr 3 refuses a series without a language profile; Sonarr 4 ignores the field.
        if (series["languageProfileId"] is null || series["languageProfileId"]!.GetValue<int>() == 0)
            series["languageProfileId"] = 1;

        return FormatId(await Api.PostAsync(connection, "series", series, cancellationToken));
    }

    public override async Task<FulfillmentProgress?> GetProgressAsync(
        MediaServiceDto service, string reference, CancellationToken cancellationToken = default)
    {
        var connection = Connect(service);
        var id = Uri.EscapeDataString(reference);

        var series = await Api.GetAsync(connection, $"series/{id}", cancellationToken);
        if (series is null)
            return null;

        var statistics = series["statistics"];
        var episodes = statistics?["episodeCount"]?.GetValue<int>() ?? 0;
        var files = statistics?["episodeFileCount"]?.GetValue<int>() ?? 0;
        if (episodes > 0 && files >= episodes)
            return new FulfillmentProgress(MediaRequestProgressStates.Imported, 100, null);

        var queue = await Api.GetAsync(connection, $"queue/details?seriesId={id}", cancellationToken);
        if (ReadQueue(queue) is { } downloading)
            return downloading;

        // Nothing is downloading: the share of episodes already there is the only figure.
        var percent = episodes > 0 && files > 0 ? files * 100.0 / episodes : (double?)null;
        return new FulfillmentProgress(MediaRequestProgressStates.Searching, percent, null);
    }
}
