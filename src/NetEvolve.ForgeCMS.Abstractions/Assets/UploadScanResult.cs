namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>The answer of an <see cref="IUploadScanner"/>. The default value is not clean.</summary>
/// <param name="IsClean"><see langword="true"/> when the upload may be stored.</param>
/// <param name="Reason">
/// Why the upload is not clean. It is data of the scanner: the core cuts it, removes control characters and writes it only
/// to the log, never to a user.
/// </param>
public readonly record struct UploadScanResult(bool IsClean, string? Reason = null);
