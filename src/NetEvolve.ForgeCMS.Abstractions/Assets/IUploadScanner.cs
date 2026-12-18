namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>
/// Extension point for a virus or content scanner that the host supplies. Every registered scanner sees each
/// <c>SaveAsset</c> after the size and file type checks and before the asset store; all of them must pass.
/// Without a registered scanner nothing is scanned. A scanner that throws, or that does not answer within
/// <c>ForgeCmsOptions.Uploads.ScannerTimeout</c>, refuses the upload (fail closed); a cancellation of the caller still
/// propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IUploadScanner
{
    /// <summary>Scans one upload.</summary>
    /// <param name="path">The target path of the asset.</param>
    /// <param name="contentType">The media type derived from the verified file signature, not the one the client claimed.</param>
    /// <param name="content">A readable, seekable stream positioned at the start of the complete content. Owned by the core.</param>
    /// <param name="cancellationToken">The cancellation token; it is cancelled when the timeout elapses.</param>
    /// <returns>Whether the content is clean, with a reason when it is not.</returns>
    ValueTask<UploadScanResult> ScanAsync(
        AssetPath path,
        string contentType,
        Stream content,
        CancellationToken cancellationToken
    );
}
