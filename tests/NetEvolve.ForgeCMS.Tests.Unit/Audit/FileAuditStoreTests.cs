namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Audit;
using NetEvolve.ForgeCMS.Tests.Contracts.Audit;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;

public sealed class FileAuditStoreTests : IDisposable
{
    private static readonly DateTimeOffset May = new(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);

    private readonly TempDirectory _dir = new();
    private readonly FakeTimeProvider _time = new(May);
    private readonly ListLoggerProvider _logs = new();
    private readonly RecordingSink _sink = new();
    private readonly LoggerFactory _factory;

    public FileAuditStoreTests() => _factory = new LoggerFactory([_logs]);

    public void Dispose()
    {
        _factory.Dispose();
        _dir.Dispose();
        _logs.Dispose();
    }

    private string DataDirectory => Path.Combine(_dir.Path, "audit");

    private FileAuditStore NewStore(long maxFileBytes = FileAuditStore.DefaultMaxFileBytes, int? retentionMonths = null)
    {
        var options = new ForgeCmsOptions();
        options.Audit.DataDirectory = DataDirectory;
        options.Audit.RetentionMonths = retentionMonths;
        var store = new FileAuditStore(
            Options.Create(options),
            _time,
            _factory.CreateLogger<FileAuditStore>(),
            _sink,
            maxFileBytes
        );
        store.Initialize(DataDirectory);
        return store;
    }

    private string[] Files() =>
        [.. Directory.EnumerateFiles(DataDirectory).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    private static async Task<List<string>> IdsAsync(FileAuditStore store, int size = 200, int skip = 0)
    {
        var page = await store.ReadAsync(new AuditQuery(size, skip), default);
        return [.. page.Entries.Select(e => e.Id)];
    }

    [Test]
    public async Task Append_Then_Read_RoundTripsTheEntry(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        var entry = AuditSamples.Entry("e1", May);

        await store.AppendAsync(entry, default);
        var page = await store.ReadAsync(new AuditQuery(10), default);

        _ = await Assert.That(page.Entries).IsEquivalentTo([entry]);
        _ = await Assert.That(page.HasMore).IsFalse();
    }

    [Test]
    public async Task Append_WritesOneJsonLinePerRecord_WithOnlyTheDecidedFields(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();

        await store.AppendAsync(AuditSamples.Entry("e1", May), default);
        await store.AppendAsync(AuditSamples.Entry("e2", May, subject: null), default);

        _ = await Assert.That(Files()).IsEquivalentTo(["audit-2031-05.jsonl"]);
        var lines = await File.ReadAllLinesAsync(Path.Combine(DataDirectory, "audit-2031-05.jsonl"), ct);
        _ = await Assert.That(lines.Length).IsEqualTo(2);
        using var json = JsonDocument.Parse(lines[0]);
        var names = json.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray();
        _ = await Assert.That(names).IsEquivalentTo(["act", "id", "src", "sub", "target", "tid", "ts", "type", "ver"]);
    }

    [Test]
    public async Task Append_InANewMonth_StartsANewFile_AndReadIsNewestFirst(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        await store.AppendAsync(AuditSamples.Entry("may-1"), default);
        await store.AppendAsync(AuditSamples.Entry("may-2"), default);
        _time.SetUtcNow(new DateTimeOffset(2031, 6, 1, 0, 0, 1, TimeSpan.Zero));
        await store.AppendAsync(AuditSamples.Entry("june-1"), default);

        _ = await Assert.That(Files()).IsEquivalentTo(["audit-2031-05.jsonl", "audit-2031-06.jsonl"]);
        _ = await Assert.That(await IdsAsync(store)).IsEquivalentTo(["june-1", "may-2", "may-1"]);
    }

    [Test]
    public async Task Append_BeyondTheFileLimit_ContinuesInANextFile_InOrder(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore(maxFileBytes: 700);
        for (var i = 0; i < 8; i++)
        {
            await store.AppendAsync(AuditSamples.Entry($"e{i}"), default);
        }

        var files = Files();
        _ = await Assert.That(files.Length).IsGreaterThan(1);
        _ = await Assert.That(files).Contains("audit-2031-05.1.jsonl");
        foreach (var file in files)
        {
            _ = await Assert.That(new FileInfo(Path.Combine(DataDirectory, file)).Length).IsLessThanOrEqualTo(700);
        }

        _ = await Assert.That(await IdsAsync(store)).IsEquivalentTo(["e7", "e6", "e5", "e4", "e3", "e2", "e1", "e0"]);
    }

    [Test]
    public async Task Append_AfterARestart_KeepsFillingTheLastContinuationFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var first = NewStore(maxFileBytes: 700);
        for (var i = 0; i < 6; i++)
        {
            await first.AppendAsync(AuditSamples.Entry($"e{i}"), default);
        }

        var before = Files();
        var second = NewStore(maxFileBytes: 700);
        await second.AppendAsync(AuditSamples.Entry("e6"), default);

        _ = await Assert.That((await IdsAsync(second))[0]).IsEqualTo("e6");
        _ = await Assert.That(Files().Length - before.Length).IsLessThanOrEqualTo(1);
    }

    [Test]
    public async Task Append_Concurrently_KeepsWholeLines(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();

        await Task.WhenAll(
            Enumerable
                .Range(0, 60)
                .Select(i => Task.Run(async () => await store.AppendAsync(AuditSamples.Entry($"e{i}"), default)))
        );

        var lines = await File.ReadAllLinesAsync(Path.Combine(DataDirectory, "audit-2031-05.jsonl"), ct);
        _ = await Assert.That(lines.Length).IsEqualTo(60);
        foreach (var line in lines)
        {
            using var json = JsonDocument.Parse(line);
            _ = await Assert.That(json.RootElement.GetProperty("id").GetString()).IsNotNull();
        }

        _ = await Assert.That((await IdsAsync(store)).Count).IsEqualTo(60);
        _ = await Assert.That(store.SkippedLines).IsEqualTo(0);
    }

    [Test]
    public async Task Read_MalformedAndTruncatedLines_AreSkippedAndCounted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        await store.AppendAsync(AuditSamples.Entry("good-1"), default);
        var path = Path.Combine(DataDirectory, "audit-2031-05.jsonl");
        await File.AppendAllTextAsync(path, "not json at all\n{\"id\":\"x\"}\n\n{\"id\":\"cut\",\"ts\":\"2031-05", ct);

        var ids = await IdsAsync(store);

        _ = await Assert.That(ids).IsEquivalentTo(["good-1"]);
        _ = await Assert.That(store.SkippedLines).IsEqualTo(3);
        _ = await Assert.That(_logs.Entries.Any(e => e.Level == LogLevel.Warning)).IsTrue();
    }

    [Test]
    public async Task Append_AfterATruncatedLastLine_StartsANewLine(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        await store.AppendAsync(AuditSamples.Entry("good-1"), default);
        var path = Path.Combine(DataDirectory, "audit-2031-05.jsonl");
        await File.AppendAllTextAsync(path, "{\"id\":\"cut\"", ct);

        await store.AppendAsync(AuditSamples.Entry("good-2"), default);

        _ = await Assert.That(await IdsAsync(store)).IsEquivalentTo(["good-2", "good-1"]);
        _ = await Assert.That(store.SkippedLines).IsEqualTo(1);
    }

    [Test]
    public async Task Read_AnOverlongLine_IsSkippedAndCounted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        var path = Path.Combine(DataDirectory, "audit-2031-05.jsonl");
        await File.WriteAllTextAsync(path, new string('a', 300_000) + "\n", ct);
        await store.AppendAsync(AuditSamples.Entry("good-1"), default);

        _ = await Assert.That(await IdsAsync(store)).IsEquivalentTo(["good-1"]);
        _ = await Assert.That(store.SkippedLines).IsEqualTo(1);
    }

    [Test]
    public async Task Append_HostileText_StaysOneRecordOnOneLine(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        var hostile = "a\"b\\c{\"id\":\"forged\"}</script>ä😀 \\n\\u0000";
        var longTarget = new string('x', AuditEntry.MaxTargetLength);

        await store.AppendAsync(AuditSamples.Entry("h1", target: hostile), default);
        await store.AppendAsync(AuditSamples.Entry("h2", target: longTarget), default);

        var lines = await File.ReadAllLinesAsync(Path.Combine(DataDirectory, "audit-2031-05.jsonl"), ct);
        _ = await Assert.That(lines.Length).IsEqualTo(2);
        var page = await store.ReadAsync(new AuditQuery(10), default);
        _ = await Assert.That(page.Entries.Select(e => e.Target)).IsEquivalentTo([longTarget, hostile]);
        _ = await Assert.That(page.Entries.Select(e => e.Id)).IsEquivalentTo(["h2", "h1"]);
    }

    [Test]
    public async Task Read_AHandWrittenLineWithAnInvalidEntry_IsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        var path = Path.Combine(DataDirectory, "audit-2031-05.jsonl");
        // Valid JSON, but the target holds a control character the entry refuses.
        await File.WriteAllTextAsync(
            path,
            "{\"id\":\"i\",\"ts\":\"2031-05-06T07:08:09+00:00\",\"src\":\"Admin\",\"act\":\"Created\",\"type\":\"Content\",\"target\":\"a\\u0001b\"}\n",
            ct
        );

        _ = await Assert.That(await IdsAsync(store)).IsEmpty();
        _ = await Assert.That(store.SkippedLines).IsEqualTo(1);
    }

    [Test]
    public async Task Append_WhenTheFileCannotBeOpened_LogsReportsAndDoesNotThrow(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        // A directory where the month file belongs makes the open fail on every platform and for every user.
        _ = Directory.CreateDirectory(Path.Combine(DataDirectory, "audit-2031-05.jsonl"));

        await store.AppendAsync(AuditSamples.Entry("lost-1", target: "docs/secret-path.md"), default);

        var (_, _, message) = _logs.Entries.Single(e => e.Level == LogLevel.Error);
        _ = await Assert.That(message).Contains("lost-1");
        _ = await Assert.That(message).Contains("docs/secret-path.md");
        _ = await Assert.That(message).DoesNotContain("user-1");
        var (owner, entries) = _sink.Calls.Single();
        _ = await Assert.That(owner).IsEqualTo(FileAuditStore.DiagnosticOwner);
        var entry = entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.AuditWriteFailed);
        _ = await Assert.That(entry.Arguments.Values["file"]).IsEqualTo("audit-2031-05.jsonl");
    }

    [Test]
    public async Task Append_WhenTheDirectoryIsGone_RecoversAndClearsTheDiagnostic(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        Directory.Delete(DataDirectory);
        await File.WriteAllTextAsync(DataDirectory, "in the way", ct);

        await store.AppendAsync(AuditSamples.Entry("lost-1"), default);
        File.Delete(DataDirectory);
        await store.AppendAsync(AuditSamples.Entry("kept-1"), default);

        _ = await Assert.That(_logs.Entries.Count(e => e.Level == LogLevel.Error)).IsEqualTo(1);
        _ = await Assert.That(_sink.Calls.Count).IsEqualTo(2);
        _ = await Assert.That(_sink.Calls[1].Entries).IsEmpty();
        _ = await Assert.That(await IdsAsync(store)).IsEquivalentTo(["kept-1"]);
    }

    [Test]
    public async Task Append_WhenTheDirectoryIsReadOnly_LogsAndReportsWithoutThrowing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows() || Environment.UserName == "root")
        {
            return;
        }

        var store = NewStore();
        File.SetUnixFileMode(DataDirectory, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        await store.AppendAsync(AuditSamples.Entry("lost-1"), default);

        _ = await Assert.That(_logs.Entries.Count(e => e.Level == LogLevel.Error)).IsEqualTo(1);
        _ = await Assert
            .That(_sink.Calls.Single().Entries.Single().Code)
            .IsEqualTo(ContentDiagnosticCodes.AuditWriteFailed);
    }

    [Test]
    public async Task Append_Cancelled_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await store.AppendAsync(AuditSamples.Entry("e"), cts.Token))
            .Throws<OperationCanceledException>();
    }

    [Test]
    public async Task Read_IsBounded_NewestFirst_WithSkipAndHasMore(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore(maxFileBytes: 900);
        for (var i = 0; i < 12; i++)
        {
            await store.AppendAsync(AuditSamples.Entry($"e{i:00}", subject: i % 2 == 0 ? "user-1" : "user-2"), default);
        }

        var first = await store.ReadAsync(new AuditQuery(5), default);
        var second = await store.ReadAsync(new AuditQuery(5, skip: 5), default);
        var last = await store.ReadAsync(new AuditQuery(5, skip: 10), default);
        var filtered = await store.ReadAsync(new AuditQuery(3, subjectId: "user-2"), default);

        _ = await Assert.That(first.Entries.Select(e => e.Id)).IsEquivalentTo(["e11", "e10", "e09", "e08", "e07"]);
        _ = await Assert.That(first.HasMore).IsTrue();
        _ = await Assert.That(second.Entries.Select(e => e.Id)).IsEquivalentTo(["e06", "e05", "e04", "e03", "e02"]);
        _ = await Assert.That(last.Entries.Select(e => e.Id)).IsEquivalentTo(["e01", "e00"]);
        _ = await Assert.That(last.HasMore).IsFalse();
        _ = await Assert.That(filtered.Entries.Select(e => e.Id)).IsEquivalentTo(["e11", "e09", "e07"]);
        _ = await Assert.That(filtered.HasMore).IsTrue();
    }

    [Test]
    public async Task Read_WithoutADirectory_ReturnsAnEmptyPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        Directory.Delete(DataDirectory);

        var page = await store.ReadAsync(new AuditQuery(10), default);

        _ = await Assert.That(page.Entries).IsEmpty();
        _ = await Assert.That(page.HasMore).IsFalse();
    }

    [Test]
    public async Task Retention_DeletesOnlyWholeMonthFilesOlderThanTheLimit_AtStartAndOnRollover(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(DataDirectory);
        foreach (
            var name in new[]
            {
                "audit-2030-12.jsonl",
                "audit-2031-01.jsonl",
                "audit-2031-01.1.jsonl",
                "audit-2031-02.jsonl",
                "audit-2031-05.jsonl",
                "notes.txt",
                "audit-2031-13.jsonl",
            }
        )
        {
            await File.WriteAllTextAsync(Path.Combine(DataDirectory, name), "", ct);
        }

        var store = NewStore(retentionMonths: 3);

        // Current month May: the three months before it (Feb to April) and May stay; January and older go.
        _ = await Assert
            .That(Files())
            .IsEquivalentTo(["audit-2031-02.jsonl", "audit-2031-05.jsonl", "audit-2031-13.jsonl", "notes.txt"]);

        _time.SetUtcNow(new DateTimeOffset(2031, 6, 2, 0, 0, 0, TimeSpan.Zero));
        await store.AppendAsync(AuditSamples.Entry("e1"), default);

        _ = await Assert
            .That(Files())
            .IsEquivalentTo(["audit-2031-05.jsonl", "audit-2031-06.jsonl", "audit-2031-13.jsonl", "notes.txt"]);
    }

    [Test]
    public async Task Retention_NotConfigured_DeletesNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = Directory.CreateDirectory(DataDirectory);
        await File.WriteAllTextAsync(Path.Combine(DataDirectory, "audit-2001-01.jsonl"), "", ct);

        _ = NewStore();

        _ = await Assert.That(Files()).IsEquivalentTo(["audit-2001-01.jsonl"]);
    }

    [Test]
    public async Task Files_AreOwnerOnly_OnUnix(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var store = NewStore();
        await store.AppendAsync(AuditSamples.Entry("e1"), default);

        _ = await Assert
            .That(File.GetUnixFileMode(Path.Combine(DataDirectory, "audit-2031-05.jsonl")))
            .IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        _ = await Assert
            .That(File.GetUnixFileMode(DataDirectory))
            .IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Test]
    public async Task Append_BeforeInitialize_UsesTheConfiguredDirectory(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var options = new ForgeCmsOptions();
        options.Audit.DataDirectory = DataDirectory;
        var store = new FileAuditStore(Options.Create(options), _time, _factory.CreateLogger<FileAuditStore>());

        await store.AppendAsync(AuditSamples.Entry("e1"), default);

        _ = await Assert.That(await IdsAsync(store)).IsEquivalentTo(["e1"]);
    }

    [Test]
    public async Task Append_WithoutAnyDirectory_Throws(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new FileAuditStore(
            Options.Create(new ForgeCmsOptions()),
            _time,
            _factory.CreateLogger<FileAuditStore>()
        );

        _ = await Assert
            .That(async () => await store.AppendAsync(AuditSamples.Entry("e1"), default))
            .Throws<InvalidOperationException>();
    }
}
