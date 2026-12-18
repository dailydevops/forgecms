namespace NetEvolve.ForgeCMS.Tests.Unit.Audit;

using NetEvolve.Extensions.TUnit;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Audit;
using NetEvolve.ForgeCMS.Tests.Contracts.Audit;

/// <summary>Runs the <see cref="IAuditStore"/> contract against the in-memory store of the core package.</summary>
[UnitTest]
[InheritsTests]
public sealed class InMemoryAuditStoreTests : AuditStoreContractTests
{
    /// <inheritdoc/>
    protected override IAuditStore CreateStore() => new InMemoryAuditStore(capacity: 1000);

    [Test]
    public async Task Append_BeyondCapacity_DropsTheOldest()
    {
        var store = new InMemoryAuditStore(capacity: 2);
        for (var i = 0; i < 3; i++)
        {
            await store.AppendAsync(
                new AuditEntry(
                    $"id-{i}",
                    DateTimeOffset.UnixEpoch,
                    null,
                    AuditSource.FileSystem,
                    AuditAction.Created,
                    AuditTargetType.Content,
                    "docs/a.md",
                    null,
                    null
                ),
                default
            );
        }

        var page = await store.ReadAsync(new AuditQuery(10), default);

        _ = await Assert.That(page.Entries.Select(e => e.Id).ToList()).IsEquivalentTo(["id-2", "id-1"]);
    }

    [Test]
    public async Task Capacity_Zero_IsRefused() =>
        _ = await Assert.That(() => new InMemoryAuditStore(0)).Throws<ArgumentOutOfRangeException>();
}
