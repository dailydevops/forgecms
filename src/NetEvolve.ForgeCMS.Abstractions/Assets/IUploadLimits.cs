namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>
/// Read-only view of the upload size limit, for callers that offer uploads (the admin, plugins) and must stop reading a too
/// large file early. The core registers it from <c>ForgeCmsOptions.Uploads.MaxBytes</c>. The limit itself is enforced by the
/// core for every <c>SaveAsset</c>; this contract only tells the caller the number.
/// </summary>
public interface IUploadLimits
{
    /// <summary>Gets the largest accepted upload in bytes.</summary>
    long MaxBytes { get; }
}
