namespace NetEvolve.ForgeCMS.Tests.Unit.Search;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Routing;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Search;
using NetEvolve.ForgeCMS.Tests.Unit.Plugins;

public sealed class SearchIndexerTests : IAsyncDisposable
{
    private static readonly DateTimeOffset Start = new(2027, 3, 1, 8, 0, 0, TimeSpan.Zero);

    private readonly RetryClock _time = new(Start);
    private readonly ListLoggerProvider _logs = new();
    private readonly SearchSink _sink = new();
    private readonly LoggerFactory _loggers;
    private readonly FlakyIndex _index = new(new InvertedSearchIndex());
    private readonly IContentRouteIndex _routes;
    private readonly FakeSite _site;
    private SearchIndexHandler _handler = null!;
    private SearchIndexer _indexer = null!;
    private ServiceProvider? _provider;
    private readonly List<(int Documents, bool Succeeded)> _builds = [];
    private bool _started;

    public SearchIndexerTests()
    {
        (_routes, _site) = FakeSite.Create();
        _loggers = new LoggerFactory([_logs]);
    }

    public async ValueTask DisposeAsync()
    {
        if (_started)
        {
            await _indexer.StopAsync(CancellationToken.None);
            _indexer.Dispose();
        }

        if (_provider is not null)
        {
            await _provider.DisposeAsync();
        }

        _loggers.Dispose();
        _logs.Dispose();
    }

    private sealed class Observer(List<(int Documents, bool Succeeded)> builds) : ISearchIndexObserver
    {
        public void BuildFinished(int documents, TimeSpan duration, bool succeeded)
        {
            lock (builds)
            {
                builds.Add((documents, succeeded));
            }
        }

        public void ItemsApplied(int count) { }
    }

    private static FakeItem Item(string name, string body = "", string collection = "posts") =>
        new()
        {
            Path = $"{collection}/{name}.md",
            Body = body,
            Collection = collection,
        };

    private Task StartAsync(CancellationToken ct, bool withRoutes = true)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection();
        _ = services
            .AddSingleton<ISiteConfigurationProvider>(
                new FakeSiteConfiguration(
                    new SiteConfiguration(
                        "Test",
                        new Uri("https://example.test/"),
                        [new CollectionDefinition("posts", "posts", new UrlPattern("/{slug}"), null, "PostLayout")]
                    )
                )
            )
            .AddSingleton<IContentDiagnosticsSink>(_sink);
        if (withRoutes)
        {
            _ = services.AddSingleton(_routes).AddSingleton(_site.Store);
        }

        _provider = services.BuildServiceProvider();
        _indexer = new SearchIndexer(
            _provider.GetRequiredService<IServiceScopeFactory>(),
            _index,
            _time,
            [new Observer(_builds)],
            _loggers.CreateLogger<SearchIndexer>()
        );
        _handler = new SearchIndexHandler(_indexer);
        _started = true;
        return _indexer.StartAsync(CancellationToken.None);
    }

    private async ValueTask<SearchResult> Ask(string text, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = SearchQuery.TryCreate(text, 1, SearchLimits.MaxPageSize, out var query, out _);
        return await _index.SearchAsync(query!, ct);
    }

    private async ValueTask<string[]> Paths(string text, CancellationToken ct) =>
        [.. (await Ask(text, ct)).Hits.Select(h => h.Path.Value)];

    private static async Task UntilAsync(Func<ValueTask<bool>> condition, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Only ends a test whose condition never holds; it is no time budget. A build of the maximum number of documents
        // takes seconds alone and far longer on a busy machine.
        var deadline = DateTime.UtcNow.AddMinutes(5);
        while (!await condition())
        {
            _ = await Assert.That(DateTime.UtcNow < deadline).IsTrue();
            await Task.Delay(10, ct);
        }
    }

    private Task ReadyAsync(CancellationToken ct) =>
        UntilAsync(async () => (await Ask("x", ct)).State == SearchIndexState.Ready, ct);

    private Task ChangedAsync(string path, ChangeKind kind, CancellationToken ct) =>
        _handler.HandleAsync(
            new ContentChanged
            {
                ContentId = ContentId.New(),
                Path = new ContentPath(path),
                Kind = kind,
            },
            ct
        );

    private int ErrorLogs => _logs.Entries.Count(e => e.Level == LogLevel.Error);

    [Test]
    public async Task Index_IsBuilding_UntilTheFirstBuildHasCompleted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        using var release = new SemaphoreSlim(0);
        _site.BeforeListing = token => release.WaitAsync(token);

        await StartAsync(ct);
        await UntilAsync(() => ValueTask.FromResult(_site.Listings > 0), ct);

        _ = await Assert.That((await Ask("alpha", ct)).State).IsEqualTo(SearchIndexState.Building);
        _ = await Assert.That(await Paths("alpha", ct)).IsEmpty();

        _ = release.Release();
        await ReadyAsync(ct);

        _ = await Assert.That(await Paths("alpha", ct)).IsEquivalentTo(["posts/a.md"]);
    }

    [Test]
    public async Task Build_IndexesOnlyPublishedPubliclyRoutableDefaultLanguageItems(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("pub", "visibleword"));
        _ = _site.Put(Item("draft", "visibleword")).Draft = true;
        _ = _site.Put(Item("scheduled", "visibleword")).Hidden = true; // scheduled, in review or unpublished: hidden by the route index
        _ = _site.Put(
            new FakeItem
            {
                Path = "posts/de.md",
                Body = "visibleword",
                Language = "de",
            }
        );
        _ = _site.Put(Item("unconfigured", "visibleword", collection: "misc"));
        // Two files claim the same address: the route index serves one, the other is not publicly routable.
        _ = _site.Put(Item("dup", "visibleword", collection: "posts"));
        _ = _site.Put(new FakeItem { Path = "posts/sub/dup.md", Body = "visibleword" });
        _site.Touch();

        await StartAsync(ct);
        await ReadyAsync(ct);

        var found = await Paths("visibleword", ct);
        _ = await Assert.That(found).IsEquivalentTo(["posts/pub.md", "posts/dup.md"]);
    }

    [Test]
    public async Task StartPage_IsIndexed_EvenOutsideACollection(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("home", "welcomeword", collection: "root"));
        _site.StartPage = "root/home.md";

        await StartAsync(ct);
        await ReadyAsync(ct);

        _ = await Assert.That(await Paths("welcomeword", ct)).IsEquivalentTo(["root/home.md"]);
    }

    [Test]
    public async Task Document_CarriesTitleTagsDateAndPlainTextBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = Item("a", "# Heading\n\nSome `inlinecode` and\n\n```js\nfencedcode\n```\n");
        item.Title = "Tropical fish";
        item.Tags = ["Marine", "reef"];
        _ = _site.Put(item);

        await StartAsync(ct);
        await ReadyAsync(ct);

        var hit = (await Ask("tropical", ct)).Hits.Single();
        _ = await Assert.That(hit.Date).IsEqualTo(new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));
        _ = await Assert.That(await Paths("marine", ct)).IsEquivalentTo(["posts/a.md"]);
        _ = await Assert.That(await Paths("inlinecode", ct)).IsEquivalentTo(["posts/a.md"]);
        _ = await Assert.That(await Paths("fencedcode", ct)).IsEquivalentTo(["posts/a.md"]);
        _ = await Assert.That(await Paths("js", ct)).IsEmpty();
    }

    [Test]
    public async Task ChangedItem_IsSearchableWithItsNewContent_AfterTheEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = _site.Put(Item("a", "oldword"));
        await StartAsync(ct);
        await ReadyAsync(ct);

        item.Body = "freshword";
        await ChangedAsync("posts/a.md", ChangeKind.Updated, ct);

        await UntilAsync(async () => (await Paths("freshword", ct)).Length == 1, ct);
        _ = await Assert.That(await Paths("oldword", ct)).IsEmpty();
    }

    [Test]
    public async Task NewItem_IsFound_AfterTheCreatedEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await StartAsync(ct);
        await ReadyAsync(ct);

        _ = _site.Put(Item("b", "newcomer"));
        await ChangedAsync("posts/b.md", ChangeKind.Created, ct);

        await UntilAsync(async () => (await Paths("newcomer", ct)).Length == 1, ct);
    }

    [Test]
    public async Task DeletedItem_IsRemoved_AfterTheEvent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "goneword"));
        await StartAsync(ct);
        await ReadyAsync(ct);

        _site.Delete("posts/a.md");
        await ChangedAsync("posts/a.md", ChangeKind.Deleted, ct);

        await UntilAsync(async () => (await Paths("goneword", ct)).Length == 0, ct);
    }

    [Test]
    public async Task PublishAndUnpublish_AddAndRemoveTheItem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = _site.Put(Item("a", "toggleword"));
        item.Hidden = true; // not yet published, or scheduled for the future
        _site.Touch();
        await StartAsync(ct);
        await ReadyAsync(ct);
        _ = await Assert.That(await Paths("toggleword", ct)).IsEmpty();

        item.Hidden = false; // published, or the scheduled instant is reached (the scheduler raises the same event)
        _site.Touch();
        await ChangedAsync("posts/a.md", ChangeKind.Updated, ct);
        await UntilAsync(async () => (await Paths("toggleword", ct)).Length == 1, ct);

        item.Hidden = true; // unpublished
        _site.Touch();
        await ChangedAsync("posts/a.md", ChangeKind.Updated, ct);
        await UntilAsync(async () => (await Paths("toggleword", ct)).Length == 0, ct);
    }

    [Test]
    public async Task Cascade_AddedAndRemoved_HidesAndShowsTheOtherPagesOfTheSection(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var first = _site.Put(Item("sec/a", "sectionword"));
        var second = _site.Put(Item("sec/b", "sectionword"));
        _ = _site.Put(Item("other", "sectionword"));
        await StartAsync(ct);
        await ReadyAsync(ct);

        // cascade: {draft: true} added to the section file: only that file raises an event.
        first.Hidden = second.Hidden = true;
        _site.Touch();
        await ChangedAsync("posts/sec/_index.md", ChangeKind.Updated, ct);

        await UntilAsync(async () => (await Ask("sectionword", ct)).TotalCount == 1, ct);
        _ = await Assert.That(await Paths("sectionword", ct)).IsEquivalentTo(["posts/other.md"]);

        first.Hidden = second.Hidden = false;
        _site.Touch();
        await ChangedAsync("posts/sec/_index.md", ChangeKind.Updated, ct);

        await UntilAsync(async () => (await Ask("sectionword", ct)).TotalCount == 3, ct);
    }

    [Test]
    public async Task ResolvedAddressConflict_MakesTheOtherFileSearchable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("dup", "winnerword"));
        _ = _site.Put(new FakeItem { Path = "posts/sub/dup.md", Body = "loserword" });
        await StartAsync(ct);
        await ReadyAsync(ct);
        _ = await Assert.That(await Paths("loserword", ct)).IsEmpty();

        _site.Delete("posts/dup.md");
        await ChangedAsync("posts/dup.md", ChangeKind.Deleted, ct);

        await UntilAsync(async () => (await Paths("loserword", ct)).Length == 1, ct);
        _ = await Assert.That(await Paths("winnerword", ct)).IsEmpty();
    }

    [Test]
    public async Task EventsDuringABuild_AreNotLost(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        _index.Gate = new SemaphoreSlim(0);
        await StartAsync(ct);
        await UntilAsync(() => ValueTask.FromResult(_index.ReplaceCalls == 1), ct);

        // The build has read its documents and waits; this change happens after that.
        _ = _site.Put(Item("late", "lateword"));
        await ChangedAsync("posts/late.md", ChangeKind.Created, ct);
        _ = _index.Gate.Release();

        await UntilAsync(async () => (await Paths("lateword", ct)).Length == 1, ct);
        _ = await Assert.That(await Paths("alpha", ct)).IsEquivalentTo(["posts/a.md"]);
    }

    [Test]
    public async Task ConfigurationChange_CancelsARunningBuild_AndStartsANewOne(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        var first = true;
        _site.BeforeListing = async token =>
        {
            if (first)
            {
                first = false;
                await Task.Delay(Timeout.Infinite, token);
            }
        };
        await StartAsync(ct);
        await UntilAsync(() => ValueTask.FromResult(_site.Listings == 1), ct);

        await _handler.HandleAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);

        await ReadyAsync(ct);
        _ = await Assert.That(_site.Listings).IsEqualTo(2);
        _ = await Assert.That(await Paths("alpha", ct)).IsEquivalentTo(["posts/a.md"]);
        _ = await Assert.That(ErrorLogs).IsEqualTo(0);
    }

    [Test]
    public async Task Shutdown_DuringABuild_IsNotAnError(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        _site.BeforeListing = token => Task.Delay(Timeout.Infinite, token);
        await StartAsync(ct);
        await UntilAsync(() => ValueTask.FromResult(_site.Listings == 1), ct);

        await _indexer.StopAsync(CancellationToken.None);

        _ = await Assert.That(ErrorLogs).IsEqualTo(0);
        _ = await Assert.That(_logs.Entries.Any(e => e.Level >= LogLevel.Warning)).IsFalse();
    }

    [Test]
    public async Task FailedBuild_RetriesAfter30Seconds_ThenEvery5Minutes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        _site.FailListing = true;
        await StartAsync(ct);
        await UntilAsync(() => ValueTask.FromResult(ErrorLogs == 1), ct);
        await _time.WaitForTimersAsync(1, ct);
        _ = await Assert.That((await Ask("alpha", ct)).State).IsEqualTo(SearchIndexState.Building);

        _time.Advance(TimeSpan.FromSeconds(29));
        _ = await Assert.That(_time.Fired).IsEqualTo(0);
        _ = await Assert.That(_site.Listings).IsEqualTo(1);

        _time.Advance(TimeSpan.FromSeconds(1));
        await UntilAsync(() => ValueTask.FromResult(ErrorLogs == 2), ct);
        await _time.WaitForTimersAsync(2, ct);

        _time.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(59));
        _ = await Assert.That(_time.Fired).IsEqualTo(1);
        _ = await Assert.That(_site.Listings).IsEqualTo(2);

        _time.Advance(TimeSpan.FromSeconds(1));
        await UntilAsync(() => ValueTask.FromResult(ErrorLogs == 3), ct);
        await _time.WaitForTimersAsync(3, ct);

        // The next retry is again 5 minutes later and succeeds when the fault is gone.
        _site.FailListing = false;
        _time.Advance(TimeSpan.FromMinutes(5));
        await ReadyAsync(ct);
        // The index is ready before the observer is told: wait for the fourth build before looking at the reports.
        await UntilAsync(() => ValueTask.FromResult(_builds.Count == 4), ct);
        _ = await Assert.That(await Paths("alpha", ct)).IsEquivalentTo(["posts/a.md"]);
        _ = await Assert.That(_builds.Count(b => !b.Succeeded)).IsEqualTo(3);
        _ = await Assert.That(_builds.Last()).IsEqualTo((1, true));
    }

    [Test]
    public async Task FailedBuild_KeepsTheExistingState(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        await StartAsync(ct);
        await ReadyAsync(ct);

        _site.FailListing = true;
        await _handler.HandleAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);
        await UntilAsync(() => ValueTask.FromResult(ErrorLogs == 1), ct);

        _ = await Assert.That((await Ask("alpha", ct)).State).IsEqualTo(SearchIndexState.Ready);
        _ = await Assert.That(await Paths("alpha", ct)).IsEquivalentTo(["posts/a.md"]);
    }

    [Test]
    public async Task FailingIndexReplacement_IsAFailedBuild_AndRetried(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        _index.FailNext = 1;
        await StartAsync(ct);
        await UntilAsync(() => ValueTask.FromResult(ErrorLogs == 1), ct);
        await _time.WaitForTimersAsync(1, ct);

        _time.Advance(TimeSpan.FromSeconds(30));

        await ReadyAsync(ct);
        _ = await Assert.That(await Paths("alpha", ct)).IsEquivalentTo(["posts/a.md"]);
    }

    [Test]
    public async Task BrokenItem_IsSkippedWithADiagnostic_AndClearedWhenIndexedAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var broken = _site.Put(Item("broken", "brokenword"));
        broken.Broken = true;
        _ = _site.Put(Item("fine", "fineword"));

        await StartAsync(ct);
        await ReadyAsync(ct);
        await UntilAsync(() => ValueTask.FromResult(_sink.Entries.Count == 1), ct);

        _ = await Assert.That(await Paths("fineword", ct)).IsEquivalentTo(["posts/fine.md"]);
        var entry = _sink.Entries.Single();
        _ = await Assert.That(entry.Code).IsEqualTo(ContentDiagnosticCodes.SearchIndexingFailed);
        _ = await Assert.That(entry.SourcePath).IsEqualTo("posts/broken.md");
        _ = await Assert.That(entry.Arguments.Values["file"]).IsEqualTo("posts/broken.md");
        _ = await Assert.That(ErrorLogs).IsEqualTo(0);

        broken.Broken = false;
        await ChangedAsync("posts/broken.md", ChangeKind.Updated, ct);

        await UntilAsync(async () => (await Paths("brokenword", ct)).Length == 1, ct);
        await UntilAsync(() => ValueTask.FromResult(_sink.Entries.Count == 0), ct);
    }

    [Test]
    public async Task BrokenItem_AfterAnUpdate_IsNotSearchable_AndClearedWhenRemoved(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = _site.Put(Item("a", "stableword"));
        await StartAsync(ct);
        await ReadyAsync(ct);

        item.Broken = true;
        await ChangedAsync("posts/a.md", ChangeKind.Updated, ct);
        await UntilAsync(() => ValueTask.FromResult(_sink.Entries.Count == 1), ct);
        _ = await Assert.That(await Paths("stableword", ct)).IsEmpty();

        _site.Delete("posts/a.md");
        await ChangedAsync("posts/a.md", ChangeKind.Deleted, ct);
        await UntilAsync(() => ValueTask.FromResult(_sink.Entries.Count == 0), ct);
    }

    [Test]
    public async Task ExceedingLimits_CutsTheText_AndReportsEachLimitWithTheFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = Item("big", new string('x', 10) + " " + new string('y', SearchLimits.MaxBodyLength) + " tailword");
        item.Title = "titlestart " + new string('t', SearchLimits.MaxTitleLength) + " titletail";
        item.Tags = [.. Enumerable.Range(0, SearchLimits.MaxTags + 1).Select(i => $"tag{i}")];
        item.Tags[0] = "longtag" + new string('g', SearchLimits.MaxTagLength);
        _ = _site.Put(item);

        await StartAsync(ct);
        await ReadyAsync(ct);

        _ = await Assert.That(await Paths("titlestart", ct)).IsEquivalentTo(["posts/big.md"]);
        _ = await Assert.That(await Paths("titletail", ct)).IsEmpty();
        _ = await Assert.That(await Paths("tailword", ct)).IsEmpty();
        _ = await Assert.That(await Paths($"tag{SearchLimits.MaxTags}", ct)).IsEmpty();
        _ = await Assert.That(await Paths("tag1", ct)).IsEquivalentTo(["posts/big.md"]);
        await UntilAsync(() => ValueTask.FromResult(_sink.Entries.Count == 4), ct);
        var entries = _sink.Entries;
        _ = await Assert.That(entries.All(e => e.Code == ContentDiagnosticCodes.SearchLimitExceeded)).IsTrue();
        _ = await Assert.That(entries.All(e => e.SourcePath == "posts/big.md")).IsTrue();
        _ = await Assert
            .That(entries.Select(e => e.Arguments.Values["kind"]))
            .IsEquivalentTo(["title", "tag", "tags", "body"]);
        _ = await Assert.That(entries.All(e => e.Arguments.Values["file"] == "posts/big.md")).IsTrue();
        // No search text in an entry.
        _ = await Assert
            .That(
                entries.Any(e =>
                    e.Message.Contains("titlestart", StringComparison.Ordinal)
                    || e.Message.Contains("tailword", StringComparison.Ordinal)
                )
            )
            .IsFalse();
    }

    [Test]
    public async Task LimitEntry_Disappears_WhenTheItemIsWithinTheLimitsAgain(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var item = _site.Put(Item("big", new string('y', SearchLimits.MaxBodyLength + 10)));
        await StartAsync(ct);
        await ReadyAsync(ct);
        await UntilAsync(() => ValueTask.FromResult(_sink.Entries.Count == 1), ct);

        item.Body = "short";
        await ChangedAsync("posts/big.md", ChangeKind.Updated, ct);

        await UntilAsync(() => ValueTask.FromResult(_sink.Entries.Count == 0), ct);
    }

    [Test]
    public async Task MoreThanTheMaximumOfDocuments_AreDropped_WithADiagnosticPerFile(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        for (var i = 0; i < SearchLimits.MaxDocuments + 2; i++)
        {
            _ = _site.Put(Item($"n{i:D6}", "common"));
        }

        await StartAsync(ct);
        await ReadyAsync(ct);

        await UntilAsync(() => ValueTask.FromResult(_sink.Entries.Count == 2), ct);
        var entries = _sink.Entries;
        _ = await Assert.That(entries.All(e => e.Code == ContentDiagnosticCodes.SearchLimitExceeded)).IsTrue();
        _ = await Assert
            .That(entries.Select(e => e.SourcePath))
            .IsEquivalentTo([
                $"posts/n{SearchLimits.MaxDocuments:D6}.md",
                $"posts/n{SearchLimits.MaxDocuments + 1:D6}.md",
            ]);
        _ = await Assert.That((await Ask("common", ct)).TotalCount).IsEqualTo(SearchLimits.MaxCandidates);

        // A further item is not added to the full index, an existing one is still replaced.
        _ = _site.Put(Item("zzz", "extraword"));
        _site.Find("posts/n000000.md")!.Body = "replacedword";
        await ChangedAsync("posts/zzz.md", ChangeKind.Created, ct);
        await ChangedAsync("posts/n000000.md", ChangeKind.Updated, ct);

        // The two changes are applied in no fixed order: wait for both before asserting what either of them did.
        await UntilAsync(async () => (await Paths("replacedword", ct)).Length == 1, ct);
        await UntilAsync(() => ValueTask.FromResult(_sink.Entries.Any(e => e.SourcePath == "posts/zzz.md")), ct);
        _ = await Assert.That(await Paths("extraword", ct)).IsEmpty();
        _ = await Assert.That(_sink.Entries.Any(e => e.SourcePath == "posts/zzz.md")).IsTrue();
    }

    [Test]
    public async Task ManyChangedPaths_FallBackToOneRebuild(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        await StartAsync(ct);
        await ReadyAsync(ct);
        var listings = _site.Listings;
        _index.Gate = new SemaphoreSlim(0);

        // Block the loop inside a rebuild so that the events pile up, then see that one rebuild follows.
        await _handler.HandleAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);
        await UntilAsync(() => ValueTask.FromResult(_index.ReplaceCalls == 2), ct);
        for (var i = 0; i < 1500; i++)
        {
            await ChangedAsync($"posts/p{i}.md", ChangeKind.Created, ct);
        }

        _ = _index.Gate.Release();

        await UntilAsync(() => ValueTask.FromResult(_site.Listings >= listings + 2), ct);
    }

    [Test]
    public async Task WithoutARouteIndex_NothingHappens_AndTheIndexStaysBuilding(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await StartAsync(ct, withRoutes: false);
        await Task.Delay(200, ct);

        _ = await Assert.That((await Ask("x", ct)).State).IsEqualTo(SearchIndexState.Building);
        _ = await Assert.That(ErrorLogs).IsEqualTo(0);
    }

    [Test]
    public async Task Observer_IsToldAboutTheBuild(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        await StartAsync(ct);
        await ReadyAsync(ct);

        await UntilAsync(() => ValueTask.FromResult(_builds.Count == 1), ct);
        _ = await Assert.That(_builds[0]).IsEqualTo((1, true));
    }

    [Test]
    public async Task Observer_IsNotToldAboutACancelledBuild(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _ = _site.Put(Item("a", "alpha"));
        _index.Gate = new SemaphoreSlim(0);
        await StartAsync(ct);
        await UntilAsync(() => ValueTask.FromResult(_index.ReplaceCalls == 1), ct);

        // A configuration change cancels the build that waits inside the index; the build it asked for follows.
        await _handler.HandleAsync(new SiteConfigurationChanged { Kind = ChangeKind.Updated }, ct);
        await UntilAsync(() => ValueTask.FromResult(_index.ReplaceCalls == 2), ct);
        _ = _index.Gate.Release();
        await ReadyAsync(ct);

        await UntilAsync(() => ValueTask.FromResult(_builds.Count == 1), ct);
        _ = await Assert.That(_builds[0]).IsEqualTo((1, true));
    }
}
