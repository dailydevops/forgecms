namespace NetEvolve.ForgeCMS.Tests.Unit.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Diagnostics;

public class DiagnosticsEdgeTests
{
    [Test]
    public async Task RenderWarnings_AreCappedPerPage_AndSnapshotsAreCopies()
    {
        var warnings = new RenderWarnings("docs/a.md");
        for (var i = 0; i < ContentDiagnosticsCollector.MaxPerSource + 50; i++)
        {
            warnings.Add(ContentDiagnosticCodes.UnknownSlot, $"m{i}");
        }

        var first = warnings.Snapshot();
        warnings.Add(ContentDiagnosticCodes.UnknownSlot, "late");

        _ = await Assert.That(first.Count).IsEqualTo(ContentDiagnosticsCollector.MaxPerSource);
        _ = await Assert.That(warnings.Snapshot().Count).IsEqualTo(ContentDiagnosticsCollector.MaxPerSource);
        _ = await Assert.That(first.All(e => e.SourcePath == "docs/a.md")).IsTrue();
    }

    [Test]
    public async Task DroppedCount_SaturatesInsteadOfOverflowing()
    {
        var collector = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);
        var many = Enumerable
            .Range(0, ContentDiagnosticsCollector.MaxPerSource + 1)
            .Select(i => new ContentDiagnosticEntry(
                ContentDiagnosticSeverity.Warning,
                "C",
                "x.md",
                null,
                null,
                $"m{i}"
            ))
            .ToList();

        collector.ReplaceAll("a", many, int.MaxValue);

        _ = await Assert.That(collector.DroppedCount).IsEqualTo(int.MaxValue);
    }

    [Test]
    public async Task GetEntries_ForAnUnknownPath_IsEmpty()
    {
        var collector = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);
        collector.ReplaceAll("a", [new(ContentDiagnosticSeverity.Warning, "C", "x.md", null, null, "m")]);

        _ = await Assert.That(collector.GetEntries("other.md")).IsEmpty();
    }

    [Test]
    public async Task LinkChecker_WithoutStores_ReportsNothing_AndIgnoresRequestsAfterDispose(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = new ServiceCollection().BuildServiceProvider();
        var collector = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);
        var checker = new ContentLinkChecker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            collector,
            NullLogger<ContentLinkChecker>.Instance
        );

        await checker.RunAsync(ct);
        checker.Dispose();
        checker.Request();

        _ = await Assert.That(collector.GetEntries()).IsEmpty();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await checker.RunAsync(new CancellationToken(true))
        );
    }

    [Test]
    public async Task LinkChecker_DisposedRightAfterARequest_EndsQuietly_AndNeverSpins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var provider = new ServiceCollection().BuildServiceProvider();
        var collector = new ContentDiagnosticsCollector(NullLogger<ContentDiagnosticsCollector>.Instance);
        var logger = new CountingLogger();
        for (var i = 0; i < 200; i++)
        {
            var checker = new ContentLinkChecker(
                provider.GetRequiredService<IServiceScopeFactory>(),
                collector,
                logger
            );
            checker.Request();
            checker.Dispose();
        }

        // A loop that fails on the disposed token and retries would log without end.
        await Task.Delay(500, ct);
        var before = logger.Count;
        await Task.Delay(200, ct);

        _ = await Assert.That(logger.Count).IsEqualTo(0);
        _ = await Assert.That(logger.Count).IsEqualTo(before);
    }

    private sealed class CountingLogger : ILogger<ContentLinkChecker>
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => _ = Interlocked.Increment(ref _count);
    }
}
