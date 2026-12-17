namespace NetEvolve.ForgeCMS.FlatFile.Content;

/// <summary>The front matter of a file is invalid.</summary>
public sealed class FrontMatterException : Exception
{
    /// <summary>Gets the 1-based line in the file, or 0 when unknown.</summary>
    public int Line { get; }

    /// <summary>Gets the 1-based column in the file, or 0 when unknown.</summary>
    public int Column { get; }

    /// <summary>Initializes a new instance of the <see cref="FrontMatterException"/> class.</summary>
    public FrontMatterException() { }

    /// <summary>Initializes a new instance of the <see cref="FrontMatterException"/> class.</summary>
    /// <param name="message">The message.</param>
    public FrontMatterException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="FrontMatterException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public FrontMatterException(string message, Exception innerException)
        : base(message, innerException) { }

    /// <summary>Initializes a new instance of the <see cref="FrontMatterException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="line">The 1-based line in the file.</param>
    /// <param name="column">The 1-based column in the file.</param>
    /// <param name="innerException">The inner exception, if any.</param>
    public FrontMatterException(string message, int line, int column, Exception? innerException = null)
        : base(message, innerException)
    {
        Line = line;
        Column = column;
    }
}
