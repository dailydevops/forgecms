namespace NetEvolve.ForgeCMS.PostgreSql.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;
using Npgsql;
using NpgsqlTypes;

/// <summary>
/// <see cref="IAuditStore"/> on PostgreSQL: an append-only table (the schema turns updates and deletes into no-ops).
/// Reads return the newest entry first, in the order they were appended.
/// </summary>
public sealed class PostgreSqlAuditStore : IAuditStore
{
    private readonly NpgsqlDataSource _dataSource;

    /// <summary>Initializes a new instance of the <see cref="PostgreSqlAuditStore"/> class.</summary>
    /// <param name="dataSource">The migrated database.</param>
    public PostgreSqlAuditStore(NpgsqlDataSource dataSource)
    {
        ArgumentNullException.ThrowIfNull(dataSource);

        _dataSource = dataSource;
    }

    /// <inheritdoc/>
    public async ValueTask AppendAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        cancellationToken.ThrowIfCancellationRequested();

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

    private static async Task<string?> OptionalAsync(
        NpgsqlDataReader reader,
        int ordinal,
        CancellationToken cancellationToken
    ) =>
        await reader.IsDBNullAsync(ordinal, cancellationToken).ConfigureAwait(false) ? null : reader.GetString(ordinal);
}
