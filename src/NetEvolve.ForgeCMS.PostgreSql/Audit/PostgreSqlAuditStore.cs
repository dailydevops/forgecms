namespace NetEvolve.ForgeCMS.PostgreSql.Audit;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using Npgsql;
using NpgsqlTypes;

/// <summary>
/// <see cref="IAuditStore"/> on PostgreSQL: an append-only table (the schema turns updates and deletes into no-ops;
/// only the retention and a deliberate erasure by the table owner delete).
/// Reads return the newest entry first, in the order they were appended.
/// </summary>
public sealed class PostgreSqlAuditStore : IAuditStore
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly Retention _retention;

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlAuditStore"/> class.</summary>
    /// <param name="dataSource">The migrated database.</param>
    /// <param name="retentionMonths">
    /// Entries of months older than the current month (UTC) minus this number are deleted, 1 to 1200; <see langword="null"/>
    /// keeps everything. The connection must use the role that owns the table.
    /// </param>
    /// <param name="time">The clock, or <see langword="null"/> for the system clock.</param>
    /// <param name="logger">The logger, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="retentionMonths"/> is out of range.</exception>
    public PostgreSqlAuditStore(
        NpgsqlDataSource dataSource,
        int? retentionMonths = null,
        TimeProvider? time = null,
        ILogger<PostgreSqlAuditStore>? logger = null
    )
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        _dataSource = dataSource;
        _retention = new Retention(
            retentionMonths,
            1200,
            time ?? TimeProvider.System,
            (ILogger?)logger ?? NullLogger.Instance,
            DeleteBeforeAsync
        );
    }

    /// <summary>
    /// Deletes the expired entries now. Call it at startup after the migration; a new month is handled by the first append.
    /// Does nothing without a retention.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the entries are deleted.</returns>
    /// <exception cref="InvalidOperationException">The role does not own the table.</exception>
    public Task ApplyRetentionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _retention.ApplyAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        cancellationToken.ThrowIfCancellationRequested();

        await _retention.ApplyOnWriteAsync(cancellationToken).ConfigureAwait(false);

        using var command = _dataSource.CreateCommand(
            "INSERT INTO audit_entry (id, ts, subject_id, source, action, target_type, target, target_id, version) VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9)"
        );
        _ = command.Parameters.Add(new NpgsqlParameter { Value = entry.Id });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = entry.Timestamp });
        _ = command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = entry.SubjectId });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = entry.Source.ToString() });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = entry.Action.ToString() });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = entry.TargetType.ToString() });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = entry.Target });
        _ = command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = entry.TargetId });
        _ = command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = entry.Version });
        _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask<AuditPage> ReadAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        // One row more than the page tells whether there is more.
        using var command = _dataSource.CreateCommand(
            """
            SELECT id, ts, subject_id, source, action, target_type, target, target_id, version
            FROM audit_entry
            WHERE ($1::timestamptz IS NULL OR ts >= $1)
              AND ($2::timestamptz IS NULL OR ts < $2)
              AND ($3::text IS NULL OR subject_id = $3)
              AND ($4::text IS NULL OR target_type = $4)
            ORDER BY seq DESC
            LIMIT $5 OFFSET $6
            """
        );
        _ = command.Parameters.Add(
            new NpgsqlParameter<DateTimeOffset?> { NpgsqlDbType = NpgsqlDbType.TimestampTz, TypedValue = query.From }
        );
        _ = command.Parameters.Add(
            new NpgsqlParameter<DateTimeOffset?> { NpgsqlDbType = NpgsqlDbType.TimestampTz, TypedValue = query.To }
        );
        _ = command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = query.SubjectId });
        _ = command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = query.TargetType?.ToString() });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = query.PageSize + 1 });
        _ = command.Parameters.Add(new NpgsqlParameter { Value = query.Skip });

        var entries = new List<AuditEntry>();
        using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            entries.Add(
                new AuditEntry(
                    reader.GetString(0),
                    await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken).ConfigureAwait(false),
                    await OptionalAsync(reader, 2, cancellationToken).ConfigureAwait(false),
                    Enum.Parse<AuditSource>(reader.GetString(3)),
                    Enum.Parse<AuditAction>(reader.GetString(4)),
                    Enum.Parse<AuditTargetType>(reader.GetString(5)),
                    reader.GetString(6),
                    await OptionalAsync(reader, 7, cancellationToken).ConfigureAwait(false),
                    await OptionalAsync(reader, 8, cancellationToken).ConfigureAwait(false)
                )
            );
        }

        var hasMore = entries.Count > query.PageSize;
        return new AuditPage(hasMore ? entries[..query.PageSize] : entries, hasMore);
    }

    // The delete rule lets rows go only for the table owner and only in a transaction that says so.
    private async Task DeleteBeforeAsync(DateOnly firstKept, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var connection = await _dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        using (
            var allow = new NpgsqlCommand(
                "SELECT set_config('forgecms.audit_delete', 'on', true), pg_has_role(relowner, 'USAGE') FROM pg_class WHERE oid = 'audit_entry'::regclass",
                connection,
                transaction
            )
        )
        using (var reader = await allow.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false) || !reader.GetBoolean(1))
            {
                throw new InvalidOperationException(
                    "The audit retention needs the role that owns the 'audit_entry' table; nothing was deleted."
                );
            }
        }

        using (var delete = new NpgsqlCommand("DELETE FROM audit_entry WHERE ts < $1", connection, transaction))
        {
            _ = delete.Parameters.Add(
                new NpgsqlParameter { Value = new DateTimeOffset(firstKept, TimeOnly.MinValue, TimeSpan.Zero) }
            );
            _ = await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string?> OptionalAsync(
        NpgsqlDataReader reader,
        int ordinal,
        CancellationToken cancellationToken
    ) =>
        await reader.IsDBNullAsync(ordinal, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(ordinal);
}
