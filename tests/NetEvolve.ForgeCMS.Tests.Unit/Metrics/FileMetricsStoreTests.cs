namespace NetEvolve.ForgeCMS.Tests.Unit.Metrics;

using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.Metrics;
using NetEvolve.ForgeCMS.Tests.Unit.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;

public sealed class FileMetricsStoreTests : IDisposable
{
    private static readonly DateTimeOffset May = new(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2031, 5, 6);

    private readonly TempDirectory _dir = new();
    private readonly FakeTimeProvider _time = new(May);
    private readonly ListLoggerProvider _logs = new();
    private readonly LoggerFactory _factory;

    public FileMetricsStoreTests() => _factory = new LoggerFactory([_logs]);

    public void Dispose()
    {
        _factory.Dispose();
        _dir.Dispose();
        _logs.Dispose();
    }

    private string Data => Path.Combine(_dir.Path, "metrics");

    private string MayFile => Path.Combine(Data, "metrics-2031-05.json");

    private readonly RecordingSink _sink = new();

    private FileMetricsStore NewStore(int? retentionMonths = null, bool withSink = true)
    {
        var options = new ForgeCmsOptions();
        options.Metrics.RetentionMonths = retentionMonths;
        var store = new FileMetricsStore(
            Options.Create(options),
            _time,
            _factory.CreateLogger<FileMetricsStore>(),
            withSink ? _sink : null
        );
        store.Initialize(Data);
        return store;
    }

    private static MetricsBatch Batch(DateOnly day, params (string Key, long Delta)[] views) =>
        new(day, views.ToDictionary(v => v.Key, v => v.Delta), 2, 1);

    private static async Task<MetricsDay> ReadDayAsync(FileMetricsStore store, DateOnly day) =>
        (await store.ReadAsync(new MetricsQuery(day, day), default)).Days.Single();

    private IEnumerable<string> Names() =>
        Directory.EnumerateFiles(Data).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal);

    [Test]
    public async Task Counters_SurviveARestart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var first = NewStore();
        await first.AddAsync(Batch(Day, ("/a", 3), ("/b", 1)), default);
        await first.AddAsync(Batch(Day, ("/a", 2)), default);

        var second = NewStore();
        var day = await ReadDayAsync(second, Day);
        await second.AddAsync(Batch(Day, ("/a", 1)), default);

        _ = await Assert.That(day.PageViews["/a"]).IsEqualTo(5L);
        _ = await Assert.That(day.PageViews["/b"]).IsEqualTo(1L);
        _ = await Assert.That(day.Searches).IsEqualTo(4L);
        _ = await Assert.That((await ReadDayAsync(second, Day)).PageViews["/a"]).IsEqualTo(6L);
        _ = await Assert.That(Names().ToArray()).IsEquivalentTo(["metrics-2031-05.json"]);
    }

    [Test]
    public async Task File_HoldsCountersOnly_AndLeavesNoTemporaryFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await NewStore().AddAsync(Batch(Day, ("/about", 3)), default);

        var text = await File.ReadAllTextAsync(MayFile, ct);

        _ = await Assert
            .That(text)
            .IsEqualTo(
                "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"/about\":3},\"searches\":2,\"searchesWithoutResults\":1}}}"
            );
        _ = await Assert.That(Names().Count()).IsEqualTo(1);
    }

    [Test]
    public async Task OneFilePerMonth_AndReadsSpanMonths(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        await store.AddAsync(Batch(new DateOnly(2031, 4, 30), ("/a", 1)), default);
        await store.AddAsync(Batch(new DateOnly(2031, 5, 1), ("/a", 2)), default);
        await store.AddAsync(Batch(new DateOnly(2031, 4, 30), ("/a", 4)), default);

        var report = await NewStore()
            .ReadAsync(new MetricsQuery(new DateOnly(2031, 4, 29), new DateOnly(2031, 5, 2)), default);

        _ = await Assert.That(Names().ToArray()).IsEquivalentTo(["metrics-2031-04.json", "metrics-2031-05.json"]);
        _ = await Assert.That(report.Days.Select(d => d.PageViews["/a"]).ToArray()).IsEquivalentTo([5L, 2L]);
    }

    [Test]
    [Arguments("not json")]
    [Arguments("[]")]
    [Arguments("{\"version\":2,\"days\":{}}")]
    [Arguments("{\"days\":{}}")]
    [Arguments("{\"version\":1,\"days\":{},\"extra\":1}")]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"/a\":-1},\"searches\":0,\"searchesWithoutResults\":0}}}"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"/a\":1},\"searches\":-1,\"searchesWithoutResults\":0}}}"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"/a\":1},\"searches\":1,\"searchesWithoutResults\":2}}}"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"\":1},\"searches\":0,\"searchesWithoutResults\":0}}}"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"/a\\u0001\":1},\"searches\":0,\"searchesWithoutResults\":0}}}"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-04-06\":{\"pageViews\":{},\"searches\":0,\"searchesWithoutResults\":0}}}"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"/a\":1,\"/a\":2},\"searches\":0,\"searchesWithoutResults\":0}}}"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"/a\":1.5},\"searches\":0,\"searchesWithoutResults\":0}}}"
    )]
    public async Task DamagedFile_IsReportedReadsEmpty_AndIsSidelinedBeforeTheFirstWrite(
        string content,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        await File.WriteAllTextAsync(MayFile, content, ct);
        var store = NewStore();

        var read = await store.ReadAsync(new MetricsQuery(Day, Day), default);
        var untouched = File.Exists(MayFile);
        await store.AddAsync(Batch(Day, ("/a", 1)), default);

        var warnings = _logs.Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message).ToList();
        _ = await Assert.That(read.Days.Count).IsEqualTo(0);
        _ = await Assert.That(untouched).IsTrue();
        _ = await Assert.That(warnings.Any(m => m.Contains("metrics-2031-05.json", StringComparison.Ordinal))).IsTrue();
        _ = await Assert
            .That(
                warnings.Any(m =>
                    m.Contains("/a", StringComparison.Ordinal) || m.Contains("not json", StringComparison.Ordinal)
                )
            )
            .IsFalse();
        var damaged = Names().Where(n => n.Contains(".damaged-", StringComparison.Ordinal)).ToList();
        _ = await Assert.That(damaged.Count).IsEqualTo(1);
        _ = await Assert.That(damaged[0]).IsEqualTo("metrics-2031-05.json.damaged-20310506T070809000Z");
        _ = await Assert.That(await File.ReadAllTextAsync(Path.Combine(Data, damaged[0]), ct)).IsEqualTo(content);
        _ = await Assert.That((await ReadDayAsync(store, Day)).PageViews["/a"]).IsEqualTo(1L);
    }

    [Test]
    public async Task DamagedFile_WithMoreThanTheLimitOfAddressesInADay_IsDamaged(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        var views = string.Join(",", Enumerable.Range(0, MetricsLimits.MaxKeysPerDay + 1).Select(i => $"\"/p{i}\":1"));
        await File.WriteAllTextAsync(
            MayFile,
            $"{{\"version\":1,\"days\":{{\"2031-05-06\":{{\"pageViews\":{{{views}}},\"searches\":0,\"searchesWithoutResults\":0}}}}}}",
            ct
        );

        var report = await NewStore().ReadAsync(new MetricsQuery(Day, Day), default);

        _ = await Assert.That(report.Days.Count).IsEqualTo(0);
    }

    [Test]
    public async Task FileWithTheCollectiveRow_AndFullKeysInADay_IsValid(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        var many = Enumerable.Range(0, MetricsLimits.MaxKeysPerDay + 1).Select(i => ($"/p{i}", 1L)).ToArray();
        await store.AddAsync(Batch(Day, many), default);

        var day = await ReadDayAsync(NewStore(), Day);

        _ = await Assert.That(day.PageViews.Count).IsEqualTo(MetricsLimits.MaxKeysPerDay + 1);
        _ = await Assert.That(day.PageViews[MetricsLimits.CollectiveKey]).IsEqualTo(1L);
        _ = await Assert.That(Names().Any(n => n.Contains("damaged", StringComparison.Ordinal))).IsFalse();
    }

    [Test]
    public async Task DamagedFiles_AreKeptAtMostThreePerMonth_TheOldestAreDeleted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        for (var i = 0; i < 5; i++)
        {
            _ = Directory.CreateDirectory(Data);
            await File.WriteAllTextAsync(MayFile, "broken " + i, ct);
            _time.Advance(TimeSpan.FromSeconds(1));
            var store = NewStore();
            await store.AddAsync(Batch(Day, ("/a", 1)), default);
        }

        var damaged = Names().Where(n => n.Contains(".damaged-", StringComparison.Ordinal)).ToList();
        _ = await Assert.That(damaged.Count).IsEqualTo(3);
        var texts = new List<string>();
        foreach (var name in damaged)
        {
            texts.Add(await File.ReadAllTextAsync(Path.Combine(Data, name), ct));
        }

        _ = await Assert.That(texts.ToArray()).IsEquivalentTo(["broken 2", "broken 3", "broken 4"]);
    }

    [Test]
    public async Task FailedWrite_KeepsTheStateAndThrows_ThenRecovers(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        await store.AddAsync(Batch(Day, ("/a", 1)), default);
        // A directory in the place of the file makes the rename fail.
        File.Delete(MayFile);
        _ = Directory.CreateDirectory(MayFile);

        _ = await Assert.That(async () => await store.AddAsync(Batch(Day, ("/a", 10)), default)).Throws<IOException>();
        Directory.Delete(MayFile);
        await store.AddAsync(Batch(Day, ("/a", 100)), default);

        _ = await Assert.That((await ReadDayAsync(store, Day)).PageViews["/a"]).IsEqualTo(101L);
        _ = await Assert.That(Names().Count(n => n.Contains(".tmp-", StringComparison.Ordinal))).IsEqualTo(0);
    }

    [Test]
    public async Task Files_AreOwnerOnly_OnUnix(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        await NewStore().AddAsync(Batch(Day, ("/a", 1)), default);

        _ = await Assert.That(File.GetUnixFileMode(MayFile)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        _ = await Assert
            .That(File.GetUnixFileMode(Data))
            .IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Test]
    public async Task Retention_DeletesOlderMonthFilesAndTheirDamagedCopies_AtStart(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        foreach (
            var name in new[]
            {
                "metrics-2030-12.json",
                "metrics-2031-02.json.damaged-20310201T000000000Z",
                "metrics-2031-03.json",
                "metrics-2031-05.json",
                "notes.txt",
            }
        )
        {
            await File.WriteAllTextAsync(Path.Combine(Data, name), "{\"version\":1,\"days\":{}}", ct);
        }

        _ = NewStore(retentionMonths: 2);

        _ = await Assert
            .That(Names().ToArray())
            .IsEquivalentTo(["metrics-2031-03.json", "metrics-2031-05.json", "notes.txt"]);
    }

    [Test]
    public async Task Retention_Null_DeletesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        await File.WriteAllTextAsync(Path.Combine(Data, "metrics-2001-01.json"), "{\"version\":1,\"days\":{}}", ct);

        _ = NewStore();

        _ = await Assert.That(Names().ToArray()).IsEquivalentTo(["metrics-2001-01.json"]);
    }

    [Test]
    public async Task Retention_IsAppliedWhenANewMonthBegins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore(retentionMonths: 1);
        await store.AddAsync(Batch(new DateOnly(2031, 5, 1), ("/a", 1)), default);
        _time.SetUtcNow(new DateTimeOffset(2031, 7, 1, 0, 0, 0, TimeSpan.Zero));

        await store.AddAsync(Batch(new DateOnly(2031, 7, 1), ("/a", 1)), default);

        _ = await Assert.That(Names().ToArray()).IsEquivalentTo(["metrics-2031-07.json"]);
    }

    [Test]
    public async Task Initialize_RemovesStaleTemporaryFiles(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        await File.WriteAllTextAsync(Path.Combine(Data, "metrics-2031-05.json.tmp-abc"), "x", ct);

        _ = NewStore();

        _ = await Assert.That(Names().Count()).IsEqualTo(0);
    }

    [Test]
    public async Task OversizedFile_IsDamaged(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        await using (var stream = new FileStream(MayFile, FileMode.Create))
        {
            stream.SetLength(65L * 1024 * 1024);
        }

        var report = await NewStore().ReadAsync(new MetricsQuery(Day, Day), default);

        _ = await Assert.That(report.Days.Count).IsEqualTo(0);
        _ = await Assert.That(_logs.Entries.Any(e => e.Level == LogLevel.Warning)).IsTrue();
    }

    [Test]
    public async Task Read_WithoutADirectoryOnDisk_IsEmpty(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var report = await new FileMetricsStore(
            Options.Create(new ForgeCmsOptions()),
            _time,
            _factory.CreateLogger<FileMetricsStore>()
        ).ReadAsync(new MetricsQuery(Day, Day), default);

        _ = await Assert.That(report.Days.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Add_BeforeInitialize_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new FileMetricsStore(
            Options.Create(new ForgeCmsOptions()),
            _time,
            _factory.CreateLogger<FileMetricsStore>()
        );

        _ = await Assert
            .That(async () => await store.AddAsync(Batch(Day, ("/a", 1)), default))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task Collective_IsAddedThroughTheInternalInterface(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();

        await ((IMetricsCollectiveStore)store).AddAsync(Batch(Day, ("/a", 1)), 4, default);

        _ = await Assert.That((await ReadDayAsync(store, Day)).PageViews[MetricsLimits.CollectiveKey]).IsEqualTo(4L);
        _ = await Assert.That(Encoding.UTF8.GetString(await File.ReadAllBytesAsync(MayFile, ct))).Contains("(other)");
    }

    private ContentDiagnosticEntry[] Last() => [.. _sink.Calls[^1].Entries];

    [Test]
    [Arguments("not json", "invalidJson")]
    [Arguments("{\"version\":2,\"days\":{}}", "wrongVersion")]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{},\"searches\":-1,\"searchesWithoutResults\":0}}}",
        "negativeCount"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"\":1},\"searches\":0,\"searchesWithoutResults\":0}}}",
        "invalidKey"
    )]
    public async Task DamagedFile_AfterSideline_ReportsOneEntryWithTheReasonWord(
        string content,
        string reason,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        await File.WriteAllTextAsync(MayFile, content, ct);
        var store = NewStore();
        _ = await Assert.That(Last().Length).IsEqualTo(0);

        await store.AddAsync(Batch(Day, ("/a", 1)), default);

        var entry = Last().Single();
        _ = await Assert.That(_sink.Calls.All(c => c.Owner == FileMetricsStore.DiagnosticOwner)).IsTrue();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.MetricsFileDamaged);
        _ = await Assert.That(entry.Severity).IsEqualTo(ContentDiagnosticSeverity.Warning);
        _ = await Assert.That(entry.SourcePath).IsEqualTo("metrics-2031-05.json");
        _ = await Assert.That(entry.Arguments.Values["file"]).IsEqualTo("metrics-2031-05.json");
        _ = await Assert.That(entry.Arguments.Values["reason"]).IsEqualTo(reason);
        _ = await Assert.That(entry.Message).DoesNotContain("/a");
    }

    [Test]
    public async Task DamagedFile_TooManyAddressesAndTooLarge_HaveTheirReasonWords(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        var views = string.Join(",", Enumerable.Range(0, MetricsLimits.MaxKeysPerDay + 1).Select(i => $"\"/p{i}\":1"));
        await File.WriteAllTextAsync(
            MayFile,
            $"{{\"version\":1,\"days\":{{\"2031-05-06\":{{\"pageViews\":{{{views}}},\"searches\":0,\"searchesWithoutResults\":0}}}}}}",
            ct
        );
        await NewStore().AddAsync(Batch(Day, ("/a", 1)), default);
        _ = await Assert.That(Last().Single().Arguments.Values["reason"]).IsEqualTo("tooManyAddresses");

        await using (var stream = new FileStream(MayFile, FileMode.Create))
        {
            stream.SetLength(65L * 1024 * 1024);
        }

        await NewStore().AddAsync(Batch(Day, ("/a", 1)), default);
        _ = await Assert.That(Last().Select(e => e.Arguments.Values["reason"])).IsEquivalentTo(["tooLarge"]);
    }

    [Test]
    public async Task SidelinedFile_AtStart_IsReportedAsUnknown_AndOnlyOncePerMonth(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        await File.WriteAllTextAsync(Path.Combine(Data, "metrics-2031-04.json.damaged-20310401T000000000Z"), "x", ct);
        await File.WriteAllTextAsync(Path.Combine(Data, "metrics-2031-04.json.damaged-20310402T000000000Z"), "x", ct);
        await File.WriteAllTextAsync(Path.Combine(Data, "metrics-2031-05.json.damaged-20310501T000000000Z"), "x", ct);

        _ = NewStore();

        var entries = Last();
        _ = await Assert
            .That(entries.Select(e => e.SourcePath))
            .IsEquivalentTo(["metrics-2031-04.json", "metrics-2031-05.json"]);
        _ = await Assert.That(entries.All(e => e.Arguments.Values["reason"] == "unknown")).IsTrue();
    }

    [Test]
    public async Task Entry_IsGone_WhenTheSidelinedFileIsRemoved_AndTheStateIsEvaluatedAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        var sidelined = Path.Combine(Data, "metrics-2031-05.json.damaged-20310501T000000000Z");
        await File.WriteAllTextAsync(sidelined, "x", ct);
        _ = NewStore();
        _ = await Assert.That(Last().Length).IsEqualTo(1);

        File.Delete(sidelined);
        _ = NewStore();

        _ = await Assert.That(Last().Length).IsEqualTo(0);
    }

    [Test]
    public async Task Retention_ClearsTheEntryOfTheDeletedMonth(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        await File.WriteAllTextAsync(Path.Combine(Data, "metrics-2031-01.json.damaged-20310101T000000000Z"), "x", ct);
        await File.WriteAllTextAsync(Path.Combine(Data, "metrics-2031-05.json.damaged-20310501T000000000Z"), "x", ct);

        _ = NewStore(retentionMonths: 2);
        _ = await Assert.That(Last().Select(e => e.SourcePath)).IsEquivalentTo(["metrics-2031-05.json"]);

        // The retention of a new month deletes May's files as well; the entry goes with them.
        var store = NewStore(retentionMonths: 2);
        _time.SetUtcNow(new DateTimeOffset(2031, 9, 1, 0, 0, 0, TimeSpan.Zero));
        await store.AddAsync(Batch(new DateOnly(2031, 9, 1), ("/a", 1)), default);

        _ = await Assert.That(Last().Length).IsEqualTo(0);
    }

    [Test]
    public async Task NoDamagedFiles_ReportsAnEmptySet_AndANullSinkWorks(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        await store.AddAsync(Batch(Day, ("/a", 1)), default);
        _ = await Assert.That(Last().Length).IsEqualTo(0);

        _ = Directory.CreateDirectory(Data);
        await File.WriteAllTextAsync(MayFile, "not json", ct);
        var without = NewStore(withSink: false);
        _time.SetUtcNow(May.AddMinutes(1));
        await without.AddAsync(Batch(Day, ("/a", 1)), default);

        _ = await Assert.That((await ReadDayAsync(without, Day)).PageViews["/a"]).IsEqualTo(1L);
    }

    [Test]
    [Arguments("[]", "invalidJson")]
    [Arguments("{\"version\":1,\"extra\":1,\"days\":{}}", "invalidJson")]
    [Arguments("{\"version\":1}", "invalidJson")]
    [Arguments("{\"version\":1,\"days\":{\"nope\":{}}}", "invalidJson")]
    [Arguments("{\"version\":1,\"days\":{\"2031-06-06\":{}}}", "invalidJson")]
    [Arguments("{\"version\":1,\"days\":{\"2031-05-06\":[]}}", "invalidJson")]
    [Arguments("{\"version\":1,\"days\":{\"2031-05-06\":{\"x\":1}}}", "invalidJson")]
    [Arguments("{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{}}}}", "invalidJson")]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{},\"searches\":1,\"searchesWithoutResults\":2}}}",
        "negativeCount"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"/a\":0},\"searches\":0,\"searchesWithoutResults\":0}}}",
        "negativeCount"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{\"/a\":1,\"/a\":2},\"searches\":0,\"searchesWithoutResults\":0}}}",
        "invalidKey"
    )]
    [Arguments(
        "{\"version\":1,\"days\":{\"2031-05-06\":{\"pageViews\":{},\"searches\":0,\"searchesWithoutResults\":0},\"2031-05-06\":{\"pageViews\":{},\"searches\":0,\"searchesWithoutResults\":0}}}",
        "invalidJson"
    )]
    public async Task DamagedFile_OtherShapes_HaveTheirReasonWords(string content, string reason, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        await File.WriteAllTextAsync(MayFile, content, ct);

        await NewStore().AddAsync(Batch(Day, ("/a", 1)), default);

        _ = await Assert.That(Last().Single().Arguments.Values["reason"]).IsEqualTo(reason);
    }

    private sealed class ThrowingSink(Exception exception) : IContentDiagnosticsSink
    {
        public void ReplaceForSource(
            string owner,
            string sourcePath,
            IReadOnlyCollection<ContentDiagnosticEntry> entries
        ) => throw exception;

        public void ReplaceAll(
            string owner,
            IReadOnlyCollection<ContentDiagnosticEntry> entries,
            int droppedByReporter = 0
        ) => throw exception;

        public void NotifyIndexRebuilt() { }
    }

    [Test]
    [Arguments(typeof(IOException))]
    [Arguments(typeof(UnauthorizedAccessException))]
    [Arguments(typeof(InvalidOperationException))]
    public async Task ASinkThatFails_IsLogged_AndCountingContinues(Type exceptionType, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(Data);
        await File.WriteAllTextAsync(MayFile, "not json", ct);
        var options = new ForgeCmsOptions();
        var store = new FileMetricsStore(
            Options.Create(options),
            _time,
            _factory.CreateLogger<FileMetricsStore>(),
            new ThrowingSink((Exception)Activator.CreateInstance(exceptionType)!)
        );
        store.Initialize(Data);

        await store.AddAsync(Batch(Day, ("/a", 1)), default);

        _ = await Assert.That((await ReadDayAsync(store, Day)).PageViews["/a"]).IsEqualTo(1L);
        _ = await Assert
            .That(_logs.Entries.Any(e => e.Message.Contains("could not be reported", StringComparison.Ordinal)))
            .IsTrue();
    }
}
