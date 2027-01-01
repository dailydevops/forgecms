namespace NetEvolve.ForgeCMS.Tests.Unit.Import;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Import;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Migration;

public sealed class ImportServiceTests
{
    private static ImportService Create(IContentStore store, params FakeImporter[] importers) =>
        new(store, importers, ImportValidators.Default);

    private static ValueTask<ImportReport> RunAsync(
        ImportService service,
        bool dryRun,
        CancellationToken ct,
        string name = "site.zip",
        IReadOnlyDictionary<string, string>? options = null,
        IProgress<ImportProgress>? progress = null
    ) => service.RunAsync("fake", new MemoryStream([1, 2, 3]), name, options, dryRun, progress, ct);

    [Test]
    public async Task DryRun_ChangesNothing_AndListsEveryItemAndProblem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var inner = new InMemoryContentStore();
        _ = await inner.SaveAsync(FakeImporter.Item("docs/existing.md", "Old"), null, ct);
        var store = new CountingContentStore(inner);
        var importer = new FakeImporter();
        importer.Items.AddRange([
            FakeImporter.Item("docs/new.md"),
            FakeImporter.Item("docs/existing.md", "New"),
            FakeImporter.Item("docs/new.md", "Again"),
        ]);

        var report = await RunAsync(Create(store, importer), dryRun: true, ct);

        _ = await Assert.That(store.Writes).IsEqualTo(0);
        _ = await Assert.That(await inner.GetAsync(new ContentPath("docs/new.md"), ct)).IsNull();
        _ = await Assert.That(report.DryRun).IsTrue();
        _ = await Assert
            .That(report.Items.Select(i => (i.Path, i.Status)).ToArray())
            .IsEquivalentTo([
                ("docs/new.md", ImportItemStatus.Created),
                ("docs/existing.md", ImportItemStatus.Skipped),
                ("docs/new.md", ImportItemStatus.Skipped),
                ("broken.md", ImportItemStatus.Failed),
            ]);
        _ = await Assert.That(report.Problems.Count).IsEqualTo(4);
        _ = await Assert.That(report.Created).IsEqualTo(1);
        _ = await Assert.That(report.Skipped).IsEqualTo(2);
        _ = await Assert.That(report.Failed).IsEqualTo(1);
        _ = await Assert.That(report.Updated).IsEqualTo(0);
    }

    [Test]
    public async Task DryRun_AndRealRun_ReportTheSame(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var importer = new FakeImporter();
        importer.Items.AddRange([FakeImporter.Item("docs/a.md"), FakeImporter.Item("docs/b.md")]);

        var dry = await RunAsync(Create(new InMemoryContentStore(), importer), true, ct);
        var real = await RunAsync(Create(new InMemoryContentStore(), importer), false, ct);

        _ = await Assert.That(real.DryRun).IsFalse();
        _ = await Assert.That(real.Items.ToArray()).IsEquivalentTo(dry.Items.ToArray());
        _ = await Assert.That(real.Problems.ToArray()).IsEquivalentTo(dry.Problems.ToArray());
    }

    [Test]
    public async Task RealRun_WritesNewItems_AndNeverOverwrites(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var inner = new InMemoryContentStore();
        _ = await inner.SaveAsync(FakeImporter.Item("docs/existing.md", "Old"), null, ct);
        _ = await inner.SaveAsync(FakeImporter.Item("docs/same.md", "Same"), null, ct);
        var importer = new FakeImporter();
        importer.Items.AddRange([
            FakeImporter.Item("docs/new.md"),
            FakeImporter.Item("docs/existing.md", "New"),
            FakeImporter.Item("docs/same.md", "Same"),
        ]);

        var report = await RunAsync(Create(inner, importer), dryRun: false, ct);

        _ = await Assert.That((await inner.GetAsync(new ContentPath("docs/new.md"), ct))!.Body).IsEqualTo("Body");
        _ = await Assert.That((await inner.GetAsync(new ContentPath("docs/existing.md"), ct))!.Body).IsEqualTo("Old");
        _ = await Assert.That(report.Created).IsEqualTo(1);
        // The differing item is a warning; the identical one is skipped silently.
        _ = await Assert
            .That(
                report.Problems.Count(p => p.Severity == ImportProblemSeverity.Warning && p.Path == "docs/existing.md")
            )
            .IsEqualTo(1);
        _ = await Assert.That(report.Problems.Any(p => p.Path == "docs/same.md")).IsFalse();
    }

    [Test]
    public async Task RealRun_StoreFailure_IsFailedWithoutDetail(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var store = new CountingContentStore(new InMemoryContentStore(), throwOnWrite: true);
        var importer = new FakeImporter();
        importer.Items.Add(FakeImporter.Item("docs/a.md"));

        var report = await RunAsync(Create(store, importer), dryRun: false, ct);

        _ = await Assert.That(report.Items[0].Status).IsEqualTo(ImportItemStatus.Failed);
        _ = await Assert
            .That(report.Problems.Any(p => p.Message.Contains("write", StringComparison.Ordinal)))
            .IsFalse();
    }

    [Test]
    public async Task RealRun_ConcurrentCreate_IsSkipped(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var importer = new FakeImporter();
        importer.Items.Add(FakeImporter.Item("docs/a.md"));

        var report = await RunAsync(Create(new ConflictingStore(), importer), dryRun: false, ct);

        _ = await Assert.That(report.Items[0].Status).IsEqualTo(ImportItemStatus.Skipped);
    }

    [Test]
    public async Task Progress_IsReportedPerItem(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var importer = new FakeImporter();
        importer.Items.AddRange([FakeImporter.Item("docs/a.md"), FakeImporter.Item("docs/b.md")]);
        var seen = new List<ImportProgress>();

        _ = await RunAsync(Create(new InMemoryContentStore(), importer), true, ct, progress: new Sync(seen));

        _ = await Assert
            .That(seen.Select(p => p.Path).ToArray())
            .IsEquivalentTo(["docs/a.md", "docs/b.md", "broken.md"]);
        _ = await Assert.That(seen[^1].Processed).IsEqualTo(3);
    }

    [Test]
    public async Task ImporterReturnValue_IsIgnored_TheSinkIsTheRecord(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var importer = new LyingImporter();

        var report = await importer.RunThroughAsync(new InMemoryContentStore(), ct);

        _ = await Assert.That(report.Items.Count).IsEqualTo(1);
    }

    [Test]
    public async Task Request_CarriesSourceNameOptionsAndDryRun(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var importer = new FakeImporter();
        var options = new Dictionary<string, string> { ["collection"] = "blog" };

        _ = await RunAsync(Create(new InMemoryContentStore(), importer), true, ct, "A.ZIP", options);

        var request = importer.Requests.Single();
        _ = await Assert.That(request.SourceName).IsEqualTo("A.ZIP");
        _ = await Assert.That(request.DryRun).IsTrue();
        _ = await Assert.That(request.Options["collection"]).IsEqualTo("blog");
    }

    [Test]
    public async Task Rejects_UnknownImporter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var service = Create(new InMemoryContentStore(), new FakeImporter());

        var ex = await Assert.ThrowsAsync<ImportRejectedException>(async () =>
            _ = await service.RunAsync("nope", new MemoryStream(), "a.zip", null, true, null, ct)
        );

        _ = await Assert.That(ex!.Reason).IsEqualTo(ImportRejectionReason.UnknownImporter);
    }

    [Test]
    [Arguments("a.exe")]
    [Arguments("a")]
    [Arguments("a.zip.exe")]
    [Arguments("../../etc/passwd")]
    public async Task Rejects_ExtensionNotAllowed(string name)
    {
        var service = Create(new InMemoryContentStore(), new FakeImporter());

        var ex = await Assert.ThrowsAsync<ImportRejectedException>(async () =>
            _ = await RunAsync(service, true, CancellationToken.None, name)
        );

        _ = await Assert.That(ex!.Reason).IsEqualTo(ImportRejectionReason.ExtensionNotAllowed);
    }

    [Test]
    public async Task Rejects_InvalidOptions()
    {
        var service = Create(new InMemoryContentStore(), new FakeImporter());
        var tooMany = Enumerable.Range(0, ImportService.MaxOptions + 1).ToDictionary(i => $"k{i}", _ => "v");
        IReadOnlyDictionary<string, string>[] bad =
        [
            tooMany,
            new Dictionary<string, string> { [string.Empty] = "v" },
            new Dictionary<string, string> { ["a b"] = "v" },
            new Dictionary<string, string> { [new string('k', ImportService.MaxKeyLength + 1)] = "v" },
            new Dictionary<string, string> { ["k"] = new string('v', ImportService.MaxValueLength + 1) },
            new Dictionary<string, string> { ["k"] = "a\nb" },
        ];

        foreach (var options in bad)
        {
            var ex = await Assert.ThrowsAsync<ImportRejectedException>(async () =>
                _ = await RunAsync(service, true, CancellationToken.None, options: options)
            );
            _ = await Assert.That(ex!.Reason).IsEqualTo(ImportRejectionReason.InvalidOptions);
        }
    }

    [Test]
    public async Task DuplicateImporterIds_Fail()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Task.FromResult(Create(new InMemoryContentStore(), new FakeImporter(), new FakeImporter()))
        );

        _ = await Assert.That(ex).IsNotNull();
    }

    [Test]
    public async Task Cancelled_ThrowsBeforeAnyWork()
    {
        var importer = new FakeImporter();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            _ = await RunAsync(Create(new InMemoryContentStore(), importer), true, cts.Token)
        );

        _ = await Assert.That(importer.Requests).IsEmpty();
    }

    [Test]
    public async Task AddForgeCms_RegistersTheService_EmptyWithoutImporters_AndWithAddImporter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection().AddLogging().AddSingleton<IContentStore>(new InMemoryContentStore());
        var builder = services.AddForgeCms();
        await using (var empty = services.BuildServiceProvider(true))
        {
            using var scope = empty.CreateScope();
            _ = await Assert.That(scope.ServiceProvider.GetRequiredService<IImportService>().GetImporters()).IsEmpty();
        }

        _ = builder.AddImporter<RegisteredImporter>().AddImporter<RegisteredImporter>();
        await using var provider = services.BuildServiceProvider(true);
        using var scope2 = provider.CreateScope();
        var importers = scope2.ServiceProvider.GetRequiredService<IImportService>().GetImporters();

        _ = await Assert.That(importers.Select(i => i.Id).ToArray()).IsEquivalentTo([new RegisteredImporter().Id]);
    }

    private sealed class LyingImporter : IContentImporter
    {
        public string Id => "fake";

        public string NameKey => "Lying";

        public IReadOnlyCollection<string> Extensions => [".zip"];

        public async ValueTask<ImportReport> ImportAsync(
            ImportRequest request,
            IProgress<ImportProgress>? progress,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            _ = await request.Sink.WriteAsync(FakeImporter.Item("docs/a.md"), ct);
            return new ImportReport(false, [], []);
        }

        public ValueTask<ImportReport> RunThroughAsync(IContentStore store, CancellationToken ct) =>
            new ImportService(store, [this], ImportValidators.Default).RunAsync(
                "fake",
                new MemoryStream(),
                "a.zip",
                null,
                true,
                null,
                ct
            );
    }

    private sealed class Sync(List<ImportProgress> seen) : IProgress<ImportProgress>
    {
        public void Report(ImportProgress value) => seen.Add(value);
    }

    private sealed class ConflictingStore : IContentStore
    {
        public ValueTask<ContentItem?> GetAsync(ContentPath path, CancellationToken ct) =>
            ValueTask.FromResult<ContentItem?>(null);

        public ValueTask<PagedResult<ContentItem>> QueryAsync(ContentQuery query, CancellationToken ct) =>
            throw new NotSupportedException();

        public ValueTask<ContentItem> SaveAsync(
            ContentItem item,
            ContentVersion? expectedVersion,
            CancellationToken ct
        ) => throw new ContentConflictException(item.Path);

        public ValueTask DeleteAsync(ContentPath path, ContentVersion expectedVersion, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
