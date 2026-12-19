namespace NetEvolve.ForgeCMS.Tests.Contracts.Metrics;

using NetEvolve.ForgeCMS.Abstractions.Metrics;

/// <summary>
/// Contract every <see cref="IMetricsStore"/> implementation must pass. Derive a concrete test class and override
/// <see cref="CreateStore"/>; TUnit runs the inherited tests. Each test gets a fresh, empty store.
/// </summary>
public abstract class MetricsStoreContractTests
{
    private static readonly DateOnly Day1 = new(2030, 1, 1);

    /// <summary>Creates a fresh, empty store for one test.</summary>
    /// <returns>The store under test.</returns>
    protected abstract IMetricsStore CreateStore();

    private static MetricsBatch Batch(
        DateOnly day,
        long searches = 0,
        long without = 0,
        params (string Key, long Delta)[] views
    ) => new(day, views.ToDictionary(v => v.Key, v => v.Delta), searches, without);

    private static async Task<MetricsDay> OneDayAsync(IMetricsStore store, DateOnly day)
    {
        var report = await store.ReadAsync(new MetricsQuery(day, day), default);
        return report.Days.Single();
    }

    [Test]
    public async Task Read_EmptyStore_ReturnsNoDays()
    {
        var report = await CreateStore().ReadAsync(new MetricsQuery(Day1, Day1.AddDays(10)), default);

        _ = await Assert.That(report.Days.Count).IsEqualTo(0);
        _ = await Assert.That(report.HasMore).IsFalse();
    }

    [Test]
    public async Task Add_ThenRead_ReturnsTheCounters()
    {
        var store = CreateStore();
        await store.AddAsync(Batch(Day1, 5, 2, ("/a", 3), ("/b", 1)), default);

        var day = await OneDayAsync(store, Day1);

        _ = await Assert.That(day.Day).IsEqualTo(Day1);
        _ = await Assert.That(day.Searches).IsEqualTo(5L);
        _ = await Assert.That(day.SearchesWithoutResults).IsEqualTo(2L);
        _ = await Assert.That(day.PageViews["/a"]).IsEqualTo(3L);
        _ = await Assert.That(day.PageViews["/b"]).IsEqualTo(1L);
        _ = await Assert.That(day.PageViews.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Add_TwiceForTheSameDay_AddsTheDeltas()
    {
        var store = CreateStore();
        await store.AddAsync(Batch(Day1, 1, 1, ("/a", 2)), default);
        await store.AddAsync(Batch(Day1, 2, 0, ("/a", 3), ("/b", 1)), default);

        var day = await OneDayAsync(store, Day1);

        _ = await Assert.That(day.PageViews["/a"]).IsEqualTo(5L);
        _ = await Assert.That(day.PageViews["/b"]).IsEqualTo(1L);
        _ = await Assert.That(day.Searches).IsEqualTo(3L);
        _ = await Assert.That(day.SearchesWithoutResults).IsEqualTo(1L);
    }

    [Test]
    public async Task Add_DifferentDays_KeepsThemApart()
    {
        var store = CreateStore();
        await store.AddAsync(Batch(Day1, 1, 0, ("/a", 1)), default);
        await store.AddAsync(Batch(Day1.AddDays(1), 2, 0, ("/a", 4)), default);

        var report = await store.ReadAsync(new MetricsQuery(Day1, Day1.AddDays(1)), default);

        _ = await Assert.That(report.Days.Select(d => d.Day).ToList()).IsEquivalentTo([Day1, Day1.AddDays(1)]);
        _ = await Assert.That(report.Days[0].PageViews["/a"]).IsEqualTo(1L);
        _ = await Assert.That(report.Days[1].PageViews["/a"]).IsEqualTo(4L);
    }

    [Test]
    public async Task Read_RangeIsInclusive_AndLeavesOutDaysWithoutCounters()
    {
        var store = CreateStore();
        foreach (var offset in new[] { 0, 2, 4 })
        {
            await store.AddAsync(Batch(Day1.AddDays(offset), 1), default);
        }

        var report = await store.ReadAsync(new MetricsQuery(Day1.AddDays(2), Day1.AddDays(4)), default);

        _ = await Assert
            .That(report.Days.Select(d => d.Day).ToList())
            .IsEquivalentTo([Day1.AddDays(2), Day1.AddDays(4)]);
    }

    [Test]
    public async Task Read_ReturnsDaysOldestFirst()
    {
        var store = CreateStore();
        await store.AddAsync(Batch(Day1.AddDays(3), 1), default);
        await store.AddAsync(Batch(Day1, 1), default);
        await store.AddAsync(Batch(Day1.AddDays(1), 1), default);

        var report = await store.ReadAsync(new MetricsQuery(Day1, Day1.AddDays(5)), default);

        _ = await Assert
            .That(report.Days.Select(d => d.Day).ToList())
            .IsEquivalentTo([Day1, Day1.AddDays(1), Day1.AddDays(3)]);
    }

    [Test]
    public async Task Read_SingleDayRangeAndMaxRange_AreAccepted()
    {
        var store = CreateStore();

        _ = await store.ReadAsync(new MetricsQuery(Day1, Day1), default);
        _ = await store.ReadAsync(new MetricsQuery(Day1, Day1.AddDays(MetricsLimits.MaxDays - 1)), default);
    }

    [Test]
    public async Task Read_FromAfterTo_Throws()
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () => await store.ReadAsync(new MetricsQuery(Day1.AddDays(1), Day1), default))
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Read_RangeOverMaxDays_Throws()
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () =>
                await store.ReadAsync(new MetricsQuery(Day1, Day1.AddDays(MetricsLimits.MaxDays)), default)
            )
            .Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Read_ResultIsACopy()
    {
        var store = CreateStore();
        await store.AddAsync(Batch(Day1, 0, 0, ("/a", 1)), default);

        var first = await OneDayAsync(store, Day1);
        ((IDictionary<string, long>)first.PageViews)["/a"] = 99;
        var second = await OneDayAsync(store, Day1);

        _ = await Assert.That(second.PageViews["/a"]).IsEqualTo(1L);
    }

    [Test]
    public async Task Add_EmptyBatch_IsAccepted()
    {
        var store = CreateStore();

        await store.AddAsync(Batch(Day1), default);
        var report = await store.ReadAsync(new MetricsQuery(Day1, Day1), default);

        _ = await Assert.That(report.Days.Sum(d => d.Searches)).IsEqualTo(0L);
    }

    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    public async Task Add_NonPositivePageViewDelta_ThrowsAndChangesNothing(long delta)
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () => await store.AddAsync(Batch(Day1, 1, 0, ("/ok", 1), ("/bad", delta)), default))
            .Throws<ArgumentException>();

        var days = (await store.ReadAsync(new MetricsQuery(Day1, Day1), default)).Days;
        _ = await Assert.That(days.Sum(d => d.Searches)).IsEqualTo(0L);
        _ = await Assert.That(days.Sum(d => d.PageViews.Count)).IsEqualTo(0);
    }

    [Test]
    public async Task Add_NegativeSearchCounts_Throw()
    {
        var store = CreateStore();

        _ = await Assert.That(async () => await store.AddAsync(Batch(Day1, -1), default)).Throws<ArgumentException>();
        _ = await Assert
            .That(async () => await store.AddAsync(Batch(Day1, 1, -1), default))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Add_MoreSearchesWithoutResultsThanSearches_Throws()
    {
        var store = CreateStore();

        _ = await Assert.That(async () => await store.AddAsync(Batch(Day1, 1, 2), default)).Throws<ArgumentException>();
        await store.AddAsync(Batch(Day1, 2, 2), default);
    }

    [Test]
    [Arguments("")]
    [Arguments("/a\nb")]
    [Arguments("/a\0b")]
    [Arguments("/a\tb")]
    [Arguments(MetricsLimits.CollectiveKey)]
    public async Task Add_InvalidKey_Throws(string key)
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () => await store.AddAsync(Batch(Day1, 0, 0, (key, 1)), default))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Add_KeyOverMaxLength_Throws_AtMaxLength_IsAccepted()
    {
        var store = CreateStore();
        var longest = "/" + new string('a', MetricsLimits.MaxKeyLength - 1);

        await store.AddAsync(Batch(Day1, 0, 0, (longest, 1)), default);
        _ = await Assert
            .That(async () => await store.AddAsync(Batch(Day1, 0, 0, (longest + "a", 1)), default))
            .Throws<ArgumentException>();
        _ = await Assert.That((await OneDayAsync(store, Day1)).PageViews[longest]).IsEqualTo(1L);
    }

    [Test]
    public async Task Add_NullPageViews_Throws()
    {
        var store = CreateStore();

        _ = await Assert
            .That(async () => await store.AddAsync(new MetricsBatch(Day1, null!, 0, 0), default))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Add_KeysAreCaseSensitive()
    {
        var store = CreateStore();
        await store.AddAsync(Batch(Day1, 0, 0, ("/A", 1), ("/a", 2)), default);

        var day = await OneDayAsync(store, Day1);

        _ = await Assert.That(day.PageViews["/A"]).IsEqualTo(1L);
        _ = await Assert.That(day.PageViews["/a"]).IsEqualTo(2L);
    }

    [Test]
    public async Task Add_BeyondMaxKeysPerDay_AddsTheExcessToTheCollectiveRow()
    {
        var store = CreateStore();
        var first = Enumerable.Range(0, MetricsLimits.MaxKeysPerDay).Select(i => ($"/p{i:D5}", 1L)).ToArray();
        await store.AddAsync(Batch(Day1, 0, 0, first), default);

        await store.AddAsync(Batch(Day1, 0, 0, ("/new1", 2), ("/new2", 3), ("/p00000", 4)), default);
        var day = await OneDayAsync(store, Day1);

        _ = await Assert.That(day.PageViews.Count).IsEqualTo(MetricsLimits.MaxKeysPerDay + 1);
        _ = await Assert.That(day.PageViews[MetricsLimits.CollectiveKey]).IsEqualTo(5L);
        _ = await Assert.That(day.PageViews["/p00000"]).IsEqualTo(5L);
        _ = await Assert.That(day.PageViews.ContainsKey("/new1")).IsFalse();
        _ = await Assert.That(day.PageViews.Values.Sum()).IsEqualTo(MetricsLimits.MaxKeysPerDay + 2L + 3L + 4L);
    }

    [Test]
    public async Task Add_MoreKeysThanTheLimitInOneBatch_KeepsTheTotal()
    {
        var store = CreateStore();
        var views = Enumerable.Range(0, MetricsLimits.MaxKeysPerDay + 10).Select(i => ($"/p{i:D5}", 1L)).ToArray();
        await store.AddAsync(Batch(Day1, 0, 0, views), default);

        var day = await OneDayAsync(store, Day1);

        _ = await Assert.That(day.PageViews.Values.Sum()).IsEqualTo(MetricsLimits.MaxKeysPerDay + 10L);
        _ = await Assert.That(day.PageViews[MetricsLimits.CollectiveKey]).IsEqualTo(10L);
        _ = await Assert.That(day.PageViews.ContainsKey("/p00000")).IsTrue();
        _ = await Assert.That(day.PageViews.ContainsKey($"/p{MetricsLimits.MaxKeysPerDay + 9:D5}")).IsFalse();
    }

    [Test]
    public async Task Add_CounterOverflow_SaturatesAtMaxValue()
    {
        var store = CreateStore();
        await store.AddAsync(Batch(Day1, long.MaxValue - 1, long.MaxValue - 1, ("/a", long.MaxValue - 1)), default);

        await store.AddAsync(Batch(Day1, 5, 5, ("/a", 5)), default);
        var day = await OneDayAsync(store, Day1);

        _ = await Assert.That(day.PageViews["/a"]).IsEqualTo(long.MaxValue);
        _ = await Assert.That(day.Searches).IsEqualTo(long.MaxValue);
        _ = await Assert.That(day.SearchesWithoutResults).IsEqualTo(long.MaxValue);
    }

    [Test]
    public async Task Add_IsCommutative()
    {
        var batches = Enumerable
            .Range(0, 20)
            .Select(i => Batch(Day1.AddDays(i % 3), i, i / 2, ($"/p{i % 4}", i + 1), ($"/q{i % 5}", 2)))
            .ToList();
        var forward = CreateStore();
        var backward = CreateStore();

        foreach (var batch in batches)
        {
            await forward.AddAsync(batch, default);
        }

        foreach (var batch in Enumerable.Reverse(batches))
        {
            await backward.AddAsync(batch, default);
        }

        var query = new MetricsQuery(Day1, Day1.AddDays(5));
        var a = (await forward.ReadAsync(query, default)).Days;
        var b = (await backward.ReadAsync(query, default)).Days;

        _ = await Assert.That(b.Count).IsEqualTo(a.Count);
        for (var i = 0; i < a.Count; i++)
        {
            _ = await Assert.That(b[i].Day).IsEqualTo(a[i].Day);
            _ = await Assert.That(b[i].Searches).IsEqualTo(a[i].Searches);
            _ = await Assert.That(b[i].SearchesWithoutResults).IsEqualTo(a[i].SearchesWithoutResults);
            _ = await Assert
                .That(b[i].PageViews.OrderBy(p => p.Key, StringComparer.Ordinal).ToList())
                .IsEquivalentTo(a[i].PageViews.OrderBy(p => p.Key, StringComparer.Ordinal).ToList());
        }
    }

    [Test]
    public async Task Add_InParallel_SumsExactly()
    {
        var store = CreateStore();

        await Parallel.ForEachAsync(
            Enumerable.Range(0, 2000),
            new ParallelOptions { MaxDegreeOfParallelism = 16 },
            async (i, _) => await store.AddAsync(Batch(Day1, 2, 1, ("/a", 1), ($"/k{i % 10}", 2)), default)
        );
        var day = await OneDayAsync(store, Day1);

        _ = await Assert.That(day.PageViews["/a"]).IsEqualTo(2000L);
        _ = await Assert
            .That(day.PageViews.Where(p => p.Key.StartsWith("/k", StringComparison.Ordinal)).Sum(p => p.Value))
            .IsEqualTo(4000L);
        _ = await Assert.That(day.Searches).IsEqualTo(4000L);
        _ = await Assert.That(day.SearchesWithoutResults).IsEqualTo(2000L);
    }

    [Test]
    public async Task NullArguments_Throw()
    {
        var store = CreateStore();

        _ = await Assert.That(async () => await store.AddAsync(null!, default)).Throws<ArgumentNullException>();
        _ = await Assert.That(async () => await store.ReadAsync(null!, default)).Throws<ArgumentNullException>();
    }

    [Test]
    public async Task CanceledToken_Throws()
    {
        var store = CreateStore();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert
            .That(async () => await store.AddAsync(Batch(Day1, 1), cts.Token))
            .Throws<OperationCanceledException>();
        _ = await Assert
            .That(async () => await store.ReadAsync(new MetricsQuery(Day1, Day1), cts.Token))
            .Throws<OperationCanceledException>();
    }
}
