namespace NetEvolve.ForgeCMS.Tests.Unit.Import;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Import;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Migration;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Contracts.Authorization;
using NetEvolve.ForgeCMS.Tests.Contracts.Content;
using NetEvolve.ForgeCMS.Tests.Unit.Messaging;
using NetEvolve.ForgeCMS.Variants;
using NetEvolve.Pulse.Extensibility;

public sealed class ImportChangeEventTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

    private sealed class Importer(bool fail = false, Func<ValueTask>? afterWrites = null) : IContentImporter
    {
        public string Id => "events";

        public string NameKey => "Events";

        public IReadOnlyCollection<string> Extensions => [".zip"];

        public async ValueTask<ImportReport> ImportAsync(
            ImportRequest request,
            IProgress<ImportProgress>? progress,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            _ = await request.Sink.WriteAsync(FakeImporter.Item("docs/a.md"), ct);
            if (fail)
            {
                throw new ImportRejectedException(ImportRejectionReason.InvalidOptions);
            }

            _ = await request.Sink.WriteAsync(FakeImporter.Item("docs/b.md"), ct);
            using var content = new MemoryStream(Png);
            _ = await request.Sink.WriteAssetAsync(
                new ImportAsset(new AssetPath("media/a.png"), content, "image/png"),
                ct
            );
            if (afterWrites is not null)
            {
                await afterWrites();
            }

            return request.Sink.CreateReport();
        }
    }

    private sealed record Host(
        ServiceProvider Provider,
        RecordingEventHandler<ContentChanged> Content,
        RecordingEventHandler<AssetChanged> Assets
    ) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Provider.DisposeAsync();
    }

    private static Host Create(IContentImporter importer, Action<IServiceCollection>? configure = null)
    {
        var content = new RecordingEventHandler<ContentChanged>();
        var assets = new RecordingEventHandler<AssetChanged>();
        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IContentStore>(new InMemoryContentStore())
            .AddSingleton<IAssetStore>(new InMemoryAssetStore())
            .AddSingleton<ICurrentActorService>(new FixedActorService())
            .AddSingleton(importer);
        _ = services.AddForgeCms();
        _ = services
            .AddSingleton<IEventHandler<ContentChanged>>(content)
            .AddSingleton<IEventHandler<AssetChanged>>(assets);
        configure?.Invoke(services);
        return new Host(services.BuildServiceProvider(), content, assets);
    }

    private static async Task ImportAsync(Host host, bool dryRun, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var scope = host.Provider.CreateAsyncScope();
        _ = await scope
            .ServiceProvider.GetRequiredService<IImportService>()
            .RunAsync("events", new MemoryStream(), "a.zip", null, dryRun, null, ct);
    }

    [Test]
    public async Task RealRun_PublishesACreatedEventPerNewItemAndAsset(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = Create(new Importer());

        await ImportAsync(host, false, ct);

        _ = await Assert.That(host.Content.Events.Select(e => e.Path.Value)).IsEquivalentTo(["docs/a.md", "docs/b.md"]);
        _ = await Assert.That(host.Content.Events.All(e => e.Kind == ChangeKind.Created)).IsTrue();
        _ = await Assert.That(host.Content.Events.All(e => e.Version is not null && e.SubjectId is not null)).IsTrue();
        _ = await Assert.That(host.Assets.Events.Single().Path.Value).IsEqualTo("media/a.png");
        _ = await Assert.That(host.Assets.Events.Single().SubjectId).IsNotNull();
    }

    [Test]
    public async Task DryRunAndRepeatedRun_PublishNothingNew(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = Create(new Importer());

        await ImportAsync(host, true, ct);
        _ = await Assert.That(host.Content.Events.Count + host.Assets.Events.Count).IsEqualTo(0);

        await ImportAsync(host, false, ct);
        await ImportAsync(host, false, ct);

        _ = await Assert.That(host.Content.Events.Count).IsEqualTo(2);
        _ = await Assert.That(host.Assets.Events.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AbortedRun_StillPublishesWhatWasWritten(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = Create(new Importer(fail: true));

        _ = await Assert.That(async () => await ImportAsync(host, false, ct)).Throws<ImportRejectedException>();

        _ = await Assert.That(host.Content.Events.Single().Path.Value).IsEqualTo("docs/a.md");
    }

    [Test]
    public async Task ScopeDisposedDuringTheRun_StillPublishes(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        AsyncServiceScope scope = default;
        await using var host = Create(new Importer(afterWrites: () => scope.DisposeAsync()));
        scope = host.Provider.CreateAsyncScope();

        _ = await scope
            .ServiceProvider.GetRequiredService<IImportService>()
            .RunAsync("events", new MemoryStream(), "a.zip", null, false, null, ct);

        _ = await Assert.That(host.Content.Events.Count).IsEqualTo(2);
        _ = await Assert.That(host.Assets.Events.Count).IsEqualTo(1);
    }

    [Test]
    public async Task FailingPublish_KeepsTheReportAndPublishesTheRest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = Create(new Importer(), s =>
            s.AddTransient<IEventHandler<ContentChanged>>(_ => throw new InvalidOperationException("synthetic"))
        );
        await using var scope = host.Provider.CreateAsyncScope();

        var report = await scope
            .ServiceProvider.GetRequiredService<IImportService>()
            .RunAsync("events", new MemoryStream(), "a.zip", null, false, null, ct);

        _ = await Assert.That(report.Items.Count).IsEqualTo(3);
        _ = await Assert.That(host.Assets.Events.Count).IsEqualTo(1);
    }

    // Import and migration write the store directly, so the variant generation hangs on their change events.
    [Test]
    public async Task RealRun_QueuesTheVariantsOfImportedAndMigratedAssets(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = new InMemoryAssetStore();
        using (var stream = new MemoryStream(Png))
        {
            _ = await source.SaveAsync(new AssetPath("media/b.png"), stream, "image/png", null, ct);
        }

        await using var host = Create(new Importer(), b =>
            b.AddForgeCms()
                .AddMigrationAssetStore("s", _ => source)
                .AddMigrationAssetStore("t", sp => sp.GetRequiredService<IAssetStore>())
        );
        var queue = host.Provider.GetRequiredService<VariantQueue>();

        await ImportAsync(host, false, ct);
        _ = await Assert.That(queue.Reader.TryRead(out var imported)).IsTrue();
        _ = await Assert.That(imported.Original).IsEqualTo(new AssetPath("media/a.png"));

        await using var scope = host.Provider.CreateAsyncScope();
        _ = await scope
            .ServiceProvider.GetRequiredService<IMigrationService>()
            .MigrateAssetsAsync("s", "t", new MigrationOptions { DryRun = false }, ct);
        _ = await Assert.That(queue.Reader.TryRead(out var migrated)).IsTrue();
        _ = await Assert.That(migrated.Original).IsEqualTo(new AssetPath("media/b.png"));
    }

    private sealed class ThrowingActors : ICurrentActorService
    {
        public ValueTask<CmsActor?> GetActorAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("synthetic");
    }

    [Test]
    public async Task UnknownActor_PublishesWithoutSubject(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = Create(new Importer(), s => s.AddSingleton<ICurrentActorService>(new ThrowingActors()));

        await ImportAsync(host, false, ct);

        _ = await Assert.That(host.Content.Events.Count).IsEqualTo(2);
        _ = await Assert.That(host.Content.Events.All(e => e.SubjectId is null)).IsTrue();
    }

    [Test]
    public async Task Migration_PublishesEventsOfWhatItCopied(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = new InMemoryContentStore();
        _ = await source.SaveAsync(FakeImporter.Item("docs/a.md"), null, ct);
        var sourceAssets = new InMemoryAssetStore();
        using (var stream = new MemoryStream(Png))
        {
            _ = await sourceAssets.SaveAsync(new AssetPath("media/a.png"), stream, "image/png", null, ct);
        }

        await using var host = Create(new Importer(), b =>
        {
            var builder = b.AddForgeCms();
            _ = builder
                .AddMigrationStore("s", _ => source)
                .AddMigrationStore("t", sp => sp.GetRequiredService<IContentStore>())
                .AddMigrationAssetStore("s", _ => sourceAssets)
                .AddMigrationAssetStore("t", sp => sp.GetRequiredService<IAssetStore>());
        });
        await using var scope = host.Provider.CreateAsyncScope();
        var migration = scope.ServiceProvider.GetRequiredService<IMigrationService>();

        _ = await migration.MigrateContentAsync("s", "t", ["docs"], ct: ct);
        _ = await Assert.That(host.Content.Events).IsEmpty();

        var real = new MigrationOptions { DryRun = false };
        _ = await migration.MigrateContentAsync("s", "t", ["docs"], real, ct);
        _ = await migration.MigrateAssetsAsync("s", "t", real, ct);

        _ = await Assert.That(host.Content.Events.Single().Path.Value).IsEqualTo("docs/a.md");
        _ = await Assert.That(host.Content.Events.Single().SubjectId).IsNotNull();
        _ = await Assert.That(host.Assets.Events.Single().Path.Value).IsEqualTo("media/a.png");
    }
}
