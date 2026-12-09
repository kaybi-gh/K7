using System.Collections.Concurrent;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Keeps what a media service answered for everybody for a short time, and shares one read
/// between the callers that ask the same thing at once: the download queue of a Radarr is read
/// once for every page that shows a progress, not once per page. Keys name the service (its id
/// and address), so several services of one kind never share an entry.
/// </summary>
public sealed class MediaServiceSnapshotCache(TimeProvider timeProvider)
{
    /// <summary>A shared read is not cancelled by a caller that left: it stops after this long.</summary>
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(20);

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Lazy<Task<object?>>> _reads = new(StringComparer.Ordinal);

    /// <summary>
    /// The value kept under <paramref name="key"/> when it is younger than <paramref name="lifetime"/>,
    /// else the result of <paramref name="read"/>, which is kept. A read that throws is not kept.
    /// </summary>
    public async Task<T> GetOrReadAsync<T>(
        string key,
        TimeSpan lifetime,
        Func<CancellationToken, Task<T>> read,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        if (_entries.TryGetValue(key, out var entry) && now - entry.ReadAt < lifetime)
            return (T)entry.Value!;

        var shared = _reads.GetOrAdd(key, k => new Lazy<Task<object?>>(() => ReadAsync(k, read)));
        return (T)(await shared.Value.WaitAsync(cancellationToken))!;
    }

    /// <summary>Forgets what was kept for the keys that start with <paramref name="prefix"/>.</summary>
    public void Invalidate(string prefix)
    {
        foreach (var key in _entries.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)))
            _entries.TryRemove(key, out _);
    }

    private async Task<object?> ReadAsync<T>(string key, Func<CancellationToken, Task<T>> read)
    {
        try
        {
            using var timeout = new CancellationTokenSource(ReadTimeout);
            var value = await read(timeout.Token);
            _entries[key] = new Entry(value, timeProvider.GetUtcNow());
            return value;
        }
        finally
        {
            _reads.TryRemove(key, out _);
        }
    }

    private sealed record Entry(object? Value, DateTimeOffset ReadAt);
}
