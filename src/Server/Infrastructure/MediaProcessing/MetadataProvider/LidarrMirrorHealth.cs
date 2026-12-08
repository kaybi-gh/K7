using System.Collections.Concurrent;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>
/// What the server remembers of the metadata server of Lidarr between two calls: whether it is
/// worth asking, and the artists it just answered. One for the whole server.
/// </summary>
public sealed class LidarrMirrorHealth(TimeProvider timeProvider)
{
    /// <summary>Failures in a row before the server is left alone. One slow answer is not an outage.</summary>
    public const int FailuresBeforeRest = 3;

    private const int MaxRemembered = 300;

    private static readonly TimeSpan _rest = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _longestRest = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan _remembered = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, (object Value, long ExpiresAtTicks)> _answers = new(StringComparer.OrdinalIgnoreCase);
    private int _failures;
    private long _restingUntilTicks;

    /// <summary>False while the server is left alone: it is not asked on every call when it is away.</summary>
    public bool IsAvailable => timeProvider.GetUtcNow().UtcTicks >= Interlocked.Read(ref _restingUntilTicks);

    public void Succeeded() => Interlocked.Exchange(ref _failures, 0);

    public void Failed()
    {
        if (Interlocked.Increment(ref _failures) >= FailuresBeforeRest)
            RestFor(_rest);
    }

    /// <summary>Leaves the server alone for the time it asked for, within reason.</summary>
    public void RestFor(TimeSpan? duration)
    {
        var rest = duration is { } asked && asked > TimeSpan.Zero ? asked : _rest;
        if (rest > _longestRest)
            rest = _longestRest;

        Interlocked.Exchange(ref _failures, 0);
        Interlocked.Exchange(ref _restingUntilTicks, (timeProvider.GetUtcNow() + rest).UtcTicks);
    }

    /// <summary>An answer read a moment ago: a page asks for the same artist several times in a row.</summary>
    internal T? Recall<T>(string key)
        where T : class =>
        _answers.TryGetValue(key, out var kept) && kept.ExpiresAtTicks > timeProvider.GetUtcNow().UtcTicks
            ? kept.Value as T
            : null;

    internal void Remember(string key, object value)
    {
        if (_answers.Count >= MaxRemembered)
            _answers.Clear();

        _answers[key] = (value, (timeProvider.GetUtcNow() + _remembered).UtcTicks);
    }
}
