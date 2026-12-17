namespace NetEvolve.ForgeCMS.FlatFile.Lookup;

/// <summary>Two files of a collection resolve to the same URL where precedence does not apply.</summary>
public sealed class ContentIndexException : Exception
{
    /// <summary>Gets the conflicting file paths relative to the collection folder.</summary>
    public IReadOnlyList<string> Files { get; } = [];

    /// <summary>Initializes a new instance of the <see cref="ContentIndexException"/> class.</summary>
    public ContentIndexException() { }

    /// <summary>Initializes a new instance of the <see cref="ContentIndexException"/> class.</summary>
    /// <param name="message">The message.</param>
    public ContentIndexException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="ContentIndexException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public ContentIndexException(string message, Exception innerException)
        : base(message, innerException) { }

    /// <summary>Initializes a new instance of the <see cref="ContentIndexException"/> class.</summary>
    /// <param name="route">The route claimed twice.</param>
    /// <param name="files">The conflicting files.</param>
    public ContentIndexException(string route, IReadOnlyList<string> files)
        : base($"Route '{route}' is served by several files: {string.Join(", ", files)}.") => Files = files;
}
