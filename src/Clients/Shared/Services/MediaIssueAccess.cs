using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Services;

/// <summary>
/// Whether the signed-in user can be offered "Report a problem". The answer comes from the
/// server (switch plus capability, overrides included) and is kept for a short while so
/// menus do not ask on every open.
/// </summary>
public interface IMediaIssueAccess
{
    Task<bool> CanReportAsync(CancellationToken cancellationToken = default);

    /// <summary>Forget the cached answer, e.g. after the server switch changed.</summary>
    void Invalidate();
}

public sealed class MediaIssueAccess(IDiscoveryService discoveryService) : IMediaIssueAccess
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(1);

    private readonly object _lock = new();
    private Task<bool>? _pending;
    private DateTimeOffset _fetchedAt;

    public Task<bool> CanReportAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (_pending is not null && DateTimeOffset.UtcNow - _fetchedAt < CacheDuration)
                return _pending;

            _fetchedAt = DateTimeOffset.UtcNow;
            _pending = FetchAsync(cancellationToken);
            return _pending;
        }
    }

    public void Invalidate()
    {
        lock (_lock)
            _pending = null;
    }

    private async Task<bool> FetchAsync(CancellationToken cancellationToken)
    {
        try
        {
            return (await discoveryService.GetDiscoveryAvailabilityAsync(cancellationToken)).IssuesEnabled;
        }
        catch (Exception)
        {
            // Reporting is an extra: when the answer is unknown, do not offer it.
            Invalidate();
            return false;
        }
    }
}
