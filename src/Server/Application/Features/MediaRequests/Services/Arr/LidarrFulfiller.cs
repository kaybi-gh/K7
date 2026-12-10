using System.Globalization;
using System.Text.Json.Nodes;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services.Arr;

/// <summary>
/// Hands album requests to Lidarr, one album at a time. Lidarr knows an album by the
/// MusicBrainz identifier of its release group and an artist by its MusicBrainz identifier,
/// the ones K7 stores. K7 chooses the albums itself: an artist Lidarr learns about this way is
/// added with that one album monitored, and nothing it releases later is fetched by Lidarr on
/// its own. Lidarr is always asked by identifier, never by name.
/// </summary>
public sealed class LidarrFulfiller(ArrApiClient api, MediaServiceSnapshotCache snapshots) : ArrFulfillerBase(api, snapshots)
{
    public override string Kind => MediaServiceKinds.Lidarr;

    protected override string QueueTitleField => "albumId";

    /// <summary>An artist cannot be added to Lidarr without a metadata profile.</summary>
    public override bool IsReady(MediaServiceDto service, MediaServiceRouteDto route) =>
        base.IsReady(service, route) && route.MetadataProfileId > 0;

    public override async Task<string> SubmitAsync(
        MediaServiceDto service, MediaServiceRouteDto route, FulfillmentTarget target, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(target.MusicBrainzReleaseGroupId))
            throw new InvalidOperationException($"Lidarr needs the MusicBrainz identifier of '{target.Title}'.");

        var connection = Connect(service);
        var releaseGroupId = Uri.EscapeDataString(target.MusicBrainzReleaseGroupId);

        // An album Lidarr already lists is monitored and searched instead of being added twice.
        var existing = await Api.GetAsync(connection, $"album?foreignAlbumId={releaseGroupId}", cancellationToken);
        var album = (existing as JsonArray)?.FirstOrDefault(a => a?["id"] is not null);
        if (album is null)
            album = await AddAsync(connection, route, target, releaseGroupId, cancellationToken);
        else
            await MonitorAsync(connection, album, target.MusicBrainzReleaseId, cancellationToken);

        var albumId = album["id"]!.GetValue<int>();

        // The search is always asked for: Lidarr does not start one for the album of an artist it just added.
        await Api.PostAsync(
            connection,
            "command",
            new JsonObject { ["name"] = "AlbumSearch", ["albumIds"] = new JsonArray(albumId) },
            cancellationToken);

        return albumId.ToString(CultureInfo.InvariantCulture);
    }

    public override async Task<FulfillmentProgress?> GetProgressAsync(
        MediaServiceDto service, string reference, CancellationToken cancellationToken = default)
    {
        var connection = Connect(service);
        var album = await Api.GetAsync(connection, $"album/{Uri.EscapeDataString(reference)}", cancellationToken);
        if (album is null || album["id"]?.GetValue<int>() is not { } albumId)
            return null;

        var statistics = album["statistics"];
        var tracks = statistics?["trackCount"]?.GetValue<int>() ?? 0;
        var files = statistics?["trackFileCount"]?.GetValue<int>() ?? 0;
        if (tracks > 0 && files >= tracks)
            return new FulfillmentProgress(MediaRequestProgressStates.Imported, 100, null);

        var artistId = album["artistId"]?.GetValue<int>();
        var activity = await ReadActivityAsync(service, cancellationToken);
        var queue = activity.Queue.Where(item => item.TitleId == albumId).ToList();
        var searching = activity.Commands.Any(command => command.Name switch
        {
            "AlbumSearch" => command.Ids.Contains(albumId),
            "ArtistSearch" => artistId is not null && command.ParentId == artistId,
            "MissingAlbumSearch" => true,
            _ => false
        });
        return Pending(queue, searching);
    }

    /// <summary>
    /// The albums Lidarr monitors and has no track of. An album of an artist Lidarr does not
    /// monitor is not fetched, and is left out. Artists are not listed: following an artist in
    /// Lidarr says nothing about which of its albums come.
    /// </summary>
    public override Task<IReadOnlyList<MediaServiceTitle>> ReadWantedAsync(
        MediaServiceDto service, CancellationToken cancellationToken = default) =>
        ReadWantedAsync(
            service,
            "album",
            album => IsTrue(album["monitored"])
                && (album["artist"]?["monitored"] is null || IsTrue(album["artist"]?["monitored"]))
                && IntOf(album["statistics"]?["trackFileCount"]) == 0
                && TextOf(album["foreignAlbumId"]) is { Length: > 0 } releaseGroupId
                    ? new MediaServiceTitle(MediaType.MusicAlbum, releaseGroupId)
                    : null,
            cancellationToken);

    private async Task<JsonNode> AddAsync(
        ArrConnection connection,
        MediaServiceRouteDto route,
        FulfillmentTarget target,
        string releaseGroupId,
        CancellationToken cancellationToken)
    {
        var lookup = await Api.GetAsync(connection, $"album/lookup?term=lidarr:{releaseGroupId}", cancellationToken);
        var found = (lookup as JsonArray)?
            .FirstOrDefault(a => string.Equals(
                a?["foreignAlbumId"]?.GetValue<string>(), target.MusicBrainzReleaseGroupId, StringComparison.OrdinalIgnoreCase))
            as JsonObject
            ?? throw new InvalidOperationException(
                $"Lidarr does not know '{target.Title}' yet. Its metadata can be hours behind MusicBrainz: the request can be approved again later.");

        // A node belongs to one parent: it is copied out of the lookup answer before it is sent.
        var album = found.DeepClone().AsObject();
        album["monitored"] = true;
        album["addOptions"] = new JsonObject { ["searchForNewAlbum"] = false };
        PointAtEdition(album, target.MusicBrainzReleaseId);

        var artist = album["artist"] as JsonObject ?? [];
        if (artist["foreignArtistId"] is null && !string.IsNullOrEmpty(target.MusicBrainzArtistId))
            artist["foreignArtistId"] = target.MusicBrainzArtistId;

        // Used when Lidarr does not have the artist yet. The list of albums to monitor wins
        // over the monitoring mode, so the artist stays monitored with this album only.
        artist["qualityProfileId"] = route.QualityProfileId;
        artist["metadataProfileId"] = route.MetadataProfileId;
        artist["rootFolderPath"] = route.RootFolderPath;
        artist["monitored"] = true;
        artist["monitorNewItems"] = "none";
        artist["addOptions"] = new JsonObject
        {
            ["monitor"] = "missing",
            ["albumsToMonitor"] = new JsonArray(target.MusicBrainzReleaseGroupId),
            ["searchForMissingAlbums"] = false
        };
        album["artist"] = artist;

        var added = await Api.PostAsync(connection, "album", album, cancellationToken);
        return added?["id"] is not null
            ? added
            : throw new InvalidOperationException("The service returned no identifier.");
    }

    /// <summary>
    /// Makes <paramref name="editionId"/> the edition Lidarr looks for, when it lists it: Lidarr
    /// would otherwise pick one itself, often the one with the most tracks. Any edition of the
    /// album is still taken (<c>anyReleaseOk</c>), so a download of another one is not refused.
    /// False when nothing changes.
    /// </summary>
    internal static bool PointAtEdition(JsonNode album, string? editionId)
    {
        if (string.IsNullOrEmpty(editionId)
            || album["releases"] is not JsonArray releases
            || !releases.Any(r => IsEdition(r, editionId)))
        {
            return false;
        }

        var changed = false;
        foreach (var release in releases.OfType<JsonObject>())
        {
            var wanted = IsEdition(release, editionId);
            if (IsTrue(release["monitored"]) != wanted)
            {
                release["monitored"] = wanted;
                changed = true;
            }
        }

        if (!IsTrue(album["anyReleaseOk"]))
        {
            album["anyReleaseOk"] = true;
            changed = true;
        }

        return changed;
    }

    private static bool IsEdition(JsonNode? release, string editionId) =>
        string.Equals(TextOf(release?["foreignReleaseId"]), editionId, StringComparison.OrdinalIgnoreCase);

    // An album is only fetched when it and its artist are monitored.
    private async Task MonitorAsync(ArrConnection connection, JsonNode album, string? editionId, CancellationToken cancellationToken)
    {
        // The edition of an album Lidarr already has files of is left alone.
        if (IntOf(album["statistics"]?["trackFileCount"]) == 0 && PointAtEdition(album, editionId))
        {
            await Api.PutAsync(
                connection, $"album/{album["id"]!.GetValue<int>().ToString(CultureInfo.InvariantCulture)}", album, cancellationToken);
        }

        if (album["monitored"]?.GetValue<bool>() != true)
        {
            await Api.PutAsync(
                connection,
                "album/monitor",
                new JsonObject { ["albumIds"] = new JsonArray(album["id"]!.GetValue<int>()), ["monitored"] = true },
                cancellationToken);
        }

        if (album["artistId"]?.GetValue<int>() is not { } artistId)
            return;

        var artist = await Api.GetAsync(connection, $"artist/{artistId.ToString(CultureInfo.InvariantCulture)}", cancellationToken) as JsonObject;
        if (artist is null || artist["monitored"]?.GetValue<bool>() == true)
            return;

        artist["monitored"] = true;
        await Api.PutAsync(connection, $"artist/{artistId.ToString(CultureInfo.InvariantCulture)}", artist, cancellationToken);
    }
}
