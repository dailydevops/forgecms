namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Why an upload was refused. The value is a fixed key for localized messages.</summary>
public enum UploadRejectionReason
{
    /// <summary>The path is not below <c>media/</c>.</summary>
    PathNotAllowed,

    /// <summary>The content is larger than <c>ForgeCmsOptions.Uploads.MaxBytes</c>.</summary>
    TooLarge,

    /// <summary>The file extension is not one of the allowed types (PNG, JPEG, GIF, WebP, AVIF, PDF; never SVG).</summary>
    UnsupportedType,

    /// <summary>The leading bytes do not match the signature of the type the extension names, or the file is truncated.</summary>
    SignatureMismatch,

    /// <summary>A scanner found the content not clean.</summary>
    ScannerRejected,

    /// <summary>A scanner threw or did not answer in time.</summary>
    ScannerUnavailable,
}
