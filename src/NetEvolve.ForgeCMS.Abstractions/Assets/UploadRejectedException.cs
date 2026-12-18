namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>
/// An upload (<c>SaveAsset</c>) was refused by the content check. Nothing was stored. The message is fixed text and never
/// carries data of the request; callers show a localized text chosen by <see cref="Reason"/>.
/// </summary>
public sealed class UploadRejectedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="UploadRejectedException"/> class.</summary>
    public UploadRejectedException()
        : this(UploadRejectionReason.UnsupportedType) { }

    /// <summary>Initializes a new instance of the <see cref="UploadRejectedException"/> class.</summary>
    /// <param name="message">The message.</param>
    public UploadRejectedException(string message)
        : base(message) => Reason = UploadRejectionReason.UnsupportedType;

    /// <summary>Initializes a new instance of the <see cref="UploadRejectedException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public UploadRejectedException(string message, Exception innerException)
        : base(message, innerException) => Reason = UploadRejectionReason.UnsupportedType;

    /// <summary>Initializes a new instance of the <see cref="UploadRejectedException"/> class.</summary>
    /// <param name="reason">The fixed reason.</param>
    /// <param name="innerException">The cause, if any.</param>
    public UploadRejectedException(UploadRejectionReason reason, Exception? innerException = null)
        : base($"The upload was refused ({reason}).", innerException) => Reason = reason;

    /// <summary>Gets the fixed reason.</summary>
    public UploadRejectionReason Reason { get; }
}
