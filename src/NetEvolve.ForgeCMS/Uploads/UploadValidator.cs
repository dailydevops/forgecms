namespace NetEvolve.ForgeCMS.Uploads;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;

/// <summary>
/// The content check every <c>SaveAsset</c> passes before the store: path, size, file type by signature, scanners.
/// It validates and never renames. Nothing leaves it except the verified bytes and the media type derived from them.
/// </summary>
internal sealed partial class UploadValidator(
    IOptions<ForgeCmsOptions> options,
    ILogger<UploadValidator> logger,
    IEnumerable<IUploadScanner> scanners
)
{
    private const string MediaPrefix = "media/";

    // Longest scanner reason that reaches the log.
    private const int MaxReasonLength = 200;

    private const int InitialBufferSize = 16 * 1024;

    internal async ValueTask<ValidatedUpload> ValidateAsync(AssetPath path, Stream content, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        ct.ThrowIfCancellationRequested();
        var settings = options.Value.Uploads;

        if (!path.Value.StartsWith(MediaPrefix, StringComparison.Ordinal))
        {
            throw Refuse(path, UploadRejectionReason.PathNotAllowed);
        }

        if (!UploadSignatures.TryGetExpected(path.Value, out var kind))
        {
            throw Refuse(path, UploadRejectionReason.UnsupportedType);
        }

        var (buffer, length) = await ReadBoundedAsync(path, content, settings.MaxBytes, ct).ConfigureAwait(false);
        if (!UploadSignatures.Matches(kind, buffer.AsSpan(0, length)))
        {
            throw Refuse(path, UploadRejectionReason.SignatureMismatch);
        }

        var contentType = UploadSignatures.ContentTypeOf(kind);
        foreach (var scanner in scanners)
        {
            await ScanAsync(scanner, path, contentType, buffer, length, settings.ScannerTimeout, ct)
                .ConfigureAwait(false);
        }

        return new ValidatedUpload(buffer, length, contentType);
    }

    // Reads at most limit + 1 bytes into memory; one byte more than the limit is enough to know it is too large.
    private async ValueTask<(byte[] Buffer, int Length)> ReadBoundedAsync(
        AssetPath path,
        Stream content,
        long maxBytes,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        var cap = (int)(maxBytes + 1);
        var initial = InitialBufferSize;
        if (content.CanSeek)
        {
            var remaining = content.Length - content.Position;
            if (remaining > maxBytes)
            {
                throw Refuse(path, UploadRejectionReason.TooLarge);
            }

            initial = (int)Math.Max(remaining, 1);
        }

        var buffer = new byte[Math.Min(initial, cap)];
        var total = 0;
        while (total < cap)
        {
            if (total == buffer.Length)
            {
                Array.Resize(ref buffer, (int)Math.Min((long)buffer.Length * 2, cap));
            }

            var read = await content.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total > maxBytes ? throw Refuse(path, UploadRejectionReason.TooLarge) : (buffer, total);
    }

    private async ValueTask ScanAsync(
        IUploadScanner scanner,
        AssetPath path,
        string contentType,
        byte[] buffer,
        int length,
        TimeSpan timeout,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        UploadScanResult result;
        try
        {
            // The scanner gets its own stream, so what it does with it cannot change what is stored. It is cancelled when the
            // time is up; one that ignores the token is abandoned after the timeout all the same.
            using var scanCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            scanCts.CancelAfter(timeout);
            using var stream = new MemoryStream(buffer, 0, length, writable: false);
            result = await scanner
                .ScanAsync(path, contentType, stream, scanCts.Token)
                .AsTask()
                .WaitAsync(timeout, ct)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            LogScannerFailed(logger, Clean(path), scanner.GetType().Name, ex);
            throw new UploadRejectedException(UploadRejectionReason.ScannerUnavailable, ex);
        }

        if (!result.IsClean)
        {
            var reason = ContentDiagnosticText.Clean(result.Reason);
            LogScannerRejected(
                logger,
                Clean(path),
                scanner.GetType().Name,
                reason.Length > MaxReasonLength ? reason[..MaxReasonLength] : reason
            );
            throw new UploadRejectedException(UploadRejectionReason.ScannerRejected);
        }
    }

    private UploadRejectedException Refuse(AssetPath path, UploadRejectionReason reason)
    {
        LogRefused(logger, Clean(path), reason);
        return new UploadRejectedException(reason);
    }

    private static string Clean(AssetPath path) => ContentDiagnosticText.Clean(path.Value);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The upload to '{Path}' was refused: {Reason}.")]
    private static partial void LogRefused(ILogger logger, string path, UploadRejectionReason reason);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "The upload to '{Path}' was refused: scanner {Scanner} found it not clean ({Reason})."
    )]
    private static partial void LogScannerRejected(ILogger logger, string path, string scanner, string reason);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "The upload to '{Path}' was refused: scanner {Scanner} failed or did not answer in time."
    )]
    private static partial void LogScannerFailed(ILogger logger, string path, string scanner, Exception exception);
}
