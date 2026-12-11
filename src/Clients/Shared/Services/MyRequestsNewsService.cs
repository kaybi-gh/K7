using K7.Clients.Shared.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.SignalR.Client;

namespace K7.Clients.Shared.Services;

/// <summary>
/// What the avatar says about the requests of the account: whether "My requests" is offered
/// (requests or problem reports are on for it) and how many of its requests were refused,
/// failed or arrived since it last opened the page. The server keeps when it last looked, so
/// the number is the same on every device. A request that changes is pushed by the hub
/// (<see cref="K7HubClient.MediaRequestUpdated"/>): the number follows without polling. While
/// the page is open, a change is seen at once.
/// </summary>
public sealed class MyRequestsNewsService : IDisposable
{
    private readonly IDiscoveryService _discovery;
    private readonly K7HubClient _hub;
    private int _viewers;
    private bool _requestsEnabled;

    public MyRequestsNewsService(IDiscoveryService discovery, K7HubClient hub)
    {
        _discovery = discovery;
        _hub = hub;
        _hub.MediaRequestUpdated += OnMediaRequestUpdated;
        _hub.ConnectionStateChanged += OnConnectionStateChanged;
    }

    public event Action? Changed;

    /// <summary>The account may use requests or report problems: "My requests" is offered.</summary>
    public bool Shown { get; private set; }

    /// <summary>The requests refused, failed or arrived since the account last opened "My requests".</summary>
    public int Count { get; private set; }

    /// <summary>
    /// Reads again what the account may use and the number. A server out of reach keeps what
    /// was known: the entry does not vanish offline.
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var availability = await _discovery.GetDiscoveryAvailabilityAsync(cancellationToken);
            _requestsEnabled = availability.RequestsEnabled;
            var shown = availability.RequestsEnabled || availability.IssuesEnabled;
            Update(shown, shown ? Count : 0);
            await RefreshCountAsync(cancellationToken);
        }
        catch (HttpRequestException)
        {
        }
    }

    /// <summary>
    /// The page "My requests" is on screen: its requests are seen now and while it stays open.
    /// Dispose the result when the page closes.
    /// </summary>
    public IDisposable BeginViewing()
    {
        Interlocked.Increment(ref _viewers);
        MarkSeenAsync().FireAndForget();
        return new Viewing(this);
    }

    /// <summary>Nobody is signed in any more: nothing to show until the next account is read.</summary>
    public void Reset()
    {
        _requestsEnabled = false;
        Update(false, 0);
    }

    public void Dispose()
    {
        _hub.MediaRequestUpdated -= OnMediaRequestUpdated;
        _hub.ConnectionStateChanged -= OnConnectionStateChanged;
    }

    private async Task RefreshCountAsync(CancellationToken cancellationToken = default)
    {
        if (!_requestsEnabled)
        {
            Update(Shown, 0);
            return;
        }

        if (Volatile.Read(ref _viewers) > 0)
        {
            await MarkSeenAsync(cancellationToken);
            return;
        }

        try
        {
            var news = await _discovery.GetMyMediaRequestNewsAsync(cancellationToken);
            Update(Shown, news.Count);
        }
        catch (HttpRequestException)
        {
        }
    }

    private async Task MarkSeenAsync(CancellationToken cancellationToken = default)
    {
        Update(Shown, 0);
        try
        {
            await _discovery.MarkMyMediaRequestsSeenAsync(cancellationToken);
        }
        catch (HttpRequestException)
        {
            // The next visit marks them again; the number already cleared on this device.
        }
    }

    private void Update(bool shown, int count)
    {
        if (shown == Shown && count == Count)
            return;

        Shown = shown;
        Count = count;
        Changed?.Invoke();
    }

    private void OnMediaRequestUpdated(MediaType mediaType, string externalId, MediaRequestStatus status)
    {
        if (Shown)
            RefreshCountAsync().FireAndForget();
    }

    // Back online: what changed meanwhile was not pushed.
    private void OnConnectionStateChanged(HubConnectionState state)
    {
        if (state == HubConnectionState.Connected && Shown)
            RefreshCountAsync().FireAndForget();
    }

    private void EndViewing() => Interlocked.Decrement(ref _viewers);

    private sealed class Viewing(MyRequestsNewsService owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                owner.EndViewing();
        }
    }
}
