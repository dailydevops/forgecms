namespace NetEvolve.ForgeCMS.Tests.Integration.EndToEnd;

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

/// <summary>Collects the console lines the AppHost forwards from the sample process (category <c>...Resources.sample</c>).</summary>
internal sealed class LineCapture(ConcurrentQueue<string> lines) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) =>
        categoryName.EndsWith("Resources.sample", StringComparison.Ordinal) ? new Capture(lines) : NullLogger();

    private static Microsoft.Extensions.Logging.Abstractions.NullLogger NullLogger() =>
        Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    public void Dispose() { }

    private sealed class Capture(ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => lines.Enqueue(formatter(state, exception));
    }
}
