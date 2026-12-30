namespace NetEvolve.ForgeCMS.Tests.Integration.PostgreSql;

using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.PostgreSql.Audit;

/// <summary>The audit table stores the enums as text by name, so values added later need no schema change and old rows keep reading.</summary>
[NotInParallel("postgres")]
[Timeout(300_000)]
[ClassDataSource<PostgreSqlFixture>(Shared = SharedType.PerTestSession)]
public sealed class PostgreSqlAuditEnumPersistenceTests(PostgreSqlFixture postgres)
{
    [Test]
    public async Task OldRowAndMigratedEntry_BothRead(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using (var clear = postgres.Content.CreateCommand("TRUNCATE audit_entry"))
        {
            _ = await clear.ExecuteNonQueryAsync(cancellationToken);
        }

        var store = new PostgreSqlAuditStore(postgres.Content);
        var at = new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);
        await store.AppendAsync(
            new AuditEntry(
                "old",
                at,
                "user-1",
                AuditSource.Admin,
                AuditAction.Deleted,
                AuditTargetType.Settings,
                "site",
                null,
                null
            ),
            cancellationToken
        );
        await store.AppendAsync(
            new AuditEntry(
                "new",
                at.AddMinutes(1),
                "user-1",
                AuditSource.Admin,
                AuditAction.Migrated,
                AuditTargetType.Migration,
                "a -> b",
                null,
                null
            ),
            cancellationToken
        );

        var page = await store.ReadAsync(new AuditQuery(10), cancellationToken);
        var migrations = await store.ReadAsync(
            new AuditQuery(10, targetType: AuditTargetType.Migration),
            cancellationToken
        );

        _ = await Assert.That(page.Entries.Count).IsEqualTo(2);
        _ = await Assert
            .That(page.Entries.Select(e => e.Action))
            .Contains(AuditAction.Deleted)
            .And.Contains(AuditAction.Migrated);
        _ = await Assert.That(migrations.Entries.Single().Id).IsEqualTo("new");
    }
}
