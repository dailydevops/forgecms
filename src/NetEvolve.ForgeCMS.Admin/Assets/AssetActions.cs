namespace NetEvolve.ForgeCMS.Admin.Assets;

using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Authorization;
using NetEvolve.ForgeCMS.Abstractions.Messaging;
using NetEvolve.Pulse.Extensibility;

/// <summary>
/// The upload and replace actions of the assets page. Each one checks the right of the current actor itself (the page only hides what a role
/// cannot do), builds the stored name on the server from the client name, and sends <see cref="SaveAsset"/>, which the core checks again
/// (permission and content). Results carry a message key, never exception text.
/// </summary>
internal sealed partial class AssetActions(
    IMediator mediator,
    IAssetStore store,
    ICurrentActorService actors,
    ICmsAuthorizer authorizer,
    IServiceProvider services,
    ILogger<AssetActions> logger
)
{
    /// <summary>How many names (the plain one and counter suffixes <c>-2</c> to <c>-N</c>) an upload tries before it gives up.</summary>
    internal const int MaxNameAttempts = 20;

    internal static readonly string[] ErrorKeys =
    [
        "NotPermitted",
        "ReplaceConflict",
        "ReplaceGone",
        "NameTaken",
        "UploadsUnavailable",
        "UploadFailed",
        "OneFileOnly",
        "LoadFailed",
        "DeleteConflict",
        "DeleteGone",
        "DeleteFailed",
    ];

    internal static string ReasonKey(UploadRejectionReason reason) => $"Rejected{reason}";

    /// <summary>What the current actor may do with assets: upload (every role) and replace (edit-any).</summary>
    internal async ValueTask<(bool CanUpload, bool CanReplace)> ReadRightsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var actor = await actors.GetActorAsync(ct).ConfigureAwait(false);
            if (actor is null)
            {
                return (false, false);
            }

            var upload = await authorizer.HasPermissionAsync(actor, CmsRight.UploadAsset, ct).ConfigureAwait(false);
            var replace =
                upload && await authorizer.HasPermissionAsync(actor, CmsRight.EditAny, ct).ConfigureAwait(false);
            return (upload, replace);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return (false, false);
        }
    }

    /// <summary>Whether the current actor may delete assets (admin only); any failure reading the actor means no.</summary>
    internal async ValueTask<bool> ReadCanDeleteAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var actor = await actors.GetActorAsync(ct).ConfigureAwait(false);
            return actor is not null
                && await authorizer.HasPermissionAsync(actor, CmsRight.DeleteAsset, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>
    /// Asks which content uses the asset. <see langword="null"/> means unknown: no <see cref="IAssetUsage"/> is registered or the query failed.
    /// </summary>
    internal async ValueTask<AssetUsageResult?> FindUsageAsync(AssetPath path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (services.GetService(typeof(IAssetUsage)) is not IAssetUsage usage)
        {
            return null;
        }

        try
        {
            return await usage.FindAsync(path, IAssetUsage.MaxLimit, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            LogFailure(logger, ex.GetType().Name);
            return null;
        }
    }

    /// <summary>Deletes the asset with the version the list showed; needs the delete right, which the core checks again.</summary>
    internal async Task<AssetActionResult> DeleteAsync(AssetInfo current, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(current);
        if (!await ReadCanDeleteAsync(ct).ConfigureAwait(false))
        {
            return AssetActionResult.Fail("NotPermitted");
        }

        try
        {
            _ = await mediator
                .SendAsync<DeleteAsset, Void>(new DeleteAsset(current.Path, current.Version), ct)
                .ConfigureAwait(false);
            return AssetActionResult.Ok(current.Path);
        }
        catch (PermissionDeniedException)
        {
            return AssetActionResult.Fail("NotPermitted");
        }
        catch (AssetConflictException)
        {
            return AssetActionResult.Fail("DeleteConflict");
        }
        catch (AssetNotFoundException)
        {
            return AssetActionResult.Fail("DeleteGone");
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            LogFailure(logger, ex.GetType().Name);
            return AssetActionResult.Fail("DeleteFailed");
        }
    }

    /// <summary>Uploads one file as a new asset below <c>media/</c>; a taken name gets a counter suffix, nothing is replaced.</summary>
    /// <param name="clientName">The file name the browser sent; only used to build the stored name.</param>
    /// <param name="size">The size the browser announced.</param>
    /// <param name="open">Opens the content with the given maximum size (the browser stream enforces it while reading).</param>
    /// <param name="ct">The cancellation token.</param>
    internal async Task<AssetActionResult> UploadAsync(
        string clientName,
        long size,
        Func<long, Stream> open,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(clientName);
        ArgumentNullException.ThrowIfNull(open);
        if (!(await ReadRightsAsync(ct).ConfigureAwait(false)).CanUpload)
        {
            return AssetActionResult.Fail("NotPermitted");
        }

        if (Limit() is not { } max)
        {
            return AssetActionResult.Fail("UploadsUnavailable");
        }

        if (size > max)
        {
            return AssetActionResult.Fail(ReasonKey(UploadRejectionReason.TooLarge));
        }

        var name = UploadNameNormalizer.NormalizeFileName(clientName);
        var dot = name.AsSpan().LastIndexOf('.');
        var (stem, extension) = dot < 0 ? (name, string.Empty) : (name[..dot], name[dot..]);
        for (var attempt = 1; attempt <= MaxNameAttempts; attempt++)
        {
            var suffix = attempt == 1 ? string.Empty : $"-{attempt}";
            var room = UploadNameNormalizer.MaxNameLength - extension.Length - suffix.Length;
            var candidate = (stem.Length > room ? stem[..room] : stem) + suffix + extension;
            if (!UploadNameNormalizer.TryBuildPath(null, candidate, out var path))
            {
                break;
            }

            if (await store.GetAsync(path, ct).ConfigureAwait(false) is not null)
            {
                continue;
            }

            var result = await SaveAsync(path, null, max, open, ct).ConfigureAwait(false);
            if (result.ErrorKey != "NameTaken")
            {
                return result;
            }
        }

        return AssetActionResult.Fail("NameTaken");
    }

    /// <summary>Replaces an existing asset with the expected version of <paramref name="current"/>; needs the edit-any right.</summary>
    internal async Task<AssetActionResult> ReplaceAsync(
        AssetInfo current,
        long size,
        Func<long, Stream> open,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(open);
        if (!(await ReadRightsAsync(ct).ConfigureAwait(false)).CanReplace)
        {
            return AssetActionResult.Fail("NotPermitted");
        }

        if (Limit() is not { } max)
        {
            return AssetActionResult.Fail("UploadsUnavailable");
        }

        return size > max
            ? AssetActionResult.Fail(ReasonKey(UploadRejectionReason.TooLarge))
            : await SaveAsync(current.Path, current.Version, max, open, ct).ConfigureAwait(false);
    }

    // Fail closed: no registered limit (or a nonsensical one) means no upload.
    private long? Limit() =>
        services.GetService(typeof(IUploadLimits)) is IUploadLimits { MaxBytes: > 0 } l ? l.MaxBytes : null;

    private async Task<AssetActionResult> SaveAsync(
        AssetPath path,
        AssetVersion? expected,
        long max,
        Func<long, Stream> open,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            using var content = open(max);
            // The content type the client claims is not used; the core derives it from the verified signature.
            var saved = await mediator
                .SendAsync<SaveAsset, AssetInfo>(new SaveAsset(path, content, "application/octet-stream", expected), ct)
                .ConfigureAwait(false);
            return AssetActionResult.Ok(saved.Path);
        }
        catch (UploadRejectedException ex)
        {
            return AssetActionResult.Fail(ReasonKey(ex.Reason));
        }
        catch (PermissionDeniedException)
        {
            return AssetActionResult.Fail("NotPermitted");
        }
        catch (AssetConflictException)
        {
            return AssetActionResult.Fail(expected is null ? "NameTaken" : "ReplaceConflict");
        }
        catch (AssetNotFoundException)
        {
            return AssetActionResult.Fail("ReplaceGone");
        }
        catch (IOException)
        {
            // The browser stream throws when the client sends more than the limit.
            return AssetActionResult.Fail(ReasonKey(UploadRejectionReason.TooLarge));
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            LogFailure(logger, ex.GetType().Name);
            return AssetActionResult.Fail("UploadFailed");
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An asset action failed ({ExceptionType}).")]
    private static partial void LogFailure(ILogger logger, string exceptionType);
}
