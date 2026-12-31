namespace NetEvolve.ForgeCMS.Variants;

using System.Text.Json;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Abstractions.Variants;
using NetEvolve.ForgeCMS.Routing;

/// <summary>
/// Generates, lists and deletes the variants of original assets through <see cref="IAssetStore"/>. Generation is idempotent:
/// existing variants are replaced, variants that are no longer planned are removed, and a failure of one variant is logged
/// and leaves the others alone.
/// </summary>
internal sealed partial class VariantService(
    IAssetStore store,
    IPlacementCatalog placements,
    VariantQueue queue,
    ILogger<VariantService> logger,
    IAssetProcessor? processor = null
) : IVariantCatalog, IVariantCropService, IAssetCropService
{
    private const int PageSize = 100;
    private const string JsonType = "application/json";

    public async ValueTask<IReadOnlyList<AssetInfo>> ListAsync(
        AssetPath original,
        CancellationToken cancellationToken = default
    ) => [.. (await ListFolderAsync(original, cancellationToken).ConfigureAwait(false)).Where(a => !IsCrop(a))];

    public async ValueTask SaveCropAsync(
        AssetPath original,
        ImageCrop crop,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(crop);
        if (VariantNaming.IsVariantPath(original) || crop is not { Width: > 0, Height: > 0, X: >= 0, Y: >= 0 })
        {
            throw new ArgumentException("The path must be an original and the crop must have a positive size.");
        }

        await SaveAsync(
                VariantNaming.CropOf(original),
                JsonSerializer.SerializeToUtf8Bytes(crop),
                JsonType,
                cancellationToken
            )
            .ConfigureAwait(false);
        queue.Enqueue(new VariantJob(original));
    }

    public async ValueTask<IReadOnlyDictionary<string, CropRect>> GetCropsAsync(
        AssetPath assetPath,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (crops, _) = await ReadCropsAsync(assetPath, cancellationToken).ConfigureAwait(false);
        return crops.ToDictionary(
            c => c.Key,
            c => new CropRect(c.Value.X, c.Value.Y, c.Value.Width, c.Value.Height),
            StringComparer.Ordinal
        );
    }

    public async ValueTask SaveCropAsync(
        AssetPath assetPath,
        string placementName,
        CropRect crop,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(crop);
        if (
            VariantNaming.IsVariantPath(assetPath)
            || crop is not { Width: > 0, Height: > 0, X: >= 0, Y: >= 0 }
            || !placements.TryGet(placementName ?? string.Empty, out _)
        )
        {
            throw new ArgumentException(
                "The path must be an original, the placement must exist and the crop must have a positive size."
            );
        }

        // A single crop stored by the older format becomes the explicit crop of every placement here, so nothing is lost.
        var (crops, version) = await ReadCropsAsync(assetPath, cancellationToken).ConfigureAwait(false);
        crops[placementName!] = new ImageCrop(crop.X, crop.Y, crop.Width, crop.Height);
        using (var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(crops)))
        {
            // The version that was read: a save of another placement in between is a conflict, not a lost update.
            _ = await store
                .SaveAsync(VariantNaming.CropOf(assetPath), stream, JsonType, version, cancellationToken)
                .ConfigureAwait(false);
        }

        queue.Enqueue(new VariantJob(assetPath, placementName));
    }

    /// <summary>Deletes every variant of the original, including its crop.</summary>
    internal async ValueTask DeleteAsync(AssetPath original, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var asset in await ListFolderAsync(original, cancellationToken).ConfigureAwait(false))
        {
            await DeleteQuietlyAsync(asset, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Generates all variants of the original, or only those of <paramref name="placement"/>; does nothing for a missing asset or one
    /// that is not an image.
    /// </summary>
    /// <returns><see langword="true"/> when nothing failed.</returns>
    internal async ValueTask<bool> GenerateAsync(
        AssetPath original,
        CancellationToken cancellationToken,
        string? placement = null
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (processor is null || VariantNaming.IsVariantPath(original))
        {
            return true;
        }

        if (await store.GetAsync(original, cancellationToken).ConfigureAwait(false) is not { } handle)
        {
            return true;
        }

        var source = await ReadAsync(handle, cancellationToken).ConfigureAwait(false);

        // Detection by content, and the size of the upright image. A low-quality JPEG keeps the probe cheap.
        var probe = await processor
            .ConvertAsync(
                new MemoryStream(source),
                new ConvertRequest(new ImageOutputOptions { Format = ImageFormat.Jpeg, Quality = 1 }),
                cancellationToken
            )
            .ConfigureAwait(false);
        if (!probe.IsSuccess)
        {
            if (probe.Failure != ImageProcessingFailure.UnsupportedFormat)
            {
                LogProbeFailed(logger, probe.Failure!.Value, LogText.Clean(original.Value));
            }

            return probe.Failure == ImageProcessingFailure.UnsupportedFormat;
        }

        var (crops, _) = await ReadCropsAsync(original, cancellationToken).ConfigureAwait(false);
        var plan = VariantPlanner.Plan(original, placements.All);
        var ok = true;
        foreach (
            var group in plan.Where(s => placement is null || s.Placement.Name == placement).GroupBy(s => s.Placement)
        )
        {
            ok &= await GeneratePlacementAsync(
                    group.ToList(),
                    source,
                    probe,
                    crops.GetValueOrDefault(group.Key.Name),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        var originalGone = await store.GetAsync(original, cancellationToken).ConfigureAwait(false) is null;
        if (placement is not null && !originalGone)
        {
            return ok; // the other variants are untouched, and so is the cleanup of stale ones
        }

        var planned = plan.Select(s => s.Path.Value).ToHashSet(StringComparer.Ordinal);
        var cropPath = VariantNaming.CropOf(original).Value;
        foreach (var asset in await ListFolderAsync(original, cancellationToken).ConfigureAwait(false))
        {
            // Stale: the placement is gone or changed its sizes, or the original was deleted while generating.
            if (originalGone || (asset.Path.Value != cropPath && !planned.Contains(asset.Path.Value)))
            {
                await DeleteQuietlyAsync(asset, cancellationToken).ConfigureAwait(false);
            }
        }

        return ok;
    }

    /// <summary>Generates the variants of every image in the store, then records the placement hash if nothing failed.</summary>
    internal async ValueTask<bool> RegenerateAllAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var originals = new List<AssetPath>();
        for (var page = 1; ; page++)
        {
            var result = await store
                .ListAsync(new AssetQuery(PageSize, Page: page), cancellationToken)
                .ConfigureAwait(false);
            originals.AddRange(
                result
                    .Items.Where(a =>
                        a.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                        && !VariantNaming.IsVariantPath(a.Path)
                    )
                    .Select(a => a.Path)
            );
            if (page * PageSize >= result.TotalCount)
            {
                break;
            }
        }

        var ok = true;
        foreach (var original in originals)
        {
            try
            {
                ok &= await GenerateAsync(original, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ok = false;
                LogAssetFailed(logger, ex, LogText.Clean(original.Value));
            }
        }

        if (ok)
        {
            try
            {
                await SaveAsync(
                        VariantNaming.Marker,
                        JsonSerializer.SerializeToUtf8Bytes(new Marker(VariantPlanner.Hash(placements.All))),
                        JsonType,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            catch (InvalidAssetPathException ex)
            {
                // A store that cannot write the marker regenerates at every start.
                LogAssetFailed(logger, ex, LogText.Clean(VariantNaming.Marker.Value));
            }
        }

        return ok;
    }

    /// <summary>Gets a value indicating whether the placements differ from the ones of the last complete generation.</summary>
    internal async ValueTask<bool> PlacementsChangedAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (processor is null)
        {
            return false;
        }

        string? recorded = null;
        if (await store.GetAsync(VariantNaming.Marker, cancellationToken).ConfigureAwait(false) is { } handle)
        {
            var stream = await handle.OpenReadAsync(cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                try
                {
                    recorded = (
                        await JsonSerializer
                            .DeserializeAsync<Marker>(stream, cancellationToken: cancellationToken)
                            .ConfigureAwait(false)
                    )?.Hash;
                }
                catch (JsonException)
                {
                    // An unreadable marker counts as no marker: regenerate.
                }
            }
        }

        // Without placements and without a record there is nothing to generate and nothing to remove.
        return recorded is null ? placements.All.Count > 0 : recorded != VariantPlanner.Hash(placements.All);
    }

    private async ValueTask<bool> GeneratePlacementAsync(
        List<VariantSpec> specs,
        byte[] source,
        ImageProcessingResult probe,
        ImageCrop? crop,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var ratio = specs[0].Placement.AspectRatio;
        var (x, y, w, h) = VariantPlanner.CropRect(probe.Width, probe.Height, ratio, crop);
        var section = source;
        if ((x, y, w, h) != (0, 0, probe.Width, probe.Height))
        {
            // Lossless intermediate, cut once per placement and reused for every size and format.
            var cut = await processor!
                .CropAsync(
                    new MemoryStream(source),
                    new CropRequest(x, y, w, h) { Output = new ImageOutputOptions { Format = ImageFormat.Png } },
                    cancellationToken
                )
                .ConfigureAwait(false);
            if (!cut.IsSuccess)
            {
                LogVariantFailed(logger, cut.Failure!.Value, LogText.Clean(specs[0].Path.Value));
                return false;
            }

            section = cut.Content.ToArray();
        }

        var ok = true;
        foreach (var spec in specs)
        {
            try
            {
                // Inside never enlarges: a size above the section is delivered at the section's own width.
                var result = await processor!
                    .ResizeAsync(
                        new MemoryStream(section),
                        new ResizeRequest
                        {
                            Width = spec.Width,
                            Fit = ImageFit.Inside,
                            Output = new ImageOutputOptions { Format = spec.Format },
                        },
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                if (!result.IsSuccess)
                {
                    ok = false;
                    LogVariantFailed(logger, result.Failure!.Value, LogText.Clean(spec.Path.Value));
                    continue;
                }

                await SaveAsync(spec.Path, result.Content.ToArray(), result.ContentType!, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (InvalidAssetPathException)
            {
                // The store cannot hold derived assets here (a read-only page asset): nothing to generate, not a failure.
                return ok;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ok = false;
                LogAssetFailed(logger, ex, LogText.Clean(spec.Path.Value));
            }
        }

        return ok;
    }

    private async ValueTask SaveAsync(AssetPath path, byte[] content, string contentType, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var existing = await store.GetAsync(path, ct).ConfigureAwait(false);
        using var stream = new MemoryStream(content);
        _ = await store.SaveAsync(path, stream, contentType, existing?.Info.Version, ct).ConfigureAwait(false);
    }

    // The crops by placement name. The older format (one crop, no placement) applies to every placement of the catalog.
    private async ValueTask<(Dictionary<string, ImageCrop> Crops, AssetVersion? Version)> ReadCropsAsync(
        AssetPath original,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var crops = new Dictionary<string, ImageCrop>(StringComparer.Ordinal);
        if (await store.GetAsync(VariantNaming.CropOf(original), ct).ConfigureAwait(false) is not { } handle)
        {
            return (crops, null);
        }

        var stream = await handle.OpenReadAsync(ct).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    return (crops, handle.Info.Version);
                }

                // Placement names are lowercase, so the capital X only exists in the older single-crop format.
                if (root.TryGetProperty("X", out var x) && x.ValueKind == JsonValueKind.Number)
                {
                    var single = root.Deserialize<ImageCrop>();
                    if (single is not null)
                    {
                        foreach (var p in placements.All)
                        {
                            crops[p.Name] = single;
                        }
                    }

                    return (crops, handle.Info.Version);
                }

                foreach (var property in root.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object))
                {
                    if (property.Value.Deserialize<ImageCrop>() is { } crop)
                    {
                        crops[property.Name] = crop;
                    }
                }
            }
            catch (JsonException)
            {
                crops.Clear(); // a broken crop file falls back to the centered sections
            }
        }

        return (crops, handle.Info.Version);
    }

    private static async ValueTask<byte[]> ReadAsync(AssetHandle handle, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var stream = await handle.OpenReadAsync(ct).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, ct).ConfigureAwait(false);
            return buffer.ToArray();
        }
    }

    private async ValueTask<List<AssetInfo>> ListFolderAsync(AssetPath original, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var folder = VariantNaming.FolderOf(original);
        var all = new List<AssetInfo>();
        for (var page = 1; ; page++)
        {
            var result = await store.ListAsync(new AssetQuery(PageSize, folder, Page: page), ct).ConfigureAwait(false);
            all.AddRange(result.Items);
            if (page * PageSize >= result.TotalCount)
            {
                return all;
            }
        }
    }

    private async ValueTask DeleteQuietlyAsync(AssetInfo asset, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await store.DeleteAsync(asset.Path, asset.Version, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is AssetNotFoundException or AssetConflictException)
        {
            LogAssetFailed(logger, ex, LogText.Clean(asset.Path.Value)); // gone or replaced meanwhile; the next generation settles it
        }
    }

    private static bool IsCrop(AssetInfo asset) =>
        asset.Path.Value.EndsWith("/" + VariantNaming.CropFileName, StringComparison.Ordinal);

    private sealed record Marker(string Hash);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The image '{Path}' could not be read for variant generation: {Failure}."
    )]
    private static partial void LogProbeFailed(ILogger logger, ImageProcessingFailure failure, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The variant '{Path}' could not be generated: {Failure}.")]
    private static partial void LogVariantFailed(ILogger logger, ImageProcessingFailure failure, string path);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Variant handling failed for '{Path}'; a later change or start retries it."
    )]
    private static partial void LogAssetFailed(ILogger logger, Exception exception, string path);
}
