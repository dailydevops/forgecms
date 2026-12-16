namespace NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>Thrown when a value is not a valid <see cref="ContentPath"/>.</summary>
public sealed class InvalidContentPathException : Exception
{
    /// <summary>Gets the rejected value.</summary>
    public string? Value { get; }

    /// <summary>Initializes a new instance of the <see cref="InvalidContentPathException"/> class.</summary>
    /// <param name="value">The rejected value.</param>
    /// <param name="reason">Optional reason.</param>
    public InvalidContentPathException(string? value, string? reason = null)
        : base($"'{value}' is not a valid content path.{(reason is null ? string.Empty : " " + reason)}") =>
        Value = value;

    /// <summary>Initializes a new instance of the <see cref="InvalidContentPathException"/> class.</summary>
    public InvalidContentPathException() { }

    /// <summary>Initializes a new instance of the <see cref="InvalidContentPathException"/> class.</summary>
    /// <param name="message">The message.</param>
    public InvalidContentPathException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="InvalidContentPathException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public InvalidContentPathException(string message, Exception innerException)
        : base(message, innerException) { }
}
