namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.PostgreSql.Audit;
using NetEvolve.ForgeCMS.PostgreSql.Metrics;
using Npgsql;

/// <summary>Retention of the PostgreSQL stores: whole calendar months in UTC, as the file stores delete them.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlRetentionTests(PostgreSqlFixture postgres)
{
    // With 2 months, March 2031 is the oldest month that is kept.
    private static readonly DateTimeOffset Now = new(2031, 5, 6, 7, 8, 9, TimeSpan.Zero);
    private static readonly DateTimeOffset LastExpired = new DateTimeOffset(
        2031,
        3,
        1,
        0,
        0,
        0,
        TimeSpan.Zero
    ).AddTicks(-10);
    private static readonly DateTimeOffset FirstKept = new(2031, 3, 1, 0, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task Audit_Apply_DeletesOnlyEntriesBeforeTheOldestKeptMonth(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await SeedAuditAsync(ct, LastExpired, FirstKept, Now);
        var store = new PostgreSqlAuditStore(postgres.Content, 2, new FakeTimeProvider(Now));

        await store.ApplyRetentionAsync(ct);

        _ = await Assert.That(await AuditIdsAsync(ct)).IsEqualTo("1,2");
        // The permission to delete ends with the retention transaction, also on the pooled connection.
        await ExecuteAsync("DELETE FROM audit_entry", ct);
        _ = await Assert.That(await AuditIdsAsync(ct)).IsEqualTo("1,2");
    }

    [Test]
    public async Task Audit_WithoutRetention_KeepsEverything(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await SeedAuditAsync(ct, LastExpired);
        var store = new PostgreSqlAuditStore(postgres.Content, null, new FakeTimeProvider(Now));

        await store.ApplyRetentionAsync(ct);
        await store.AppendAsync(Entry("1", Now), ct);

        _ = await Assert.That(await AuditIdsAsync(ct)).IsEqualTo("0,1");
    }

    [Test]
    public async Task Audit_Append_AppliesOnTheFirstWriteAndWhenANewMonthBegins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await SeedAuditAsync(ct, LastExpired);
        var time = new FakeTimeProvider(Now);
        var store = new PostgreSqlAuditStore(postgres.Content, 2, time);

        await store.AppendAsync(Entry("1", FirstKept), ct);
        _ = await Assert.That(await AuditIdsAsync(ct)).IsEqualTo("1");

        await store.AppendAsync(Entry("2", LastExpired), ct);
        _ = await Assert.That(await AuditIdsAsync(ct)).IsEqualTo("1,2");

        time.SetUtcNow(new DateTimeOffset(2031, 6, 1, 0, 0, 0, TimeSpan.Zero));
        await store.AppendAsync(Entry("3", time.GetUtcNow()), ct);
        _ = await Assert.That(await AuditIdsAsync(ct)).IsEqualTo("3");
    }

    [Test]
    public async Task Audit_Erasure_AsDocumented_RemovesTheEntriesOfOneSubject(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await SeedAuditAsync(ct, Now);

        await ExecuteAsync(
            "BEGIN; SET LOCAL forgecms.audit_delete = 'on'; DELETE FROM audit_entry WHERE subject_id = 'user-1'; COMMIT",
            ct
        );

        _ = await Assert.That(await AuditIdsAsync(ct)).IsEqualTo("");
    }

    [Test]
    public async Task Audit_ARoleThatDoesNotOwnTheTable_CannotDelete(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await SeedAuditAsync(ct, LastExpired);
        await ExecuteAsync("DROP OWNED BY forgecms_writer; DROP ROLE forgecms_writer", ct, ignoreMissing: true);
        await ExecuteAsync(
            "CREATE ROLE forgecms_writer; GRANT SELECT, INSERT, DELETE ON audit_entry TO forgecms_writer",
            ct
        );
        await using var connection = await postgres.Content.OpenConnectionAsync(ct);
        await using (
            var command = new NpgsqlCommand(
                "BEGIN; SET LOCAL ROLE forgecms_writer; SET LOCAL forgecms.audit_delete = 'on'; DELETE FROM audit_entry; COMMIT",
                connection
            )
        )
        {
            _ = await command.ExecuteNonQueryAsync(ct);
        }

        _ = await Assert.That(await AuditIdsAsync(ct)).IsEqualTo("0");

        // The store says so clearly at startup, and a write still succeeds.
        var builder = new NpgsqlConnectionStringBuilder(postgres.ContentConnectionString)
        {
            Options = "-c role=forgecms_writer",
        };
        await using var writer = NpgsqlDataSource.Create(builder);
        var store = new PostgreSqlAuditStore(writer, 2, new FakeTimeProvider(Now));
        _ = await Assert.That(async () => await store.ApplyRetentionAsync(ct)).Throws<InvalidOperationException>();

        await store.AppendAsync(Entry("1", Now), ct);

        _ = await Assert.That(await AuditIdsAsync(ct)).IsEqualTo("0,1");
    }

    [Test]
    public async Task Metrics_Apply_DeletesOnlyDaysBeforeTheOldestKeptMonth(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await SeedMetricsAsync(ct, new DateOnly(2031, 2, 28), new DateOnly(2031, 3, 1));
        var store = new PostgreSqlMetricsStore(postgres.Content, 2, new FakeTimeProvider(Now));

        await store.ApplyRetentionAsync(ct);

        _ = await Assert.That(await MetricsDaysAsync(ct)).IsEqualTo("2031-03-01|2031-03-01");
    }

    [Test]
    public async Task Metrics_Add_AppliesOnTheFirstWriteAndWhenANewMonthBegins(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await SeedMetricsAsync(ct, new DateOnly(2031, 2, 28));
        var time = new FakeTimeProvider(Now);
        var store = new PostgreSqlMetricsStore(postgres.Content, 2, time);

        await store.AddAsync(Batch(new DateOnly(2031, 3, 31)), ct);
        _ = await Assert.That(await MetricsDaysAsync(ct)).IsEqualTo("2031-03-31|2031-03-31");

        time.SetUtcNow(new DateTimeOffset(2031, 6, 1, 0, 0, 0, TimeSpan.Zero));
        await store.AddAsync(Batch(new DateOnly(2031, 6, 1)), ct);
        _ = await Assert.That(await MetricsDaysAsync(ct)).IsEqualTo("2031-06-01|2031-06-01");
    }

    [Test]
    public async Task Metrics_WithoutRetention_KeepsEverything(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await SeedMetricsAsync(ct, new DateOnly(2000, 1, 1));
        var store = new PostgreSqlMetricsStore(postgres.Content, null, new FakeTimeProvider(Now));

        await store.ApplyRetentionAsync(ct);

        _ = await Assert.That(await MetricsDaysAsync(ct)).IsEqualTo("2000-01-01|2000-01-01");
    }

    [Test]
    [Arguments(0, 0)]
    [Arguments(1201, 121)]
    public async Task Constructor_WithAnInvalidRetention_Throws(int audit, int metrics, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = await Assert
            .That(() => new PostgreSqlAuditStore(postgres.Content, audit))
            .Throws<ArgumentOutOfRangeException>();
        _ = await Assert
            .That(() => new PostgreSqlMetricsStore(postgres.Content, metrics))
            .Throws<ArgumentOutOfRangeException>();
    }

    private static AuditEntry Entry(string id, DateTimeOffset timestamp) =>
        new(
            id,
            timestamp,
            "user-1",
            AuditSource.Admin,
            AuditAction.Created,
            AuditTargetType.Content,
            "a.md",
            null,
            null
        );

    private static MetricsBatch Batch(DateOnly day) =>
        new(day, new Dictionary<string, long>(StringComparer.Ordinal) { ["/a"] = 1 }, 0, 0);

    private async Task SeedAuditAsync(CancellationToken ct, params DateTimeOffset[] timestamps)
    {
        ct.ThrowIfCancellationRequested();
        await ExecuteAsync("TRUNCATE audit_entry", ct);
        var store = new PostgreSqlAuditStore(postgres.Content);
        for (var i = 0; i < timestamps.Length; i++)
        {
            await store.AppendAsync(Entry($"{i}", timestamps[i]), ct);
        }
    }

    private async Task SeedMetricsAsync(CancellationToken ct, params DateOnly[] days)
    {
        ct.ThrowIfCancellationRequested();
        await ExecuteAsync("TRUNCATE metrics_day, metrics_page_view", ct);
        var store = new PostgreSqlMetricsStore(postgres.Content);
        foreach (var day in days)
        {
            await store.AddAsync(Batch(day), ct);
        }
    }

    private async Task ExecuteAsync(string sql, CancellationToken ct, bool ignoreMissing = false)
    {
        ct.ThrowIfCancellationRequested();
        await using var command = postgres.Content.CreateCommand(sql);
        try
        {
            _ = await command.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ignoreMissing && ex.SqlState == PostgresErrorCodes.UndefinedObject)
        {
            // The role does not exist yet.
        }
    }

    private Task<string> AuditIdsAsync(CancellationToken ct) =>
        ScalarAsync("SELECT coalesce(string_agg(id, ',' ORDER BY id), '') FROM audit_entry", ct);

    private Task<string> MetricsDaysAsync(CancellationToken ct) =>
        ScalarAsync(
            "SELECT (SELECT string_agg(day::text, ',' ORDER BY day) FROM metrics_day) || '|' || (SELECT string_agg(day::text, ',' ORDER BY day) FROM metrics_page_view)",
            ct
        );

    private async Task<string> ScalarAsync(string sql, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var command = postgres.Content.CreateCommand(sql);
        return (string)(await command.ExecuteScalarAsync(ct))!;
    }
}
