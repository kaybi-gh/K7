using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.Services.Diagnostics;

public interface IClientDiagnosticLog
{
    void SetRedactionKey(string? key);
    string? RedactionKey { get; }
    void Write(LogLevel level, string category, string message, Exception? exception);
    Task<string> ReadAsync(CancellationToken cancellationToken = default);
}

public interface IClientLogDurableStore
{
    void Append(string line);
    Task<string> ReadAsync(CancellationToken cancellationToken = default);
}

public interface IDiagnosticExtraLogs
{
    string? ReadAuthLog();
    string? ReadJsExceptionsLog();
}

public interface IDiagnosticReportSaver
{
    Task SaveAsync(byte[] bytes, string fileName, CancellationToken cancellationToken = default);
}
