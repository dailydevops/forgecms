namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Audit;

/// <summary>
/// The file store persists the audit enums by name. Existing values keep reading, and the values added later
/// (<see cref="AuditAction.Migrated"/>, <see cref="AuditTargetType.Migration"/>) are appended, so numbers do not shift.
/// </summary>
public sealed class AuditEnumPersistenceTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private FileAuditStore NewStore()
    {
        var options = new ForgeCmsOptions();
        options.Audit.DataDirectory = _dir.Path;
        var store = new FileAuditStore(
            Options.Create(options),
            TimeProvider.System,
            NullLogger<FileAuditStore>.Instance
        );
        store.Initialize(_dir.Path);
        return store;
    }

    [Test]
    public async Task ExistingValues_KeepTheirNumbers()
    {
        _ = await Assert
            .That(Enum.GetValues<AuditAction>().Select(a => (a.ToString(), (int)a)))
            .IsEquivalentTo([("Created", 0), ("Updated", 1), ("Deleted", 2), ("Migrated", 3)]);
        _ = await Assert
            .That(Enum.GetValues<AuditTargetType>().Select(a => (a.ToString(), (int)a)))
            .IsEquivalentTo([("Content", 0), ("Asset", 1), ("Settings", 2), ("Migration", 3)]);
    }

    [Test]
    public async Task Read_LineWrittenBeforeTheNewValues_StillReads(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        await File.WriteAllTextAsync(
            Path.Combine(_dir.Path, "audit-2031-05.jsonl"),
            "{\"id\":\"old\",\"ts\":\"2031-05-06T07:08:09+00:00\",\"src\":\"Admin\",\"act\":\"Deleted\",\"type\":\"Settings\",\"target\":\"site\"}\n",
            ct
        );

        var page = await store.ReadAsync(new AuditQuery(10), ct);

        _ = await Assert.That(page.Entries.Count).IsEqualTo(1);
        _ = await Assert.That(page.Entries[0].Action).IsEqualTo(AuditAction.Deleted);
        _ = await Assert.That(page.Entries[0].TargetType).IsEqualTo(AuditTargetType.Settings);
    }

    [Test]
    public async Task Append_MigratedEntry_RoundTripsByName(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = NewStore();
        var entry = new AuditEntry(
            "m1",
            new DateTimeOffset(2031, 5, 6, 7, 8, 9, TimeSpan.Zero),
            "user-1",
            AuditSource.Admin,
            AuditAction.Migrated,
            AuditTargetType.Migration,
            "a -> b",
            null,
            null
        );

        await store.AppendAsync(entry, ct);
        var page = await store.ReadAsync(new AuditQuery(10, targetType: AuditTargetType.Migration), ct);
        var text = await File.ReadAllTextAsync(Directory.GetFiles(_dir.Path, "*.jsonl").Single(), ct);

        _ = await Assert.That(page.Entries).IsEquivalentTo([entry]);
        _ = await Assert.That(text).Contains("\"act\":\"Migrated\"").And.Contains("\"type\":\"Migration\"");
    }
}
