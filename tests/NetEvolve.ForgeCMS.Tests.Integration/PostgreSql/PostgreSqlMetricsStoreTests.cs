namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.Abstractions.Metrics;
using NetEvolve.ForgeCMS.PostgreSql.Metrics;
using NetEvolve.ForgeCMS.Tests.Contracts.Metrics;

/// <summary>Runs the <see cref="IMetricsStore"/> contract against <see cref="PostgreSqlMetricsStore"/> on a PostgreSQL container.</summary>
[InheritsTests]
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlMetricsStoreTests(PostgreSqlFixture postgres) : MetricsStoreContractTests
{
    /// <inheritdoc/>
    protected override IMetricsStore CreateStore()
    {
        using var command = postgres.Content.CreateCommand("TRUNCATE metrics_day, metrics_page_view");
        _ = command.ExecuteNonQuery();
        return new PostgreSqlMetricsStore(postgres.Content);
    }
}
