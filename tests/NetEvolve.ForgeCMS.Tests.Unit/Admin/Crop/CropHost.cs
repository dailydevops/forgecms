namespace NetEvolve.ForgeCMS.Tests.Unit.Admin.Crop;

using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Abstractions.Variants;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Admin.Crop;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Assets;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Migration;
using NetEvolve.ForgeCMS.Tests.Unit.Admin.Roles;

/// <summary>The role host with the crop workflow, placements, a processor that reports a fixed image size and a recording crop service.</summary>
internal sealed class CropHost : IDisposable
{
    public static readonly Placement Hero = new("hero", new AspectRatio(2, 1), [320, 640]);
    public static readonly Placement Card = new("card", new AspectRatio(1, 1), [160]);

    public CropHost(
        string? role = RoleHost.EditorClaim,
        int width = 400,
        int height = 300,
        bool withProcessor = true,
        IReadOnlyList<Placement>? placements = null
    )
    {
        Roles = new RoleHost(role);
        Processor = new FakeProcessor(width, height);
        Placements = new FakeCatalog(placements ?? [Hero, Card]);
        var services = Roles.Context.Services;
        _ = services.RemoveAll<IAssetCropService>().RemoveAll<IPlacementCatalog>().RemoveAll<IAssetProcessor>();
        _ = services.AddSingleton<IAssetCropService>(Crops).AddSingleton<IPlacementCatalog>(Placements);
        _ = services.AddSingleton<IAuditStore>(Audit);
        if (withProcessor)
        {
            _ = services.AddSingleton<IAssetProcessor>(Processor);
        }

        _ = services.AddForgeAdminAssets().AddForgeAdminCrop();
    }

    public RoleHost Roles { get; }

    public FakeProcessor Processor { get; }

    public FakeCatalog Placements { get; }

    public FakeCrops Crops { get; } = new();

    public RecordingAuditStore Audit { get; } = new();

    public CropWorkflow Workflow(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<CropWorkflow>();

    public async Task<AssetInfo> SeedAsync(string path = "media/a.png", string contentType = "image/png") =>
        await Roles.Assets.SaveAsync(new AssetPath(path), new MemoryStream(AssetHost.Png), contentType, null, default);

    public Bunit.IRenderedComponent<CropPage> Render(string? path = "media/a.png")
    {
        var nav = Roles.Context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(path is null ? "/assets/crop" : $"/assets/crop?path={Uri.EscapeDataString(path)}");
        return Roles.Context.Render<CropPage>();
    }

    public void Dispose() => Roles.Dispose();

    internal sealed class FakeCatalog(IReadOnlyList<Placement> all) : IPlacementCatalog
    {
        public IReadOnlyList<Placement> All { get; } = all;

        public bool TryGet(string name, [NotNullWhen(true)] out Placement? placement)
        {
            placement = All.FirstOrDefault(p => p.Name == name);
            return placement is not null;
        }
    }

    internal sealed class FakeProcessor(int width, int height) : IAssetProcessor
    {
        public ImageProcessingFailure? Failure { get; set; }

        public ValueTask<ImageProcessingResult> ConvertAsync(
            Stream input,
            ConvertRequest request,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(
                Failure is { } failure
                    ? ImageProcessingResult.Fail(failure)
                    : ImageProcessingResult.Success(new byte[] { 1 }, ImageFormat.Jpeg, width, height)
            );
        }

        public ValueTask<ImageProcessingResult> CropAsync(
            Stream input,
            CropRequest request,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public ValueTask<ImageProcessingResult> ResizeAsync(
            Stream input,
            ResizeRequest request,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }

    internal sealed class FakeCrops : IAssetCropService
    {
        public Dictionary<string, CropRect> Existing { get; } = [];

        public List<(AssetPath Path, string Placement, CropRect Crop)> Saved { get; } = [];

        public Exception? Failure { get; set; }

        public bool FailOnRead { get; set; }

        public Action? AfterSave { get; set; }

        public ValueTask<IReadOnlyDictionary<string, CropRect>> GetCropsAsync(
            AssetPath assetPath,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return FailOnRead && Failure is not null
                ? throw Failure
                : ValueTask.FromResult<IReadOnlyDictionary<string, CropRect>>(Existing);
        }

        public ValueTask SaveCropAsync(
            AssetPath assetPath,
            string placementName,
            CropRect crop,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Failure is not null)
            {
                throw Failure;
            }

            Saved.Add((assetPath, placementName, crop));
            Existing[placementName] = crop;
            AfterSave?.Invoke();
            return ValueTask.CompletedTask;
        }
    }
}
