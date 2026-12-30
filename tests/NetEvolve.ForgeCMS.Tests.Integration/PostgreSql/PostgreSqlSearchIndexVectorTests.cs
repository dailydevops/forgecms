namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.PostgreSql.Search;

/// <summary>The storage details of <see cref="PostgreSqlSearchIndex"/> that the shared contract cannot see.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlSearchIndexVectorTests(PostgreSqlFixture postgres)
{
    private static SearchDocument Doc(string path, string title, string body = "", string[]? tags = null) =>
        new()
        {
            Path = new ContentPath(path),
            Title = title,
            Body = body,
            Tags = tags ?? [],
        };

    private static async Task<SearchResult> Ask(
        PostgreSqlSearchIndex index,
        string text,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = SearchQuery.TryCreate(text, 1, SearchLimits.MaxPageSize, out var query, out _);
        return await index.SearchAsync(query!, cancellationToken);
    }

    [Test]
    public async Task Upsert_MaintainsTheTsvectorColumn_WithWeightedLexemes(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using (var clear = postgres.Content.CreateCommand("DELETE FROM search_document"))
        {
            _ = await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        var index = new PostgreSqlSearchIndex(postgres.Content);
        await index.UpsertAsync(Doc("a", "Zeta", "zeta beta", ["Beta"]), cancellationToken);

        await using var command = postgres.Content.CreateCommand(
            "SELECT tsv::text FROM search_document WHERE path = 'a'"
        );
        var vector = (string?)await command.ExecuteScalarAsync(cancellationToken);

        _ = await Assert.That(vector).IsEqualTo("'BETA':2B,3C 'ZETA':1A,3C");
    }

    [Test]
    public async Task Upsert_AMaximumBodyOfDistinctMultiByteWords_StaysSearchable(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using (var clear = postgres.Content.CreateCommand("DELETE FROM search_document"))
        {
            _ = await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        var body = new StringBuilder();
        for (var i = 0; body.Length < SearchLimits.MaxBodyLength - 3; i++)
        {
            _ = body.Append((char)(0x4E00 + (i % 20000))).Append((char)(0x4E00 + (i / 20000))).Append(' ');
        }

        var index = new PostgreSqlSearchIndex(postgres.Content);
        await index.UpsertAsync(Doc("big", "headline", body.ToString(), ["tagged"]), cancellationToken);

        _ = await Assert.That((await Ask(index, "headline tagged", cancellationToken)).TotalCount).IsEqualTo(1);
        _ = await Assert.That((await Ask(index, "\u4E00", cancellationToken)).TotalCount).IsEqualTo(1);
    }
}
