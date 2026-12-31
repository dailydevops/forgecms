namespace NetEvolve.ForgeCMS.Admin.Crop;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Audit;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Placements;
using NetEvolve.ForgeCMS.Abstractions.Processing;
using NetEvolve.ForgeCMS.Abstractions.Variants;
using NetEvolve.ForgeCMS.Admin.Assets;
using NetEvolve.ForgeCMS.Admin.Shell;

/// <summary>
/// Loads an image for the crop editor and saves the crop of one placement. The actor needs the right to replace assets (upload and
/// edit-any), which is asked again on every call; the page only hides what the actor cannot do. The size of the image is read from the image
/// itself on every call and the crop is validated against it, so a crop made for an older version of the image is never stored. Results
/// carry a message key, never exception text.
/// A stored crop is audited here: it is derived data, so no change event is raised for it.
/// </summary>
internal sealed partial class CropWorkflow(
    IAssetStore store,
    IAssetCropService crops,
    IPlacementCatalog placements,
    ICurrentActorService actors,
    ICmsAuthorizer authorizer,
    IAuditStore audit,
    TimeProvider time,
    ILogger<CropWorkflow> logger,
    IAssetProcessor? processor = null
)
{
    internal static readonly string[] ErrorKeys =
    [
        "NotPermitted",
        "CropNotFound",
        "CropUnavailable",
        "CropImageUnreadable",
        "CropUnknownPlacement",
        "CropSaveFailed",
        "CropNotANumber",
        CropMath.TooSmall,
        CropMath.OutOfBounds,
        CropMath.WrongRatio,
    ];

    /// <summary>The placements an author can crop for, ordered by name.</summary>
    internal IReadOnlyList<Placement> Placements => placements.All;

    /// <summary>May the current actor change assets? The same right as replacing an asset.</summary>
    internal async ValueTask<bool> AllowedAsync(CancellationToken ct) =>
        await AdminAccess.AllowedAsync(actors, authorizer, CmsRight.UploadAsset, ct).ConfigureAwait(false)
        && await AdminAccess.AllowedAsync(actors, authorizer, CmsRight.EditAny, ct).ConfigureAwait(false);

    /// <summary>Reads the size of the image and its saved crops.</summary>
    /// <param name="path">The path from the address; anything but the path of an existing image is answered with <c>CropNotFound</c>.</param>
    /// <param name="ct">The cancellation token.</param>
    internal async ValueTask<CropLoad> LoadAsync(string? path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!await AllowedAsync(ct).ConfigureAwait(false))
        {
            return CropLoad.Fail("NotPermitted");
        }

        try
        {
            var (asset, _, width, height, error) = await ReadAsync(path, ct).ConfigureAwait(false);
            return asset is null
                ? CropLoad.Fail(error!)
                : new CropLoad(
                    asset,
                    width,
                    height,
                    await crops.GetCropsAsync(asset.Value, ct).ConfigureAwait(false),
                    null
                );
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            LogFailure(logger, ex.GetType().Name);
            return CropLoad.Fail("CropNotFound");
        }
    }

    /// <summary>Validates the crop for the placement and the current image, stores it and queues the regeneration of the placement's variants.</summary>
    /// <returns>The key of the error, or <see langword="null"/> when the crop was saved.</returns>
    internal async ValueTask<string?> SaveAsync(string? path, string placementName, CropRect crop, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(crop);
        if (!await AllowedAsync(ct).ConfigureAwait(false))
        {
            return "NotPermitted";
        }

        if (!placements.TryGet(placementName ?? string.Empty, out var placement))
        {
            return "CropUnknownPlacement";
        }

        try
        {
            var (asset, assetId, width, height, error) = await ReadAsync(path, ct).ConfigureAwait(false);
            if (asset is null)
            {
                return error;
            }

            if (CropMath.Validate(crop, width, height, placement.AspectRatio) is { } invalid)
            {
                return invalid;
            }

            // Read before the save: the entry names whoever made the change.
            var actor = await actors.GetActorAsync(ct).ConfigureAwait(false);
            await crops.SaveCropAsync(asset.Value, placement.Name, crop, ct).ConfigureAwait(false);

            // The crop is stored at this point: a cancelled request must not drop the entry and a failing audit store
            // must not report the save as failed. No version: the original is unchanged and the crop service returns none.
            try
            {
                var target = $"{asset.Value.Value} (crop {placement.Name})";
                await audit
                    .AppendAsync(
                        new AuditEntry(
                            Guid.NewGuid().ToString("N"),
                            time.GetUtcNow(),
                            actor?.SubjectId,
                            AuditSource.Admin,
                            AuditAction.Updated,
                            AuditTargetType.Asset,
                            target.Length <= AuditEntry.MaxTargetLength ? target : asset.Value.Value,
                            assetId,
                            null
                        ),
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                LogAuditFailure(logger, ex.GetType().Name);
            }

            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            LogFailure(logger, ex.GetType().Name);
            return "CropSaveFailed";
        }
    }

    // The asset must be an original image below media/, and the processor tells its size (the upright image, as the variants see it).
    private async ValueTask<(AssetPath? Asset, string? Id, int Width, int Height, string? Error)> ReadAsync(
        string? path,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (
            !AssetPath.TryCreate(path, out var asset)
            || !asset.Value.StartsWith("media/", StringComparison.Ordinal)
            || asset.Value.Split('/').Contains("_variants")
            || await store.GetAsync(asset, ct).ConfigureAwait(false) is not { } handle
            || !AssetReference.IsImage(handle.Info.ContentType)
        )
        {
            return (null, null, 0, 0, "CropNotFound");
        }

        if (processor is null)
        {
            return (null, null, 0, 0, "CropUnavailable");
        }

        var stream = await handle.OpenReadAsync(ct).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            // A low-quality JPEG keeps the probe cheap; the result is only used for the size.
            var probe = await processor
                .ConvertAsync(
                    stream,
                    new ConvertRequest(new ImageOutputOptions { Format = ImageFormat.Jpeg, Quality = 1 }),
                    ct
                )
                .ConfigureAwait(false);
            return probe.IsSuccess
                ? (asset, handle.Info.Id.ToString(), probe.Width, probe.Height, null)
                : (null, null, 0, 0, "CropImageUnreadable");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A crop action failed ({ExceptionType}).")]
    private static partial void LogFailure(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A saved crop could not be audited ({ExceptionType}).")]
    private static partial void LogAuditFailure(ILogger logger, string exceptionType);
}
