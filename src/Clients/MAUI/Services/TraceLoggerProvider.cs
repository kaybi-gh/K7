using Microsoft.Extensions.Logging;

namespace K7.Clients.MAUI.Services;

/// <summary>
/// Opt-in diagnostics (<c>-p:K7TraceExceptions=true</c>): every log line of Blazor, the
/// BlazorWebView IPC and JS interop, down to Debug, goes to <c>adb logcat -s K7-Trace</c>.
/// The Release logger only forwards errors, and the WebView IPC drops exceptions of its
/// fire-and-forget message handling, so a stalled first render leaves no other trace.
/// </summary>
public sealed class TraceLoggerProvider : ILoggerProvider
{
    private static readonly string[] Prefixes =
    [
        "Microsoft.AspNetCore.Components",
        "Microsoft.JSInterop",
        "Microsoft.Maui"
    ];

    public ILogger CreateLogger(string categoryName) => new TraceLogger(categoryName);

    public void Dispose()
    {
    }

    /// <summary>One line per exception thrown, caught or not.</summary>
    public static void Write(string line) => MauiStartupTrace.WriteTrace(line);

    private sealed class TraceLogger(string category) : ILogger
    {
        private readonly bool _enabled = Prefixes.Any(prefix => category.StartsWith(prefix, StringComparison.Ordinal));

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => _enabled && logLevel >= LogLevel.Debug;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            var line = logLevel + " " + category + ": " + formatter(state, exception);
            if (exception is not null)
                line += " | " + exception;

            Write(line);
        }
    }
}
