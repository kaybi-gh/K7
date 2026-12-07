namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// Lets one request be created or accepted at a time. A title has one open request and an
/// account has a quota: both are read, then written, and two callers reading at once would
/// both pass. The database refuses a second open request of a title on its own; the gate
/// keeps the quota and the albums of an artist from being counted twice as well.
/// </summary>
public sealed class MediaRequestGate
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task<IDisposable> EnterAsync(CancellationToken cancellationToken = default)
    {
        await _semaphore.WaitAsync(cancellationToken);
        return new Releaser(_semaphore);
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
                semaphore.Release();
        }
    }
}
