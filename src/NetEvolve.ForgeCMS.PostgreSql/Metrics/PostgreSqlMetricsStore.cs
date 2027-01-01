namespace NetEvolve.ForgeCMS.PostgreSql.Metrics;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Metrics;
using Npgsql;

/// <summary>
/// <see cref="IMetricsStore"/> on PostgreSQL: aggregated counters per day and page key, no individual events. Additions
/// are atomic, saturate at <see cref="long.MaxValue"/> and are serialized per day by the row lock of the day.
/// </summary>
public sealed class PostgreSqlMetricsStore : IMetricsStore
{
    // The row lock of the day taken by the upsert serializes concurrent adds; sums saturate at long.MaxValue.
    private const string UpsertDay = """
        INSERT INTO metrics_day (day, searches, searches_without_results) VALUES ($1, $2, $3)
        ON CONFLICT (day) DO UPDATE SET
            searches = LEAST(metrics_day.searches::numeric + EXCLUDED.searches, 9223372036854775807)::bigint,
            searches_without_results = LEAST(metrics_day.searches_without_results::numeric + EXCLUDED.searches_without_results, 9223372036854775807)::bigint
        """;
    private const string UpsertView = """
        INSERT INTO metrics_page_view (day, key, views) VALUES ($1, $2, $3)
        ON CONFLICT (day, key) DO UPDATE SET
            views = LEAST(metrics_page_view.views::numeric + EXCLUDED.views, 9223372036854775807)::bigint
        """;

    private readonly NpgsqlDataSource _dataSource;
    private readonly Retention _retention;

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlMetricsStore"/> class.</summary>
    /// <param name="dataSource">The migrated database.</param>
    /// <param name="retentionMonths">
    /// Days of months older than the current month (UTC) minus this number are deleted, 1 to 120; <see langword="null"/>
    /// keeps everything.
    /// </param>
    /// <param name="time">The clock, or <see langword="null"/> for the system clock.</param>
    /// <param name="logger">The logger, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="retentionMonths"/> is out of range.</exception>
    public PostgreSqlMetricsStore(
        NpgsqlDataSource dataSource,
        int? retentionMonths = null,
        TimeProvider? time = null,
        ILogger<PostgreSqlMetricsStore>? logger = null
    )
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        _dataSource = dataSource;
        _retention = new Retention(
            retentionMonths,
            120,
            time ?? TimeProvider.System,
            (ILogger?)logger ?? NullLogger.Instance,
            DeleteBeforeAsync
        );
    }

    /// <summary>
    /// Deletes the expired days now. Call it at startup after the migration; a new month is handled by the first add.
    /// Does nothing without a retention.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the days are deleted.</returns>
    public Task ApplyRetentionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _retention.ApplyAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask AddAsync(MetricsBatch batch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batch);
        cancellationToken.ThrowIfCancellationRequested();
        batch.Validate();

        // In its own transaction before the add, so a failure never makes the caller add the batch twice.
        await _retention.ApplyOnWriteAsync(cancellationToken).ConfigureAwait(false);

        using var connection = await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        // The upsert takes the row lock of the day, so concurrent adds for one day run one after the other.
        using (
            var day = new NpgsqlCommand(UpsertDay, connection, transaction)
            {
                Parameters =
                {
                    new() { Value = batch.Day },
                    new() { Value = batch.Searches },
                    new() { Value = batch.SearchesWithoutResults },
                },
            }
        )
        {
            _ = await day.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        if (batch.PageViews.Count > 0)
        {
            var views = await TargetsAsync(connection, transaction, batch, cancellationToken).ConfigureAwait(false);
            using var upsert = new NpgsqlBatch(connection, transaction);
            foreach (var (key, delta) in views)
            {
                upsert.BatchCommands.Add(
                    new NpgsqlBatchCommand(UpsertView)
                    {
                        Parameters =
                        {
                            new() { Value = batch.Day },
                            new() { Value = key },
                            new() { Value = delta },
                        },
                    }
                );
            }

            _ = await upsert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<MetricsReport> ReadAsync(MetricsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        query.Validate();

        using var batch = _dataSource.CreateBatch();
        batch.BatchCommands.Add(
            new NpgsqlBatchCommand(
                "SELECT day, searches, searches_without_results FROM metrics_day WHERE day >= $1 AND day <= $2 ORDER BY day"
            )
            {
                Parameters =
                {
                    new() { Value = query.From },
                    new() { Value = query.To },
                },
            }
        );
        batch.BatchCommands.Add(
            new NpgsqlBatchCommand("SELECT day, key, views FROM metrics_page_view WHERE day >= $1 AND day <= $2")
            {
                Parameters =
                {
                    new() { Value = query.From },
                    new() { Value = query.To },
                },
            }
        );

        using var reader = await batch.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var days = new List<(DateOnly Day, long Searches, long Without)>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            days.Add(
                (
                    await reader.GetFieldValueAsync<DateOnly>(0, cancellationToken).ConfigureAwait(false),
                    reader.GetInt64(1),
                    reader.GetInt64(2)
                )
            );
        }

        _ = await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var views = new Dictionary<DateOnly, Dictionary<string, long>>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var day = await reader.GetFieldValueAsync<DateOnly>(0, cancellationToken).ConfigureAwait(false);
            if (!views.TryGetValue(day, out var keys))
            {
                keys = new Dictionary<string, long>(StringComparer.Ordinal);
                views[day] = keys;
            }

            keys[reader.GetString(1)] = reader.GetInt64(2);
        }

        var result = days.ConvertAll(d => new MetricsDay(
            d.Day,
            views.GetValueOrDefault(d.Day) ?? new Dictionary<string, long>(StringComparer.Ordinal),
            d.Searches,
            d.Without
        ));
        return new MetricsReport(result, false);
    }

    // The day rows first, the lock order of the add.
    private async Task DeleteBeforeAsync(DateOnly firstKept, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var batch = _dataSource.CreateBatch();
        batch.BatchCommands.Add(
            new NpgsqlBatchCommand("DELETE FROM metrics_day WHERE day < $1")
            {
                Parameters = { new() { Value = firstKept } },
            }
        );
        batch.BatchCommands.Add(
            new NpgsqlBatchCommand("DELETE FROM metrics_page_view WHERE day < $1")
            {
                Parameters = { new() { Value = firstKept } },
            }
        );

        // A batch without an explicit transaction runs in an implicit one.
        _ = await batch.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    // Mirrors the in-memory store: keys in ordinal order; a new key beyond the limit is counted on the collective key.
    private static async Task<SortedDictionary<string, long>> TargetsAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        MetricsBatch batch,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var known = new HashSet<string>(StringComparer.Ordinal);
        var realKeys = 0;
        using (
            var existing = new NpgsqlCommand(
                "SELECT key FROM metrics_page_view WHERE day = $1 AND key <> $2",
                connection,
                transaction
            )
            {
                Parameters =
                {
                    new() { Value = batch.Day },
                    new() { Value = MetricsLimits.CollectiveKey },
                },
            }
        )
        using (var reader = await existing.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            // ponytail: reads the keys of the day (at most MaxKeysPerDay); a count query would do if that ever hurts.
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                _ = known.Add(reader.GetString(0));
                realKeys++;
            }
        }

        var targets = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var (key, delta) in batch.PageViews.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var target =
                known.Contains(key) || realKeys < MetricsLimits.MaxKeysPerDay ? key : MetricsLimits.CollectiveKey;
            if (target == key && known.Add(key))
            {
                realKeys++;
            }

            var current = targets.GetValueOrDefault(target);
            targets[target] = long.MaxValue - current < delta ? long.MaxValue : current + delta;
        }

        return targets;
    }
}
