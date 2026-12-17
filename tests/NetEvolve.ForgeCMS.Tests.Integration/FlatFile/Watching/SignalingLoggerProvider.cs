namespace NetEvolve.ForgeCMS.Tests.Integration.FlatFile.Watching;

using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

/// <summary>Collects formatted log messages and signals each new one so a test can wait for a log line.</summary>
internal sealed class SignalingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<(LogLevel Level, string Message)> _entries = new();
    private readonly SemaphoreSlim _added = new(0);

    public IEnumerable<(LogLevel Level, string Message)> Entries => [.. _entries];

    public ILogger CreateLogger(string categoryName) => new SignalingLogger(this);

    public async Task WaitForAsync(LogLevel level, string fragment, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        while (!Entries.Any(e => e.Level == level && e.Message.Contains(fragment, StringComparison.Ordinal)))
        {
            try
            {
                await _added.WaitAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"No {level} log line containing '{fragment}'.");
            }
        }
    }

    public void Dispose() => _added.Dispose();

    private sealed class SignalingLogger(SignalingLoggerProvider owner) : ILogger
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
        )
        {
            owner._entries.Enqueue((logLevel, formatter(state, exception)));
            _ = owner._added.Release();
        }
    }
}
