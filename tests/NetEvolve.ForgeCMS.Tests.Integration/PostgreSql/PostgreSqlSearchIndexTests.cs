namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.PostgreSql.Search;
using NetEvolve.ForgeCMS.Tests.Contracts.Search;

/// <summary>Runs the <see cref="ISearchIndex"/> contract against <see cref="PostgreSqlSearchIndex"/> on a PostgreSQL container.</summary>
[InheritsTests]
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlSearchIndexTests(PostgreSqlFixture postgres) : SearchIndexContractTests
{
    /// <inheritdoc/>
    protected override ISearchIndex Create()
    {
        // Each test starts with an empty table; the index instance starts in the building state.
        using var command = postgres.Content.CreateCommand("DELETE FROM search_document");
        _ = command.ExecuteNonQuery();
        return new PostgreSqlSearchIndex(postgres.Content);
    }
}
