namespace NetEvolve.ForgeCMS.Tests.Unit.Diagnostics;

using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Diagnostics;

public class ContentDiagnosticsCollectorTests
{
    private static ContentDiagnosticsCollector Create() => new(NullLogger<ContentDiagnosticsCollector>.Instance);

    private static ContentDiagnosticEntry Entry(
        string path,
        string message = "m",
        string code = "InvalidFrontMatter"
    ) => new(ContentDiagnosticSeverity.Warning, code, path, null, null, message);

    private static List<ContentDiagnosticEntry> Many(string path, int count, string prefix = "m") =>
        [.. Enumerable.Range(0, count).Select(i => Entry(path, $"{prefix}{i}"))];

    [Test]
    public async Task ReplaceForSource_ReplacesPerOwnerAndPath_AndEmptyRemoves()
    {
        var collector = Create();
        collector.ReplaceForSource("a", "x.md", [Entry("x.md", "one")]);
        collector.ReplaceForSource("a", "y.md", [Entry("y.md", "other")]);

        collector.ReplaceForSource("a", "x.md", [Entry("x.md", "two")]);

        _ = await Assert.That(collector.GetEntries("x.md").Select(e => e.Message)).IsEquivalentTo(["two"]);
        collector.ReplaceForSource("a", "x.md", []);
        _ = await Assert.That(collector.GetEntries("x.md")).IsEmpty();
        _ = await Assert.That(collector.GetEntries("y.md").Count).IsEqualTo(1);
    }

    [Test]
    public async Task ReplaceForSource_ForcesTheSourcePath()
    {
        var collector = Create();

        collector.ReplaceForSource("a", "x.md", [Entry("other.md")]);

        _ = await Assert.That(collector.GetEntries("x.md").Count).IsEqualTo(1);
        _ = await Assert.That(collector.GetEntries("other.md")).IsEmpty();
    }

    [Test]
    public async Task ReplaceAll_SwapsTheWholeSetOfOneOwnerOnly()
    {
        var collector = Create();
        collector.ReplaceAll("a", [Entry("x.md"), Entry("y.md")]);
        collector.ReplaceAll("b", [Entry("z.md")]);

        collector.ReplaceAll("a", [Entry("n.md")]);

        _ = await Assert.That(collector.GetEntries().Select(e => e.SourcePath)).IsEquivalentTo(["n.md", "z.md"]);
    }

    [Test]
    public async Task Entries_AreOrderedByPathCodeAndMessage_AndDuplicatesOfDifferentOwnersCollapse()
    {
        var collector = Create();
        collector.ReplaceAll("a", [Entry("b.md", "m"), Entry("a.md", "m")]);
        collector.ReplaceAll("b", [Entry("a.md", "m")]);

        var entries = collector.GetEntries();

        _ = await Assert.That(entries.Select(e => e.SourcePath)).IsEquivalentTo(["a.md", "b.md"]);
        _ = await Assert.That(entries[0].SourcePath).IsEqualTo("a.md");
    }

    [Test]
    public async Task PerSourceLimit_Is200_AndTheRestIsCounted()
    {
        var collector = Create();

        collector.ReplaceAll("a", Many("x.md", 1000));

        _ = await Assert.That(collector.GetEntries("x.md").Count).IsEqualTo(200);
        _ = await Assert.That(collector.DroppedCount).IsEqualTo(800);
    }

    [Test]
    public async Task PerSourceLimit_CountsEntriesOfAllOwners()
    {
        var collector = Create();
        collector.ReplaceAll("a", Many("x.md", 150, "a"));

        collector.ReplaceAll("b", Many("x.md", 150, "b"));

        _ = await Assert.That(collector.GetEntries("x.md").Count).IsEqualTo(200);
        _ = await Assert.That(collector.DroppedCount).IsEqualTo(100);
    }

    [Test]
    public async Task TotalLimit_Is5000_AndTheRestIsCounted()
    {
        var collector = Create();
        var entries = Enumerable.Range(0, 7000).Select(i => Entry($"f{i:D5}.md")).ToList();

        collector.ReplaceAll("a", entries);

        _ = await Assert.That(collector.GetEntries().Count).IsEqualTo(5000);
        _ = await Assert.That(collector.DroppedCount).IsEqualTo(2000);
    }

    [Test]
    public async Task TotalLimit_HoldsAcrossOwnersAndSources()
    {
        var collector = Create();
        collector.ReplaceAll("a", Enumerable.Range(0, 4990).Select(i => Entry($"a{i:D5}.md")).ToList());

        collector.ReplaceAll("b", Enumerable.Range(0, 50).Select(i => Entry($"b{i:D5}.md")).ToList());
        collector.ReplaceForSource("c", "c.md", [Entry("c.md")]);

        _ = await Assert.That(collector.GetEntries().Count).IsEqualTo(5000);
        _ = await Assert.That(collector.DroppedCount).IsEqualTo(41);
    }

    [Test]
    public async Task DroppedCount_FollowsTheReplacement()
    {
        var collector = Create();
        collector.ReplaceAll("a", Many("x.md", 300), droppedByReporter: 7);
        _ = await Assert.That(collector.DroppedCount).IsEqualTo(107);

        collector.ReplaceAll("a", Many("x.md", 3));

        _ = await Assert.That(collector.DroppedCount).IsEqualTo(0);
    }

    [Test]
    public async Task Text_IsCleanedAndLimitedOnTheWayIn()
    {
        var collector = Create();
        var entry = new ContentDiagnosticEntry(
            ContentDiagnosticSeverity.Warning,
            "Code\r\n",
            "docs/evil\u001b\u202e.md",
            0,
            -3,
            "line\r\nbreak " + new string('y', 5000)
        );

        collector.ReplaceAll("a", [entry]);

        var stored = collector.GetEntries().Single();
        _ = await Assert.That(stored.Message.Length).IsLessThanOrEqualTo(500);
        _ = await Assert.That((stored.Code + stored.SourcePath + stored.Message).Any(char.IsControl)).IsFalse();
        _ = await Assert.That(stored.SourcePath).IsEqualTo("docs/evil??.md");
        _ = await Assert.That(stored.Line).IsNull();
        _ = await Assert.That(stored.Column).IsNull();
    }

    [Test]
    public async Task Filter_CleansTheQuery()
    {
        var collector = Create();
        collector.ReplaceAll("a", [Entry("docs/a\nb.md")]);

        _ = await Assert.That(collector.GetEntries("docs/a\nb.md").Count).IsEqualTo(1);
    }

    [Test]
    public async Task HostileInput_NeverThrows_AndKeepsTheState()
    {
        var collector = Create();
        collector.ReplaceAll("a", [Entry("x.md")]);

        collector.ReplaceAll(null!, null!);
        collector.ReplaceForSource(null!, null!, null!);
        collector.ReplaceAll("a", [null!, Entry("y.md")], -5);
        collector.ReplaceAll("a", new ThrowingCollection());

        _ = await Assert.That(collector.GetEntries().Select(e => e.SourcePath)).IsEquivalentTo(["y.md"]);
        _ = await Assert.That(collector.DroppedCount).IsEqualTo(0);
    }

    [Test]
    public async Task NotifyIndexRebuilt_WithoutAProvider_OrWithAFailingOne_NeverThrows()
    {
        var plain = Create();
        var failing = new ContentDiagnosticsCollector(
            NullLogger<ContentDiagnosticsCollector>.Instance,
            new ThrowingProvider()
        );

        plain.NotifyIndexRebuilt();
        failing.NotifyIndexRebuilt();

        _ = await Assert.That(failing.GetEntries()).IsEmpty();
    }

    [Test]
    public async Task Snapshots_AreStable()
    {
        var collector = Create();
        collector.ReplaceAll("a", [Entry("x.md")]);
        var snapshot = collector.GetEntries();

        collector.ReplaceAll("a", []);

        _ = await Assert.That(snapshot.Count).IsEqualTo(1);
        _ = await Assert.That(collector.GetEntries()).IsEmpty();
    }

    [Test]
    public async Task ConcurrentWritersAndReaders_KeepTheLimits_AndNeverSeeAHalfSwappedSet(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var collector = Create();
        var failures = 0;
        var writers = Enumerable
            .Range(0, 4)
            .Select(w =>
                Task.Run(
                    () =>
                    {
                        for (var generation = 0; generation < 150; generation++)
                        {
                            collector.ReplaceAll(
                                $"owner{w}",
                                [.. Enumerable.Range(0, 100).Select(i => Entry($"w{w}/f{i}.md", $"gen{generation}"))]
                            );
                            collector.ReplaceForSource("single", $"s{w}.md", [Entry($"s{w}.md", $"g{generation}")]);
                        }
                    },
                    ct
                )
            )
            .ToList();
        var readers = Enumerable
            .Range(0, 4)
            .Select(_ =>
                Task.Run(
                    () =>
                    {
                        while (!writers.TrueForAll(t => t.IsCompleted))
                        {
                            var all = collector.GetEntries();
                            for (var w = 0; w < 4; w++)
                            {
                                var mine = all.Where(e => e.SourcePath.StartsWith($"w{w}/", StringComparison.Ordinal))
                                    .ToList();
                                if (mine.Count is not (0 or 100) || mine.Select(e => e.Message).Distinct().Count() > 1)
                                {
                                    _ = Interlocked.Increment(ref failures);
                                }
                            }

                            if (all.Count > 5000)
                            {
                                _ = Interlocked.Increment(ref failures);
                            }
                        }
                    },
                    ct
                )
            )
            .ToList();

        await Task.WhenAll(writers.Concat(readers));

        _ = await Assert.That(failures).IsEqualTo(0);
        _ = await Assert.That(collector.GetEntries().Count).IsEqualTo(404);
    }

    private sealed class ThrowingProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => throw new InvalidOperationException("boom");
    }

    private sealed class ThrowingCollection : IReadOnlyCollection<ContentDiagnosticEntry>
    {
        public int Count => 1;

        public IEnumerator<ContentDiagnosticEntry> GetEnumerator() => throw new InvalidOperationException("boom");

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
