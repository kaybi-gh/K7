using System.Text;
using K7.Shared.Diagnostics;
using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.Services.Diagnostics;

public sealed class ClientDiagnosticLog(IClientLogDurableStore store) : IClientDiagnosticLog
{
    private readonly object _gate = new();
    private string? _key;

    public string? RedactionKey
    {
        get
        {
            lock (_gate)
                return _key;
        }
    }

    public void SetRedactionKey(string? key)
    {
        lock (_gate)
            _key = string.IsNullOrWhiteSpace(key) ? null : key;
    }

    public void Write(LogLevel level, string category, string message, Exception? exception)
    {
        string key;
        lock (_gate)
            key = _key ?? "";

        var line = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff zzz")
            + " ["
            + level.ToString()[..Math.Min(3, level.ToString().Length)].ToUpperInvariant()
            + "] "
            + category
            + " "
            + DiagnosticRedactor.Redact(message, key);

        if (exception is not null)
        {
            line += "\n" + DiagnosticRedactor.Redact(exception.ToString(), key);
        }

        store.Append(line);
    }

    public Task<string> ReadAsync(CancellationToken cancellationToken = default) =>
        store.ReadAsync(cancellationToken);
}

public sealed class MemoryClientLogStore : IClientLogDurableStore
{
    private readonly StringBuilder _text = new();
    private readonly object _gate = new();

    public void Append(string line)
    {
        lock (_gate)
        {
            _text.Append(line).Append('\n');
            if (_text.Length > 1_000_000)
                _text.Remove(0, _text.Length - 1_000_000);
        }
    }

    public Task<string> ReadAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
            return Task.FromResult(_text.ToString());
    }
}

public sealed class EmptyDiagnosticExtraLogs : IDiagnosticExtraLogs
{
    public string? ReadAuthLog() => null;
    public string? ReadJsExceptionsLog() => null;
}
