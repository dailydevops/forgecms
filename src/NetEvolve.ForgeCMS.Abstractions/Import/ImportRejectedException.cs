namespace NetEvolve.ForgeCMS.Abstractions.Import;

/// <summary>The import service refused a request before any importer ran.</summary>
public sealed class ImportRejectedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="ImportRejectedException"/> class.</summary>
    public ImportRejectedException() { }

    /// <summary>Initializes a new instance of the <see cref="ImportRejectedException"/> class.</summary>
    /// <param name="message">The message.</param>
    public ImportRejectedException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="ImportRejectedException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public ImportRejectedException(string message, Exception innerException)
        : base(message, innerException) { }

    /// <summary>Initializes a new instance of the <see cref="ImportRejectedException"/> class.</summary>
    /// <param name="reason">Why the request was refused.</param>
    public ImportRejectedException(ImportRejectionReason reason)
        : base($"The import was refused: {reason}.") => Reason = reason;

    /// <summary>Gets why the request was refused.</summary>
    public ImportRejectionReason Reason { get; }
}
