using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace SOFIA.IntegrationTests.Sunat;

// Collects every message and structured value written at any level
internal sealed class CapturingLoggerProvider : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        Entries.Enqueue(state.ToString() ?? string.Empty);
        return null;
    }

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Entries.Enqueue(formatter(state, exception));
        Entries.Enqueue(state?.ToString() ?? string.Empty);
        if (state is IEnumerable<KeyValuePair<string, object?>> values)
        {
            Entries.Enqueue(string.Join(";", values.Select(v => $"{v.Key}={v.Value}")));
        }

        if (exception is not null)
        {
            Entries.Enqueue(exception.ToString());
        }
    }

    public void Dispose()
    {
    }
}
