namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.PostgreSql.Audit;

/// <summary>The audit table is append-only: updates and deletes change nothing.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlAuditAppendOnlyTests(PostgreSqlFixture postgres)
{
    [Test]
    public async Task UpdateAndDelete_ChangeNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using (var clear = postgres.Content.CreateCommand("TRUNCATE audit_entry"))
        {
            _ = await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        var store = new PostgreSqlAuditStore(postgres.Content);
        await store.AppendAsync(
            new AuditEntry(
                "id-1",
                new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero),
                "user-1",
                AuditSource.Admin,
                AuditAction.Created,
                AuditTargetType.Content,
                "docs/a.md",
                null,
                null
            ),
            cancellationToken
        );

        await using (
            var tamper = postgres.Content.CreateCommand("UPDATE audit_entry SET target = 'x'; DELETE FROM audit_entry")
        )
        {
            _ = await tamper.ExecuteNonQueryAsync(cancellationToken);
        }

        var page = await store.ReadAsync(new AuditQuery(10), cancellationToken);
        _ = await Assert.That(page.Entries.Count).IsEqualTo(1);
        _ = await Assert.That(page.Entries[0].Target).IsEqualTo("docs/a.md");
    }
}
