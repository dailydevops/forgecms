namespace NetEvolve.ForgeCMS.Tests.Unit.Variants;

using System.Diagnostics.CodeAnalysis;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Variants;

public class VariantServiceTests
{
    private static readonly Placement Hero = new("hero", new AspectRatio(2, 1), [32]);
    private static readonly AssetPath Original = new("media/a.png");
    private static readonly AssetPath Hero32 = new("media/_variants/a.png/hero-32.webp");
    private static readonly AssetPath Hero32Avif = new("media/_variants/a.png/hero-32.avif");
    private static readonly AssetPath Crop = new("media/_variants/a.png/crop.json");

    [Test]
    public async Task Generate_WithoutProcessor_DoesNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore().With(Original);
        var service = Create(store, processor: null);

        _ = await Assert.That(await service.GenerateAsync(Original, cancellationToken)).IsTrue();
        _ = await Assert.That(store.Saves).IsEqualTo(0);
    }

    [Test]
    public async Task Generate_ForAVariantPathOrAMissingOriginal_DoesNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore();
        var processor = new FakeProcessor();
        var service = Create(store, processor);

        using (Assert.Multiple())
        {
            _ = await Assert.That(await service.GenerateAsync(Hero32, cancellationToken)).IsTrue();
            _ = await Assert.That(await service.GenerateAsync(Original, cancellationToken)).IsTrue();
            _ = await Assert.That(processor.Calls).IsEqualTo(0);
        }
    }

    [Test]
    [Arguments(ImageProcessingFailure.UnsupportedFormat, true)]
    [Arguments(ImageProcessingFailure.CorruptInput, false)]
    public async Task Generate_WhenTheProbeFails_ReportsOnlyRealFailures(
        ImageProcessingFailure failure,
        bool expected,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore().With(Original);
        var processor = new FakeProcessor { Convert = _ => ImageProcessingResult.Fail(failure) };
        var service = Create(store, processor);

        _ = await Assert.That(await service.GenerateAsync(Original, cancellationToken)).IsEqualTo(expected);
        _ = await Assert.That(store.Saves).IsEqualTo(0);
    }

    [Test]
    public async Task Generate_WhenTheCropFails_ReportsAFailureAndSavesNothing(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore().With(Original);
        // The 100x100 image needs a cut for the 2:1 placement.
        var processor = new FakeProcessor
        {
            Crop = _ => ImageProcessingResult.Fail(ImageProcessingFailure.CorruptInput),
        };
        var service = Create(store, processor);

        _ = await Assert.That(await service.GenerateAsync(Original, cancellationToken)).IsFalse();
        _ = await Assert.That(store.Saves).IsEqualTo(0);
    }

    [Test]
    public async Task Generate_WhenAResizeFails_ReportsAFailureAndGoesOn(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore().With(Original);
        var processor = new FakeProcessor
        {
            Resize = r =>
                r.Output.Format == ImageFormat.WebP
                    ? ImageProcessingResult.Fail(ImageProcessingFailure.InvalidRequest)
                    : Success(r.Output.Format!.Value),
        };
        var service = Create(store, processor);

        using (Assert.Multiple())
        {
            _ = await Assert.That(await service.GenerateAsync(Original, cancellationToken)).IsFalse();
            _ = await Assert.That(store.Has(Hero32Avif)).IsTrue();
            _ = await Assert.That(store.Has(Hero32)).IsFalse();
        }
    }

    [Test]
    public async Task Generate_WhenTheStoreCannotWriteThePath_SkipsTheStoreWithoutAFailure(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore { OnSave = _ => new InvalidAssetPathException("x") }.With(Original);
        var service = Create(store, new FakeProcessor());

        _ = await Assert.That(await service.GenerateAsync(Original, cancellationToken)).IsTrue();
        _ = await Assert.That(store.SaveAttempts).IsEqualTo(1);
    }

    [Test]
    public async Task Generate_WhenOneSaveFails_ReportsAFailureAndSavesTheRest(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore { OnSave = p => p == Hero32 ? new IOException("disk") : null }.With(Original);
        var service = Create(store, new FakeProcessor());

        using (Assert.Multiple())
        {
            _ = await Assert.That(await service.GenerateAsync(Original, cancellationToken)).IsFalse();
            _ = await Assert.That(store.Has(Hero32Avif)).IsTrue();
        }
    }

    [Test]
    public async Task Generate_RemovesStaleVariantsAndKeepsTheCrop(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var stale = new AssetPath("media/_variants/a.png/old-16.webp");
        var store = new FakeStore()
            .With(Original)
            .With(stale)
            .With(Crop, "{\"X\":0,\"Y\":0,\"Width\":50,\"Height\":25}");
        var service = Create(store, new FakeProcessor());

        _ = await service.GenerateAsync(Original, cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(store.Has(stale)).IsFalse();
            _ = await Assert.That(store.Has(Crop)).IsTrue();
            _ = await Assert.That(store.Has(Hero32)).IsTrue();
        }
    }

    [Test]
    public async Task Generate_WhenTheOriginalVanishedMeanwhile_RemovesEverythingEvenIfTheDeleteRaces(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ghost = new AssetPath("media/_variants/a.png/ghost-8.webp");
        var store = new FakeStore { OriginalVanishesAfterFirstRead = true }
            .With(Original)
            .With(ghost)
            .With(Crop, "{}");
        store.OnDelete = p => p == ghost ? new AssetNotFoundException(p) : null;
        var service = Create(store, new FakeProcessor());

        _ = await Assert.That(await service.GenerateAsync(Original, cancellationToken)).IsTrue();

        using (Assert.Multiple())
        {
            _ = await Assert.That(store.Has(Crop)).IsFalse();
            _ = await Assert.That(store.Has(Hero32)).IsFalse();
            _ = await Assert.That(store.Has(ghost)).IsTrue(); // the race is logged, not thrown
        }
    }

    [Test]
    public async Task Generate_WithABrokenOrFittingCrop_StillGenerates(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore().With(Original).With(Crop, "{ not json");
        var processor = new FakeProcessor();
        var service = Create(store, processor);

        _ = await Assert.That(await service.GenerateAsync(Original, cancellationToken)).IsTrue();
        _ = await Assert.That(store.Has(Hero32)).IsTrue();

        // A stored crop is used for the cut.
        _ = store.With(Crop, "{\"X\":0,\"Y\":0,\"Width\":80,\"Height\":80}");
        _ = await service.GenerateAsync(Original, cancellationToken);
        _ = await Assert
            .That(processor.LastCrop)
            .IsEqualTo(new CropRequest(0, 20, 80, 40) { Output = processor.LastCrop!.Output });
    }

    [Test]
    public async Task Delete_RemovesTheFolderAndList_HidesTheCrop(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore().With(Original).With(Hero32).With(Crop, "{}");
        var service = Create(store, new FakeProcessor());

        var listed = await service.ListAsync(Original, cancellationToken);
        await service.DeleteAsync(Original, cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(listed.Select(a => a.Path)).IsEquivalentTo([Hero32]);
            _ = await Assert.That(store.Has(Hero32)).IsFalse();
            _ = await Assert.That(store.Has(Crop)).IsFalse();
            _ = await Assert.That(store.Has(Original)).IsTrue();
        }
    }

    [Test]
    public async Task SaveCrop_RejectsNegativeOrigins(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var service = Create(new FakeStore(), new FakeProcessor());

        using (Assert.Multiple())
        {
            _ = await Assert
                .That(async () => await service.SaveCropAsync(Original, new ImageCrop(-1, 0, 1, 1), cancellationToken))
                .Throws<ArgumentException>();
            _ = await Assert
                .That(async () => await service.SaveCropAsync(Original, new ImageCrop(0, -1, 1, 1), cancellationToken))
                .Throws<ArgumentException>();
            _ = await Assert
                .That(async () => await service.SaveCropAsync(Original, new ImageCrop(0, 0, 1, 0), cancellationToken))
                .Throws<ArgumentException>();
            _ = await Assert
                .That(async () => await service.SaveCropAsync(Original, null!, cancellationToken))
                .Throws<ArgumentNullException>();
        }
    }

    [Test]
    public async Task RegenerateAll_ProcessesImagesOnlyAcrossPagesAndWritesTheMarker(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore()
            .With(Original)
            .With(Hero32)
            .With(new AssetPath("media/readme.txt"), "x", "text/plain");
        for (var i = 0; i < 100; i++)
        {
            _ = store.With(new AssetPath($"docs/n{i:D3}.txt"), "x", "text/plain");
        }

        var service = Create(store, new FakeProcessor());

        var ok = await service.RegenerateAllAsync(cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(ok).IsTrue();
            _ = await Assert.That(store.Has(Hero32Avif)).IsTrue();
            _ = await Assert.That(store.Has(VariantNaming.Marker)).IsTrue();
            _ = await Assert.That(await service.PlacementsChangedAsync(cancellationToken)).IsFalse();
        }
    }

    [Test]
    public async Task RegenerateAll_WhenAnImageThrows_FailsAndRecordsNoMarker(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore().With(Original);
        var processor = new FakeProcessor { Convert = _ => throw new InvalidOperationException("boom") };
        var service = Create(store, processor);

        using (Assert.Multiple())
        {
            _ = await Assert.That(await service.RegenerateAllAsync(cancellationToken)).IsFalse();
            _ = await Assert.That(store.Has(VariantNaming.Marker)).IsFalse();
        }
    }

    [Test]
    public async Task RegenerateAll_WhenTheMarkerCannotBeWritten_StillSucceeds(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore
        {
            OnSave = p => p == VariantNaming.Marker ? new InvalidAssetPathException("x") : null,
        }.With(Original);
        var service = Create(store, new FakeProcessor());

        _ = await Assert.That(await service.RegenerateAllAsync(cancellationToken)).IsTrue();
        _ = await Assert.That(store.Has(VariantNaming.Marker)).IsFalse();
    }

    [Test]
    public async Task PlacementsChanged_ComparesTheMarkerWithThePlacements(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var hash = VariantPlanner.Hash([Hero]);

        using (Assert.Multiple())
        {
            _ = await Assert
                .That(await Create(new FakeStore(), processor: null).PlacementsChangedAsync(cancellationToken))
                .IsFalse();
            _ = await Assert
                .That(await Create(new FakeStore(), new FakeProcessor()).PlacementsChangedAsync(cancellationToken))
                .IsTrue();
            _ = await Assert
                .That(await Create(new FakeStore(), new FakeProcessor(), []).PlacementsChangedAsync(cancellationToken))
                .IsFalse();
            _ = await Assert
                .That(
                    await Create(
                            new FakeStore().With(VariantNaming.Marker, $"{{\"Hash\":\"{hash}\"}}"),
                            new FakeProcessor()
                        )
                        .PlacementsChangedAsync(cancellationToken)
                )
                .IsFalse();
            _ = await Assert
                .That(
                    await Create(
                            new FakeStore().With(VariantNaming.Marker, "{\"Hash\":\"other\"}"),
                            new FakeProcessor()
                        )
                        .PlacementsChangedAsync(cancellationToken)
                )
                .IsTrue();
            // An unreadable or empty marker counts as no marker.
            _ = await Assert
                .That(
                    await Create(new FakeStore().With(VariantNaming.Marker, "{ nope"), new FakeProcessor())
                        .PlacementsChangedAsync(cancellationToken)
                )
                .IsTrue();
            _ = await Assert
                .That(
                    await Create(new FakeStore().With(VariantNaming.Marker, "null"), new FakeProcessor())
                        .PlacementsChangedAsync(cancellationToken)
                )
                .IsTrue();
        }
    }

    [Test]
    public async Task Naming_CoversEveryFormatExtension(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using (Assert.Multiple())
        {
            _ = await Assert.That(VariantNaming.Extension(ImageFormat.Jpeg)).IsEqualTo(".jpg");
            _ = await Assert.That(VariantNaming.Extension(ImageFormat.Png)).IsEqualTo(".png");
            _ = await Assert.That(VariantNaming.Extension(ImageFormat.WebP)).IsEqualTo(".webp");
            _ = await Assert.That(VariantNaming.Extension(ImageFormat.Avif)).IsEqualTo(".avif");
        }
    }

    [Test]
    public async Task Handler_IgnoresVariantPaths_QueuesChanges_AndDeletesVariantsOfDeletedAssets(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore().With(Hero32).With(Crop, "{}");
        var queue = new VariantQueue();
        using var provider = Provider(store, new FakeProcessor(), queue);
        var handler = new VariantAssetHandler(provider.GetRequiredService<IServiceScopeFactory>(), queue);

        await handler.HandleAsync(Change(Hero32, ChangeKind.Created), cancellationToken);
        var ignored = queue.Reader.TryRead(out _);
        await handler.HandleAsync(Change(Original, ChangeKind.Updated), cancellationToken);
        var queued = queue.Reader.TryRead(out var job);
        await handler.HandleAsync(Change(Original, ChangeKind.Deleted), cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(ignored).IsFalse();
            _ = await Assert.That(queued).IsTrue();
            _ = await Assert.That(job!.Original).IsEqualTo(Original);
            _ = await Assert.That(store.Has(Hero32)).IsFalse();
            _ = await Assert.That(store.Has(Crop)).IsFalse();
        }
    }

    [Test]
    public async Task Worker_RunAsync_RunsTheJobsAndSurvivesAFailingOne(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = new FakeStore().With(Original);
        var queue = new VariantQueue();
        using var provider = Provider(store, new FakeProcessor(), queue);
        using var worker = new VariantWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            queue,
            NullLogger<VariantWorker>.Instance
        );

        await worker.RunAsync(new VariantJob(Original), cancellationToken);
        await worker.RunAsync(new VariantJob(null), cancellationToken);
        var generated = store.Has(Hero32);
        var marked = store.Has(VariantNaming.Marker);

        // Without a VariantService the job fails; the worker logs and carries on.
        using var broken = new ServiceCollection().BuildServiceProvider();
        using var failing = new VariantWorker(
            broken.GetRequiredService<IServiceScopeFactory>(),
            queue,
            NullLogger<VariantWorker>.Instance
        );
        await failing.RunAsync(new VariantJob(Original), cancellationToken);
        await failing.QueueRegenerationIfPlacementsChangedAsync(cancellationToken);

        using (Assert.Multiple())
        {
            _ = await Assert.That(generated).IsTrue();
            _ = await Assert.That(marked).IsTrue();
        }
    }

    [Test]
    public async Task Worker_QueueRegeneration_SkipsHostsWithoutProcessorOrStoreAndSurvivesFailures(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var queue = new VariantQueue();

        // Store without a processor.
        var noProcessor = new ServiceCollection();
        _ = noProcessor.AddSingleton<IAssetStore>(new FakeStore());
        using var withoutProcessor = noProcessor.BuildServiceProvider();
        using var first = Worker(withoutProcessor, queue);
        await first.QueueRegenerationIfPlacementsChangedAsync(cancellationToken);

        // Processor and store, but the service cannot be built: logged, not thrown.
        var incomplete = new ServiceCollection();
        _ = incomplete.AddSingleton<IAssetStore>(new FakeStore());
        _ = incomplete.AddSingleton<IAssetProcessor>(new FakeProcessor());
        using var withoutService = incomplete.BuildServiceProvider();
        using var second = Worker(withoutService, queue);
        await second.QueueRegenerationIfPlacementsChangedAsync(cancellationToken);

        _ = await Assert.That(queue.Reader.TryRead(out _)).IsFalse();
    }

    private static VariantWorker Worker(ServiceProvider provider, VariantQueue queue) =>
        new(provider.GetRequiredService<IServiceScopeFactory>(), queue, NullLogger<VariantWorker>.Instance);

    private static ServiceProvider Provider(FakeStore store, FakeProcessor processor, VariantQueue queue)
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<IAssetStore>(store);
        _ = services.AddSingleton<IAssetProcessor>(processor);
        _ = services.AddSingleton<IPlacementCatalog>(new FakeCatalog([Hero]));
        _ = services.AddSingleton(queue);
        _ = services.AddSingleton(NullLogger<VariantService>.Instance);
        _ = services.AddScoped<VariantService>(sp => new VariantService(
            store,
            sp.GetRequiredService<IPlacementCatalog>(),
            queue,
            NullLogger<VariantService>.Instance,
            processor
        ));
        return services.BuildServiceProvider();
    }

    private static AssetChanged Change(AssetPath path, ChangeKind kind) =>
        new()
        {
            AssetId = AssetId.New(),
            Path = path,
            Kind = kind,
        };

    private static VariantService Create(
        FakeStore store,
        IAssetProcessor? processor,
        IReadOnlyList<Placement>? placements = null
    ) =>
        new(
            store,
            new FakeCatalog(placements ?? [Hero]),
            new VariantQueue(),
            NullLogger<VariantService>.Instance,
            processor
        );

    private static ImageProcessingResult Success(ImageFormat format) =>
        ImageProcessingResult.Success(new byte[] { 1, 2, 3 }, format, 32, 16);

    private sealed class FakeCatalog(IReadOnlyList<Placement> all) : IPlacementCatalog
    {
        public IReadOnlyList<Placement> All { get; } = all;

        public bool TryGet(string name, [NotNullWhen(true)] out Placement? placement)
        {
            placement = All.FirstOrDefault(p => p.Name == name);
            return placement is not null;
        }
    }

    private sealed class FakeProcessor : IAssetProcessor
    {
        public int Calls { get; private set; }

        public CropRequest? LastCrop { get; private set; }

        public Func<CropRequest, ImageProcessingResult>? Crop { get; init; }

        public Func<ResizeRequest, ImageProcessingResult>? Resize { get; init; }

        public Func<ConvertRequest, ImageProcessingResult>? Convert { get; init; }

        public ValueTask<ImageProcessingResult> CropAsync(
            Stream input,
            CropRequest request,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            LastCrop = request;
            return ValueTask.FromResult(Crop?.Invoke(request) ?? Success(ImageFormat.Png));
        }

        public ValueTask<ImageProcessingResult> ResizeAsync(
            Stream input,
            ResizeRequest request,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            return ValueTask.FromResult(Resize?.Invoke(request) ?? Success(request.Output.Format!.Value));
        }

        public ValueTask<ImageProcessingResult> ConvertAsync(
            Stream input,
            ConvertRequest request,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls++;
            // The probe: a 100x100 image.
            return ValueTask.FromResult(
                Convert?.Invoke(request) ?? ImageProcessingResult.Success(new byte[] { 1 }, ImageFormat.Jpeg, 100, 100)
            );
        }
    }

    private sealed class FakeStore : IAssetStore
    {
        private readonly SortedDictionary<string, (AssetInfo Info, byte[] Content)> _items = new(
            StringComparer.Ordinal
        );
        private int _originalReads;

        public int Saves { get; private set; }

        public int SaveAttempts { get; private set; }

        public bool OriginalVanishesAfterFirstRead { get; init; }

        public Func<AssetPath, Exception?>? OnSave { get; init; }

        public Func<AssetPath, Exception?>? OnDelete { get; set; }

        public bool Has(AssetPath path) => _items.ContainsKey(path.Value);

        public FakeStore With(AssetPath path, string content = "x", string contentType = "image/png")
        {
            _items[path.Value] = (
                new AssetInfo
                {
                    Id = AssetId.New(),
                    Path = path,
                    ContentType = contentType,
                    Length = content.Length,
                    Version = new AssetVersion(Guid.NewGuid().ToString("N")),
                    LastModified = DateTimeOffset.UnixEpoch,
                },
                Encoding.UTF8.GetBytes(content)
            );
            return this;
        }

        public ValueTask<AssetHandle?> GetAsync(AssetPath path, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (OriginalVanishesAfterFirstRead && path == Original && ++_originalReads > 1)
            {
                return ValueTask.FromResult<AssetHandle?>(null);
            }

            return ValueTask.FromResult(
                _items.TryGetValue(path.Value, out var item)
                    ? new AssetHandle(item.Info, _ => ValueTask.FromResult<Stream>(new MemoryStream(item.Content)))
                    : null
            );
        }

        public ValueTask<PagedResult<AssetInfo>> ListAsync(AssetQuery query, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var all = _items
                .Values.Select(i => i.Info)
                .Where(i =>
                    query.PathPrefix is null || i.Path.Value.StartsWith(query.PathPrefix, StringComparison.Ordinal)
                )
                .ToList();
            var page = all.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
            return ValueTask.FromResult(new PagedResult<AssetInfo>(page, all.Count, query.Page, query.PageSize));
        }

        public async ValueTask<AssetInfo> SaveAsync(
            AssetPath path,
            Stream content,
            string contentType,
            AssetVersion? expectedVersion,
            CancellationToken ct
        )
        {
            ct.ThrowIfCancellationRequested();
            SaveAttempts++;
            if (OnSave?.Invoke(path) is { } error)
            {
                throw error;
            }

            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, ct);
            _ = With(path, "x", contentType);
            _items[path.Value] = (_items[path.Value].Info, buffer.ToArray());
            Saves++;
            return _items[path.Value].Info;
        }

        public ValueTask DeleteAsync(AssetPath path, AssetVersion expectedVersion, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (OnDelete?.Invoke(path) is { } error)
            {
                throw error;
            }

            _ = _items.Remove(path.Value);
            return ValueTask.CompletedTask;
        }
    }
}
