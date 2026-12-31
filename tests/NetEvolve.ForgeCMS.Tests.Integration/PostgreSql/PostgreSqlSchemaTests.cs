namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.PostgreSql.Schema;
using Npgsql;

/// <summary>The schema migrations: embedded scripts, a version table, safe to run again.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlSchemaTests(PostgreSqlFixture postgres)
{
    [Test]
    public async Task Migrate_OnEmptyDatabase_CreatesTablesAndRecordsVersions(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await ResetAsync(cancellationToken);

        var applied = await PostgreSqlSchema.MigrateAsync(postgres.Migrations, cancellationToken);

        _ = await Assert.That(applied).IsGreaterThanOrEqualTo(1);
        await using var command = postgres.Migrations.CreateCommand(
            "SELECT (SELECT count(*) FROM schema_version), to_regclass('content_item')::text"
        );
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        _ = await reader.ReadAsync(cancellationToken);
        _ = await Assert.That(reader.GetInt64(0)).IsEqualTo((long)applied);
        _ = await Assert.That(reader.GetString(1)).IsEqualTo("content_item");
    }

    [Test]
    public async Task Migrate_Twice_AppliesNothingTheSecondTime(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = await PostgreSqlSchema.MigrateAsync(postgres.Migrations, cancellationToken);

        var second = await PostgreSqlSchema.MigrateAsync(postgres.Migrations, cancellationToken);

        _ = await Assert.That(second).IsEqualTo(0);
    }

    [Test]
    public async Task Migrate_Concurrently_AppliesEachScriptOnce(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var results = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => PostgreSqlSchema.MigrateAsync(postgres.Content, cancellationToken))
        );

        _ = await Assert.That(results.Sum()).IsEqualTo(0);
    }

    private async Task ResetAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // The migrations database is used by this class only; dropping the schema removes every table the scripts create.
        await using var command = postgres.Migrations.CreateCommand(
            "DROP SCHEMA public CASCADE; CREATE SCHEMA public;"
        );
        _ = await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
