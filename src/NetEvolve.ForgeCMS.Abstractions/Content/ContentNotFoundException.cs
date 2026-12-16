namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Thrown when a write targets a content item that does not exist.</summary>
public sealed class ContentNotFoundException : Exception
{
    /// <summary>Gets the path of the missing item.</summary>
    public ContentPath Path { get; }

    /// <summary>Initializes a new instance of the <see cref="ContentNotFoundException"/> class.</summary>
    /// <param name="path">The path of the missing item.</param>
    public ContentNotFoundException(ContentPath path)
        : base($"The content '{path}' does not exist.") => Path = path;

    /// <summary>Initializes a new instance of the <see cref="ContentNotFoundException"/> class.</summary>
    public ContentNotFoundException() { }

    /// <summary>Initializes a new instance of the <see cref="ContentNotFoundException"/> class.</summary>
    /// <param name="message">The message.</param>
    public ContentNotFoundException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="ContentNotFoundException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public ContentNotFoundException(string message, Exception innerException)
        : base(message, innerException) { }
}
