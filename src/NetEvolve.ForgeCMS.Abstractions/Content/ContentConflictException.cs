namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Thrown when the expected version does not match the stored version.</summary>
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
