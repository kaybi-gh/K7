using Microsoft.Extensions.Logging;

namespace K7.Clients.Shared.Services.Diagnostics;

public sealed class ClientDiagnosticLoggerProvider(IClientDiagnosticLog log) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new DiagnosticLogger(categoryName, log);

    public void Dispose()
    {
    }

    private sealed class DiagnosticLogger(string category, IClientDiagnosticLog log) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel)
        {
            if (category.StartsWith("K7.", StringComparison.Ordinal))
                return logLevel >= LogLevel.Information;

            return logLevel >= LogLevel.Warning;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            log.Write(logLevel, category, formatter(state, exception), null);
        }
    }
}
