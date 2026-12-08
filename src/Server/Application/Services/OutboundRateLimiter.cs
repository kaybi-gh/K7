using System.Collections.Concurrent;

namespace K7.Server.Application.Services;

public class OutboundRateLimiter
{
    private static readonly TimeSpan _yieldDelay = TimeSpan.FromMilliseconds(50);
    private static readonly AsyncLocal<bool> _background = new();
    private readonly ConcurrentDictionary<string, HostRateState> _hosts = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeProvider _timeProvider;

    public OutboundRateLimiter(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Marks the work that follows, until the result is disposed, as work nobody is waiting
    /// for: a list read ahead, a daily check. The calls it makes are then never
    /// <c>interactive</c>, whatever the code that sends them says, and let the pages go first.
    /// </summary>
    public static IDisposable BeginBackground()
    {
        var before = _background.Value;
        _background.Value = true;
        return new BackgroundScope(before);
    }

    public Task WaitAsync(string host, CancellationToken cancellationToken = default) =>
        WaitAsync(host, interactive: false, cancellationToken);

    /// <summary>
    /// Waits for the turn of a call to <paramref name="host"/>. An <paramref name="interactive"/>
    /// call is one somebody is waiting in front of a page for: it goes before the calls of the
    /// background work, which let it pass even when they queued first.
    /// </summary>
    public async Task WaitAsync(string host, bool interactive, CancellationToken cancellationToken = default)
    {
        if (!_hosts.TryGetValue(host, out var state))
        {
            return;
        }

        interactive = interactive && !_background.Value;
        if (interactive)
        {
            Interlocked.Increment(ref state.InteractiveWaiting);
        }

        var counted = interactive;
        try
        {
            while (true)
            {
                await state.Semaphore.WaitAsync(cancellationToken);
                if (interactive || Volatile.Read(ref state.InteractiveWaiting) == 0)
                {
                    break;
                }

                state.Semaphore.Release();
                await Task.Delay(_yieldDelay, _timeProvider, cancellationToken);
            }
        }
        catch
        {
            if (counted)
            {
                Interlocked.Decrement(ref state.InteractiveWaiting);
            }

            throw;
        }

        try
        {
            if (counted)
            {
                Interlocked.Decrement(ref state.InteractiveWaiting);
            }

            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var earliest = state.LastRequestTime + state.MinInterval;

            // If a Retry-After was received, respect it
            if (state.RetryAfter > earliest)
            {
                earliest = state.RetryAfter;
            }

            var delay = earliest - now;
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, _timeProvider, cancellationToken);
            }

            state.LastRequestTime = _timeProvider.GetUtcNow().UtcDateTime;
        }
        finally
        {
            state.Semaphore.Release();
        }
    }

    public void ReportRetryAfter(string host, TimeSpan retryAfter)
    {
        if (_hosts.TryGetValue(host, out var state))
        {
            state.RetryAfter = _timeProvider.GetUtcNow().UtcDateTime + retryAfter;
        }
    }

    public void ConfigureHost(string host, TimeSpan minInterval)
    {
        _hosts[host] = new HostRateState(minInterval);
    }

    private sealed class BackgroundScope(bool before) : IDisposable
    {
        public void Dispose() => _background.Value = before;
    }

    private sealed class HostRateState
    {
#pragma warning disable SA1401 // Read and written with Interlocked, which needs a field.
        public int InteractiveWaiting;
#pragma warning restore SA1401

        public SemaphoreSlim Semaphore { get; } = new(1, 1);
        public TimeSpan MinInterval { get; }
        public DateTime LastRequestTime { get; set; } = DateTime.MinValue;
        public DateTime RetryAfter { get; set; } = DateTime.MinValue;

        public HostRateState(TimeSpan minInterval)
        {
            MinInterval = minInterval;
        }
    }
}
