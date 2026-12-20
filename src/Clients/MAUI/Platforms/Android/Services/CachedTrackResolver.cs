using System.Collections.Concurrent;
using AndroidX.Media3.DataSource;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using Microsoft.Extensions.Logging;
using Uri = Android.Net.Uri;

namespace K7.Clients.MAUI.Platforms.Android.Services;

/// <summary>
/// Picks the cached file or the server stream when ExoPlayer opens a track. Android Auto playlists
/// set every URL when the list is built, before the music cache has fetched the next tracks.
/// The MediaItem custom cache key carries the indexed file id.
/// </summary>
internal sealed class CachedTrackResolver(
    IOfflineMediaStore offlineStore,
    IStreamUriService streamUriService,
    ILogger? logger) : Java.Lang.Object, ResolvingDataSource.IResolver
{
    // One choice per URL: a retry or a seek reopens the track at a byte offset, and the cached
    // file may not have the same bytes as the stream. Null keeps the original URL.
    private readonly ConcurrentDictionary<string, string?> _choices = new(StringComparer.Ordinal);

    public DataSpec? ResolveDataSpec(DataSpec? dataSpec)
    {
        if (dataSpec?.Uri is not { } uri || !Guid.TryParse(dataSpec.Key, out var indexedFileId))
            return dataSpec;

        var isFile = uri.Scheme == "file";
        if (isFile && File.Exists(uri.Path))
            return dataSpec;

        var original = uri.ToString()!;
        if (!_choices.TryGetValue(original, out var choice))
        {
            try
            {
                // Media3 calls this on a loader thread, where blocking is allowed.
                choice = Task.Run(() => isFile
                    ? GetStreamUrlAsync(indexedFileId)
                    : GetCachedFileUrlAsync(indexedFileId)).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Could not resolve the source of track {IndexedFileId}", indexedFileId);
                return dataSpec;
            }

            _choices[original] = choice;
            if (choice is not null)
                logger?.LogInformation("Track {IndexedFileId} plays from the {Source}", indexedFileId, LocalPlaybackUrl.IsLocalFile(choice) ? "device" : "server");
        }

        if (choice is null)
            return dataSpec;

        var chosen = Uri.Parse(choice)!;
        return chosen.Scheme == "file" && !File.Exists(chosen.Path) ? dataSpec : dataSpec.WithUri(chosen);
    }

    private async Task<string?> GetCachedFileUrlAsync(Guid indexedFileId)
    {
        var item = await offlineStore.GetByIndexedFileIdAsync(indexedFileId);
        return item is not null && File.Exists(item.MediaLocalPath)
            ? Uri.FromFile(new Java.IO.File(item.MediaLocalPath))!.ToString()
            : null;
    }

    private async Task<string?> GetStreamUrlAsync(Guid indexedFileId)
    {
        var session = await streamUriService.GetOrCreateSessionAsync(indexedFileId);
        return session.Source?.Uri.AbsoluteUri;
    }
}
