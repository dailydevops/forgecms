namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.PostgreSql.Schema;
using Npgsql;

/// <summary>A migrated database of its own, for tests that must not see the rows of other tests.</summary>
internal sealed class PostgreSqlTestDatabase : IAsyncDisposable
{
    private PostgreSqlTestDatabase(NpgsqlDataSource dataSource) => DataSource = dataSource;

    internal NpgsqlDataSource DataSource { get; }

    internal static async Task<PostgreSqlTestDatabase> CreateAsync(PostgreSqlFixture postgres, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var name = "t" + Guid.NewGuid().ToString("N");
        // A generated identifier, never input: a database name cannot be a parameter.
        await using var create = postgres.Content.CreateCommand($"CREATE DATABASE {name}");
        _ = await create.ExecuteNonQueryAsync(ct);
        var builder = new NpgsqlConnectionStringBuilder(postgres.ContentConnectionString) { Database = name };
        var dataSource = NpgsqlDataSource.Create(builder.ConnectionString);
        _ = await PostgreSqlSchema.MigrateAsync(dataSource, ct);
        return new PostgreSqlTestDatabase(dataSource);
    }

    public ValueTask DisposeAsync() => DataSource.DisposeAsync();
}
