namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

public class SearchRequestLogTests
{
    private const string Marker = "needle-synthetic";
    private const string HostingCategory = "Microsoft.AspNetCore.Hosting.Diagnostics";

    [Test]
    public async Task FrameworkRequestLine_NamesTheQuery_ButTheCoreCategoriesDoNot(CancellationToken ct)
    {
        // Documents what the framework writes by design: this test passes before any docs or sample change.
        ct.ThrowIfCancellationRequested();
        using var log = new CategoryLog();
        await using var host = await StartAsync(log, filter: false, ct);

        var response = await host.GetAsync("/search", $"q={Marker}", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert
            .That(log.Messages(HostingCategory).Any(m => m.Contains(Marker, StringComparison.Ordinal)))
            .IsTrue();
        _ = await Assert
            .That(log.CoreMessages().Any(m => m.Contains(Marker, StringComparison.OrdinalIgnoreCase)))
            .IsFalse();
    }

    [Test]
    public async Task RecommendedFilter_KeepsTheQueryOutOfEveryLogEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var log = new CategoryLog();
        await using var host = await StartAsync(log, filter: true, ct);

        var response = await host.GetAsync("/search", $"q={Marker}", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(log.All().Any(m => m.Contains(Marker, StringComparison.OrdinalIgnoreCase))).IsFalse();
    }

    private static Task<Routing.RoutingHost> StartAsync(CategoryLog log, bool filter, CancellationToken ct) =>
        SearchHost.StartAsync(
            ct,
            services: s =>
            {
                s.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider>(log));
                if (filter)
                {
                    _ = s.Configure<LoggerFilterOptions>(o =>
                        o.Rules.Add(new LoggerFilterRule(null, HostingCategory, LogLevel.Warning, null))
                    );
                }
            },
            silenceFramework: false
        );

    private sealed class CategoryLog : ILoggerProvider
    {
        private readonly Lock _gate = new();
        private readonly List<(string Category, string Message)> _entries = [];

        public IEnumerable<string> All() => Snapshot().Select(e => e.Message);

        public IEnumerable<string> Messages(string category) =>
            Snapshot().Where(e => e.Category == category).Select(e => e.Message);

        public IEnumerable<string> CoreMessages() =>
            Snapshot()
                .Where(e => e.Category.StartsWith("NetEvolve.ForgeCMS", StringComparison.Ordinal))
                .Select(e => e.Message);

        public ILogger CreateLogger(string categoryName) => new Sink(this, categoryName);

        public void Dispose() { }

        private List<(string Category, string Message)> Snapshot()
        {
            lock (_gate)
            {
                return [.. _entries];
            }
        }

        private sealed class Sink(CategoryLog owner, string category) : ILogger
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
                ArgumentNullException.ThrowIfNull(formatter);
                lock (owner._gate)
                {
                    owner._entries.Add((category, formatter(state, exception)));
                }
            }
        }
    }
}
