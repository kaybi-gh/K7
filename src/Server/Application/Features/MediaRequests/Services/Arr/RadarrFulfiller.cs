using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <summary>Hands movie requests to Radarr, which finds a release and downloads it.</summary>
public sealed class RadarrFulfiller(ArrApiClient api, MediaServiceSnapshotCache snapshots) : ArrFulfillerBase(api, snapshots)
{
    public override string Kind => MediaServiceKinds.Radarr;

    protected override string QueueTitleField => "movieId";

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
        var movie = await Api.GetAsync(connection, $"movie/{Uri.EscapeDataString(reference)}", cancellationToken);
        if (movie is null || movie["id"]?.GetValue<int>() is not { } movieId)
            return null;

        if (movie["hasFile"]?.GetValue<bool>() == true)
            return new FulfillmentProgress(MediaRequestProgressStates.Imported, 100, null);

        var activity = await ReadActivityAsync(service, cancellationToken);
        var queue = activity.Queue.Where(item => item.TitleId == movieId).ToList();
        var searching = activity.Commands.Any(command => IsSearchFor(command, movieId));
        return Pending(queue, searching);
    }

    /// <summary>The movies Radarr monitors and has no file of: Radarr fetches them on its own.</summary>
    public override Task<IReadOnlyList<MediaServiceTitle>> ReadWantedAsync(
        MediaServiceDto service, CancellationToken cancellationToken = default) =>
        ReadWantedAsync(
            service,
            "movie",
            movie => IsTrue(movie["monitored"]) && !IsTrue(movie["hasFile"]) && IntOf(movie["tmdbId"]) is > 0 and var tmdbId
                ? new MediaServiceTitle(MediaType.Movie, tmdbId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                : null,
            cancellationToken);

    // A search of this movie, or of every missing movie, which includes it.
    private static bool IsSearchFor(ArrCommand command, int movieId) => command.Name switch
    {
        "MoviesSearch" => command.Ids.Contains(movieId),
        "MissingMoviesSearch" => true,
        _ => false
    };
}
