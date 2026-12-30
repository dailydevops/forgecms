namespace NetEvolve.ForgeCMS.PostgreSql.Schema;

using Npgsql;

/// <summary>Applies the embedded schema migration scripts.</summary>
/// <remarks>
/// Scripts are the embedded <c>Schema/Migrations/NNNN_name.sql</c> resources, applied in name order, each in its own transaction,
/// and recorded in the <c>schema_version</c> table. An advisory lock serializes concurrent runs.
/// </remarks>
public static class PostgreSqlSchema
{
    // Arbitrary constant key of the advisory lock that serializes migrations.
    private const string Lock = "SELECT pg_advisory_lock(77012345)";
    private const string Unlock = "SELECT pg_advisory_unlock(77012345)";
    private const string CreateVersionTable =
        "CREATE TABLE IF NOT EXISTS schema_version (version integer PRIMARY KEY, name text NOT NULL, applied_at timestamptz NOT NULL DEFAULT now())";

    /// <summary>Applies every migration script not yet recorded in the version table.</summary>
    /// <param name="dataSource">The database.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The number of scripts applied.</returns>
    public static async Task<int> MigrateAsync(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(dataSource);

        using var connection = await dataSource.OpenConnectionAsync(ct).ConfigureAwait(false);
        await RunAsync(connection, null, ct, new NpgsqlBatchCommand(Lock)).ConfigureAwait(false);
        try
        {
            await RunAsync(connection, null, ct, new NpgsqlBatchCommand(CreateVersionTable)).ConfigureAwait(false);
            var applied = await AppliedAsync(connection, ct).ConfigureAwait(false);
            var count = 0;
            foreach (var (version, name, sql) in Scripts())
            {
                if (applied.Contains(version))
                {
                    continue;
                }

                using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
                var record = new NpgsqlBatchCommand("INSERT INTO schema_version (version, name) VALUES ($1, $2)")
                {
                    Parameters =
                    {
                        new() { Value = version },
                        new() { Value = name },
                    },
                };
                // ponytail: splits on ';', so a script holds no semicolon inside a statement (no function bodies); add a marker line when one is needed.
                var statements = sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(statement => new NpgsqlBatchCommand(statement))
                    .ToArray();
                await RunAsync(connection, transaction, ct, statements).ConfigureAwait(false);
                await RunAsync(connection, transaction, ct, record).ConfigureAwait(false);
                await transaction.CommitAsync(ct).ConfigureAwait(false);
                count++;
            }

            return count;
        }
        finally
        {
            await RunAsync(connection, null, CancellationToken.None, new NpgsqlBatchCommand(Unlock))
                .ConfigureAwait(false);
        }
    }

    private static async Task RunAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction? transaction,
        CancellationToken ct,
        params NpgsqlBatchCommand[] commands
    )
    {
        ct.ThrowIfCancellationRequested();
        using var batch = new NpgsqlBatch(connection, transaction);
        foreach (var command in commands)
        {
            batch.BatchCommands.Add(command);
        }

        _ = await batch.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private static async Task<HashSet<int>> AppliedAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = new HashSet<int>();
        using var command = new NpgsqlCommand("SELECT version FROM schema_version", connection);
        using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            _ = result.Add(reader.GetInt32(0));
        }

        return result;
    }

    private static IEnumerable<(int Version, string Name, string Sql)> Scripts()
    {
        var assembly = typeof(PostgreSqlSchema).Assembly;
        foreach (
            var resource in assembly
                .GetManifestResourceNames()
                .Where(n => n.EndsWith(".sql", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
        )
        {
            // The resource name ends with NNNN_name.sql; the file name holds no further dot.
            var parts = resource.Split('.');
            var name = parts[^2];
            var version = int.Parse(
                name[..name.IndexOf('_', StringComparison.Ordinal)],
                System.Globalization.CultureInfo.InvariantCulture
            );
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            yield return (version, name, reader.ReadToEnd());
        }
    }
}
