namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.PostgreSql.Audit;
using NetEvolve.ForgeCMS.Tests.Contracts.Audit;

/// <summary>Runs the <see cref="IAuditStore"/> contract against <see cref="PostgreSqlAuditStore"/> on a PostgreSQL container.</summary>
[InheritsTests]
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlAuditStoreTests(PostgreSqlFixture postgres) : AuditStoreContractTests
{
    /// <inheritdoc/>
    protected override IAuditStore CreateStore()
    {
        using var command = postgres.Content.CreateCommand("TRUNCATE audit_entry");
        _ = command.ExecuteNonQuery();
        return new PostgreSqlAuditStore(postgres.Content);
    }
}
