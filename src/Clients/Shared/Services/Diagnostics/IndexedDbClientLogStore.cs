using System.Text;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.Services.Diagnostics;

public sealed class IndexedDbClientLogStore(IJSRuntime js) : IClientLogDurableStore
{
    private readonly StringBuilder _pending = new();
    private readonly object _gate = new();
    private int _flushing;

    public void Append(string line)
    {
        lock (_gate)
            _pending.Append(line).Append('\n');

        _ = FlushAsync();
    }

    public async Task<string> ReadAsync(CancellationToken cancellationToken = default)
    {
        await FlushAsync();
        try
        {
            return await js.InvokeAsync<string>("K7.clientLog.read", cancellationToken) ?? "";
        }
        catch (Exception)
        {
            lock (_gate)
                return _pending.ToString();
        }
    }

    private async Task FlushAsync()
    {
        if (Interlocked.CompareExchange(ref _flushing, 1, 0) != 0)
            return;

        string batch;
        lock (_gate)
        {
            batch = _pending.ToString();
            _pending.Clear();
        }

        if (batch.Length == 0)
        {
            Interlocked.Exchange(ref _flushing, 0);
            return;
        }

        try
        {
            await js.InvokeVoidAsync("K7.clientLog.append", batch);
        }
        catch (Exception)
        {
            lock (_gate)
                _pending.Insert(0, batch);
        }
        finally
        {
            Interlocked.Exchange(ref _flushing, 0);
        }
    }
}
