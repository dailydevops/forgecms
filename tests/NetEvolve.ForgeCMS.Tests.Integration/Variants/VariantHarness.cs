namespace NetEvolve.ForgeCMS.Tests.Integration.Variants;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetEvolve.ForgeCMS;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Assets.Processing.NetVips;
using NetEvolve.ForgeCMS.FlatFile.Content;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Theming;
using NetEvolve.ForgeCMS.Variants;
using NetEvolve.Pulse.Extensibility;
using Vips = global::NetVips;

/// <summary>
/// The flat-file asset store in a temporary directory with the real NetVips processor (AVIF at the lowest effort), the
/// variant services and a given set of placements. <see cref="Reopen"/> builds the host again on the same files.
/// </summary>
internal sealed class VariantHarness : IDisposable
{
    private sealed class EmptyTheme : IForgeTheme
    {
        public ColorModes SupportedColorModes => ColorModes.Both;

        public void Configure(IForgeTemplateRegistry templates) { }
    }

    private readonly string _root = Directory.CreateTempSubdirectory("forgecms-variants-").FullName;
    private ServiceProvider _services;

    public VariantHarness(params Placement[] placements)
    {
        File.WriteAllText(
            Path.Combine(_root, "forgecms.yaml"),
            "site:\n  title: Test Site\n  baseUrl: https://example.org\ncollections:\n  - name: docs\n    folder: docs\n    urlPattern: /docs/{path}\n    defaultSlot: PageLayout\n"
        );
        _services = Build(placements);
    }

    public IAssetStore Store => _services.GetRequiredService<IAssetStore>();

    public VariantQueue Queue => _services.GetRequiredService<VariantQueue>();

    public VariantWorker Worker => _services.GetServices<IHostedService>().OfType<VariantWorker>().Single();

    public VariantAssetHandler Handler =>
        _services.GetServices<IEventHandler<AssetChanged>>().OfType<VariantAssetHandler>().Single();

    public IServiceScope Scope() => _services.CreateScope();

    /// <summary>Builds the host again on the same files with other placements.</summary>
    public void Reopen(params Placement[] placements)
    {
        _services.Dispose();
        _services = Build(placements);
    }

    public async Task<AssetInfo> UploadAsync(
        string path,
        byte[] content,
        string contentType,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = new MemoryStream(content);
        var info = await Store.SaveAsync(new AssetPath(path), stream, contentType, null, cancellationToken);
        await Handler.HandleAsync(
            new AssetChanged
            {
                AssetId = info.Id,
                Path = info.Path,
                Kind = ChangeKind.Created,
            },
            cancellationToken
        );
        return info;
    }

    public async Task DeleteAsync(AssetPath path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var handle = await Store.GetAsync(path, cancellationToken);
        await Store.DeleteAsync(path, handle!.Info.Version, cancellationToken);
        await Handler.HandleAsync(
            new AssetChanged
            {
                AssetId = handle.Info.Id,
                Path = path,
                Kind = ChangeKind.Deleted,
            },
            cancellationToken
        );
    }

    /// <summary>Runs every queued job on the calling thread.</summary>
    public async Task DrainAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (Queue.Reader.TryRead(out var job))
        {
            await Worker.RunAsync(job, cancellationToken);
        }
    }

    public async Task<IReadOnlyList<AssetInfo>> VariantsAsync(string original, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var scope = Scope();
        return await scope
            .ServiceProvider.GetRequiredService<IVariantCatalog>()
            .ListAsync(new AssetPath(original), cancellationToken);
    }

    public async Task<byte[]> ReadAsync(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var handle = await Store.GetAsync(new AssetPath(path), cancellationToken);
        await using var stream = await handle!.OpenReadAsync(cancellationToken);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    /// <summary>A synthetic PNG: the left half red, the right half blue.</summary>
    public static byte[] Png(int width, int height)
    {
        using var left = Vips.Image.Black(width / 2, height, 3).NewFromImage([200.0, 0.0, 0.0]);
        using var right = Vips.Image.Black(width - (width / 2), height, 3).NewFromImage([0.0, 0.0, 200.0]);
        using var joined = left.Join(right, Vips.Enums.Direction.Horizontal);
        return joined.PngsaveBuffer();
    }

    /// <summary>The average of one band (0 red, 2 blue) of an encoded image.</summary>
    public static double Average(byte[] image, int band)
    {
        using var decoded = Vips.Image.NewFromBuffer(image);
        using var extracted = decoded.ExtractBand(band);
        return extracted.Avg();
    }

    public static (int Width, int Height) SizeOf(byte[] image)
    {
        using var decoded = Vips.Image.NewFromBuffer(image);
        return (decoded.Width, decoded.Height);
    }

    public void Dispose()
    {
        _services.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private ServiceProvider Build(Placement[] placements)
    {
        var services = new ServiceCollection();
        _ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        _ = services.AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory().AddForgeCmsTheme<EmptyTheme>();
        _ = builder.AddForgeAssetProcessing(o => o.AvifEffort = 0);
        foreach (var placement in placements)
        {
            _ = builder.AddPlacement(placement);
        }

        _ = builder.AddFlatFileStore(o => o.ContentRoot = _root);
        return services.BuildServiceProvider();
    }
}
