using System.Collections.Concurrent;
using System.Threading.Channels;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// The titles each configured service (Radarr, Sonarr, Lidarr) watches for on its own and has
/// no file of yet, read from the whole library of the service by <see cref="MediaServiceLibraryRefresher"/>.
/// The pages read it from memory only: a grid of titles never calls a service. A service never
/// read, or not read for <see cref="MaxAge"/>, says nothing: the state of its titles is unknown.
/// One list per service, keyed by its id and its address, so several services of one kind add up.
/// </summary>
public sealed class MediaServiceLibraryIndex(TimeProvider timeProvider)
{
    /// <summary>A list older than this (a service unreachable since) is no longer believed.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(2);

    private readonly ConcurrentDictionary<string, Snapshot> _snapshots = new(StringComparer.Ordinal);

    private readonly Channel<bool> _refresh = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public static string KeyOf(MediaServiceDto service) => $"{service.Id}|{service.BaseUrl}";

    /// <summary>The titles among <paramref name="keys"/> that a service watches for.</summary>
    public IReadOnlySet<ExternalTitleKey> FindWanted(IEnumerable<ExternalTitleKey> keys)
    {
        var now = timeProvider.GetUtcNow();
        var fresh = _snapshots.Values.Where(s => now - s.ReadAt < MaxAge).ToList();
        if (fresh.Count == 0)
            return new HashSet<ExternalTitleKey>();

        return keys
            .Where(key => fresh.Any(s => s.Titles.Contains(Normalize(key.MediaType, key.ExternalId))))
            .ToHashSet();
    }

    /// <summary>Replaces the list of one service.</summary>
    public void Set(string serviceKey, IEnumerable<MediaServiceTitle> titles) =>
        _snapshots[serviceKey] = new Snapshot(
            titles.Select(t => Normalize(t.MediaType, t.ExternalId)).ToHashSet(),
            timeProvider.GetUtcNow());

    /// <summary>Forgets the lists of the services that are no longer configured.</summary>
    public void Retain(IReadOnlyCollection<string> serviceKeys)
    {
        foreach (var key in _snapshots.Keys.Where(k => !serviceKeys.Contains(k)))
            _snapshots.TryRemove(key, out _);
    }

    /// <summary>Asks for the lists to be read again soon: a request was handed over, or the services changed.</summary>
    public void RequestRefresh() => _refresh.Writer.TryWrite(true);

    /// <summary>Returns when someone called <see cref="RequestRefresh"/>, or after <paramref name="timeout"/>.</summary>
    public async Task WaitForRefreshAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);
        try
        {
            await _refresh.Reader.ReadAsync(linked.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }

    // A MusicBrainz id may come in either case; a TMDb id is digits.
    private static (MediaType, string) Normalize(MediaType mediaType, string externalId) =>
        (mediaType, externalId.Trim().ToLowerInvariant());

    private sealed record Snapshot(HashSet<(MediaType, string)> Titles, DateTimeOffset ReadAt);
}
