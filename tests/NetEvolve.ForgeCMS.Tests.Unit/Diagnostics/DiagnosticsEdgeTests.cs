namespace NetEvolve.ForgeCMS.Tests.Unit.Diagnostics;

using Microsoft.Extensions.DependencyInjection;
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
}
