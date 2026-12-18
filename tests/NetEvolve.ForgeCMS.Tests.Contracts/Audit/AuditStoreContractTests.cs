namespace NetEvolve.ForgeCMS.Tests.Contracts.Audit;

using NetEvolve.ForgeCMS.Abstractions.Audit;
using TUnit.Assertions.Enums;

/// <summary>
/// Contract every <see cref="IAuditStore"/> implementation must pass. To run it against an implementation,
/// derive a concrete test class and override <see cref="CreateStore"/>; TUnit runs the inherited tests.
/// Each test gets a fresh, empty store.
/// </summary>
public abstract class AuditStoreContractTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Creates a fresh, empty store for one test.</summary>
    /// <returns>The store under test.</returns>
    protected abstract IAuditStore CreateStore();

    private static AuditEntry Entry(
        int minute,
        string? subject = "user-1",
        AuditTargetType type = AuditTargetType.Content,
        string target = "docs/a.md"
    ) =>
        new(
            $"id-{minute}",
            Start.AddMinutes(minute),
            subject,
            subject is null ? AuditSource.FileSystem : AuditSource.Admin,
            AuditAction.Updated,
            type,
            target,
            "target-id",
            "v1"
        );

    private static async Task<IAuditStore> FilledAsync(IAuditStore store, int count)
    {
        for (var i = 0; i < count; i++)
        {
            await store.AppendAsync(Entry(i), default);
        }

        return store;
    }

    [Test]
    public async Task Read_EmptyStore_ReturnsEmptyPage()
    {
        var page = await CreateStore().ReadAsync(new AuditQuery(10), default);

        _ = await Assert.That(page.Entries.Count).IsEqualTo(0);
        _ = await Assert.That(page.HasMore).IsFalse();
    }

    [Test]
    public async Task Read_ReturnsAppendedEntryUnchanged()
    {
        var store = CreateStore();
        var entry = Entry(1);

        await store.AppendAsync(entry, default);
        var read = (await store.ReadAsync(new AuditQuery(10), default)).Entries.Single();

        _ = await Assert.That(read).IsEqualTo(entry);
    }

    [Test]
    public async Task Read_ReturnsNewestFirst()
    {
        var store = await FilledAsync(CreateStore(), 5);

        var ids = (await store.ReadAsync(new AuditQuery(10), default)).Entries.Select(e => e.Id).ToList();

        _ = await Assert
            .That(ids)
            .IsEquivalentTo(["id-4", "id-3", "id-2", "id-1", "id-0"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_PagesWithSkip_AndReportsHasMore()
    {
        var store = await FilledAsync(CreateStore(), 5);

        var first = await store.ReadAsync(new AuditQuery(2), default);
        var second = await store.ReadAsync(new AuditQuery(2, skip: 2), default);
        var last = await store.ReadAsync(new AuditQuery(2, skip: 4), default);

        _ = await Assert
            .That(first.Entries.Select(e => e.Id).ToList())
            .IsEquivalentTo(["id-4", "id-3"], CollectionOrdering.Matching);
        _ = await Assert.That(first.HasMore).IsTrue();
        _ = await Assert
            .That(second.Entries.Select(e => e.Id).ToList())
            .IsEquivalentTo(["id-2", "id-1"], CollectionOrdering.Matching);
        _ = await Assert.That(second.HasMore).IsTrue();
        _ = await Assert
            .That(last.Entries.Select(e => e.Id).ToList())
            .IsEquivalentTo(["id-0"], CollectionOrdering.Matching);
        _ = await Assert.That(last.HasMore).IsFalse();
    }

    [Test]
    public async Task Read_ExactlyOnePage_HasNoMore()
    {
        var store = await FilledAsync(CreateStore(), 3);

        var page = await store.ReadAsync(new AuditQuery(3), default);

        _ = await Assert.That(page.Entries.Count).IsEqualTo(3);
        _ = await Assert.That(page.HasMore).IsFalse();
    }

    [Test]
    public async Task Read_PageSizeBoundsTheResult()
    {
        var store = await FilledAsync(CreateStore(), AuditQuery.MaxPageSize + 5);

        var page = await store.ReadAsync(new AuditQuery(AuditQuery.MaxPageSize), default);

        _ = await Assert.That(page.Entries.Count).IsEqualTo(AuditQuery.MaxPageSize);
        _ = await Assert.That(page.HasMore).IsTrue();
    }

    [Test]
    public async Task Read_TimeRange_FromIsInclusive_ToIsExclusive()
    {
        var store = await FilledAsync(CreateStore(), 5);

        var page = await store.ReadAsync(
            new AuditQuery(10, from: Start.AddMinutes(1), to: Start.AddMinutes(4)),
            default
        );

        _ = await Assert
            .That(page.Entries.Select(e => e.Id).ToList())
            .IsEquivalentTo(["id-3", "id-2", "id-1"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_FiltersBySubject()
    {
        var store = CreateStore();
        await store.AppendAsync(Entry(0, "user-1"), default);
        await store.AppendAsync(Entry(1, "user-2"), default);
        await store.AppendAsync(Entry(2, null), default);

        var page = await store.ReadAsync(new AuditQuery(10, subjectId: "user-2"), default);

        _ = await Assert
            .That(page.Entries.Select(e => e.Id).ToList())
            .IsEquivalentTo(["id-1"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_FiltersByTargetType()
    {
        var store = CreateStore();
        await store.AppendAsync(Entry(0, type: AuditTargetType.Content), default);
        await store.AppendAsync(Entry(1, type: AuditTargetType.Asset, target: "media/a.png"), default);
        await store.AppendAsync(Entry(2, null, AuditTargetType.Settings, "forgecms.yaml"), default);

        var page = await store.ReadAsync(new AuditQuery(10, targetType: AuditTargetType.Asset), default);

        _ = await Assert
            .That(page.Entries.Select(e => e.Id).ToList())
            .IsEquivalentTo(["id-1"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Read_CombinesFilters_BeforePaging()
    {
        var store = CreateStore();
        for (var i = 0; i < 6; i++)
        {
            await store.AppendAsync(Entry(i, i % 2 == 0 ? "user-1" : "user-2"), default);
        }

        var page = await store.ReadAsync(new AuditQuery(2, skip: 1, subjectId: "user-1"), default);

        _ = await Assert
            .That(page.Entries.Select(e => e.Id).ToList())
            .IsEquivalentTo(["id-2", "id-0"], CollectionOrdering.Matching);
        _ = await Assert.That(page.HasMore).IsFalse();
    }

    [Test]
    public async Task Append_And_Read_NullArguments_Throw()
    {
        var store = CreateStore();

        _ = await Assert.That(async () => await store.AppendAsync(null!, default)).Throws<ArgumentNullException>();
        _ = await Assert.That(async () => await store.ReadAsync(null!, default)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Append_CanceledToken_Throws()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await CreateStore().AppendAsync(Entry(0), cts.Token))
            .Throws<OperationCanceledException>();
    }
}
