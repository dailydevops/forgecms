namespace NetEvolve.ForgeCMS.FlatFile.Configuration;

/// <summary>The exception thrown when <c>forgecms.yaml</c> is missing or invalid.</summary>
public sealed class SiteConfigurationException : Exception
{
    /// <summary>Gets the path of the configuration file.</summary>
    public string FilePath { get; }

    /// <summary>Gets the one-based line of the problem, or 0 when it has no position.</summary>
    public int Line { get; }

    /// <summary>Gets the one-based column of the problem, or 0 when it has no position.</summary>
    public int Column { get; }

    /// <summary>Initializes a new instance of the <see cref="SiteConfigurationException"/> class.</summary>
    public SiteConfigurationException()
        : this(string.Empty, 0, 0, "The site configuration is invalid.") { }

    /// <summary>Initializes a new instance of the <see cref="SiteConfigurationException"/> class.</summary>
    /// <param name="message">The message.</param>
    public SiteConfigurationException(string message)
        : this(string.Empty, 0, 0, message) { }

    /// <summary>Initializes a new instance of the <see cref="SiteConfigurationException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public SiteConfigurationException(string message, Exception innerException)
        : this(string.Empty, 0, 0, message, innerException) { }

    /// <summary>Initializes a new instance of the <see cref="SiteConfigurationException"/> class.</summary>
    /// <param name="filePath">The path of the configuration file.</param>
    /// <param name="line">The one-based line, or 0 when unknown.</param>
    /// <param name="column">The one-based column, or 0 when unknown.</param>
    /// <param name="reason">What is wrong.</param>
    /// <param name="innerException">The cause, if any.</param>
    public SiteConfigurationException(
        string filePath,
        int line,
        int column,
        string reason,
        Exception? innerException = null
    )
        : base($"{filePath}({line},{column}): {reason}", innerException)
    {
        FilePath = filePath;
        Line = line;
        Column = column;
    }
}
