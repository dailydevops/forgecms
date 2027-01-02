namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>
/// Thrown when a write conflicts with the stored content: the expected version does not match the stored version, or, on
/// save, another file already holds the page in the same language. In the second case the stored version of
/// <see cref="Path"/> still is the expected one, and saving it again fails until one of the two files is removed.
/// </summary>
public sealed class ContentConflictException : Exception
{
    /// <summary>Gets the path of the conflicting item.</summary>
    public ContentPath Path { get; }

    /// <summary>Initializes a new instance of the <see cref="ContentConflictException"/> class.</summary>
    /// <param name="path">The path of the conflicting item.</param>
    public ContentConflictException(ContentPath path)
        : base($"The content '{path}' was modified since it was read.") => Path = path;

    /// <summary>Initializes a new instance of the <see cref="ContentConflictException"/> class.</summary>
    public ContentConflictException() { }

    /// <summary>Initializes a new instance of the <see cref="ContentConflictException"/> class.</summary>
    /// <param name="message">The message.</param>
    public ContentConflictException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="ContentConflictException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public ContentConflictException(string message, Exception innerException)
        : base(message, innerException) { }
}
