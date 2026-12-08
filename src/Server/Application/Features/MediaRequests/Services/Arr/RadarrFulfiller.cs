using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <summary>Hands movie requests to Radarr, which finds a release and downloads it.</summary>
public sealed class RadarrFulfiller(ArrApiClient api) : ArrFulfillerBase(api)
{
    public override string Kind => MediaServiceKinds.Radarr;

    public override async Task<string> SubmitAsync(
        MediaServiceDto service, MediaServiceRouteDto route, FulfillmentTarget target, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(target.TmdbId))
            throw new InvalidOperationException("Radarr needs the TMDb identifier of the movie.");

        var connection = Connect(service);
        var tmdbId = Uri.EscapeDataString(target.TmdbId);

        // A movie Radarr already follows is searched again instead of being added twice.
        var existing = await Api.GetAsync(connection, $"movie?tmdbId={tmdbId}", cancellationToken);
        if (existing is JsonArray { Count: > 0 } known && known[0] is { } knownMovie)
        {
            var knownId = FormatId(knownMovie);
            if (knownMovie["hasFile"]?.GetValue<bool>() != true)
            {
                // Radarr only fetches a movie it monitors: one that was added and then left
                // aside would be searched once and never picked up again.
                if (knownMovie["monitored"]?.GetValue<bool>() == false)
                {
                    var monitored = knownMovie.DeepClone().AsObject();
                    monitored["monitored"] = true;
                    await Api.PutAsync(connection, $"movie/{Uri.EscapeDataString(knownId)}", monitored, cancellationToken);
                }

                await Api.PostAsync(
                    connection,
                    "command",
                    new JsonObject { ["name"] = "MoviesSearch", ["movieIds"] = new JsonArray(knownMovie["id"]!.GetValue<int>()) },
                    cancellationToken);
            }

            return knownId;
        }

        var movie = await Api.GetAsync(connection, $"movie/lookup/tmdb?tmdbId={tmdbId}", cancellationToken) as JsonObject
            ?? throw new InvalidOperationException($"Radarr does not know the movie '{target.Title}'.");

        movie["qualityProfileId"] = route.QualityProfileId;
        movie["rootFolderPath"] = route.RootFolderPath;
        movie["monitored"] = true;
        movie["addOptions"] = new JsonObject { ["searchForMovie"] = true };

        return FormatId(await Api.PostAsync(connection, "movie", movie, cancellationToken));
    }

    public override async Task<FulfillmentProgress?> GetProgressAsync(
        MediaServiceDto service, string reference, CancellationToken cancellationToken = default)
    {
        var connection = Connect(service);
        var id = Uri.EscapeDataString(reference);

        var movie = await Api.GetAsync(connection, $"movie/{id}", cancellationToken);
        if (movie is null)
            return null;

        if (movie["hasFile"]?.GetValue<bool>() == true)
            return new FulfillmentProgress(MediaRequestProgressStates.Imported, 100, null);

        var queue = await Api.GetAsync(connection, $"queue/details?movieId={id}", cancellationToken);
        return ReadQueue(queue) ?? new FulfillmentProgress(MediaRequestProgressStates.Searching, null, null);
    }
}
