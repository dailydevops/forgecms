namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Thrown when a value is not a valid <see cref="AssetPath"/>.</summary>
public sealed class InvalidAssetPathException : Exception
{
    /// <summary>Gets the rejected value.</summary>
    public string? Value { get; }

    /// <summary>Initializes a new instance of the <see cref="InvalidAssetPathException"/> class.</summary>
    /// <param name="value">The rejected value.</param>
    /// <param name="reason">Optional reason.</param>
    public InvalidAssetPathException(string? value, string? reason = null)
        : base($"'{value}' is not a valid asset path.{(reason is null ? string.Empty : " " + reason)}") =>
        Value = value;

    /// <summary>Initializes a new instance of the <see cref="InvalidAssetPathException"/> class.</summary>
    public InvalidAssetPathException() { }

    /// <summary>Initializes a new instance of the <see cref="InvalidAssetPathException"/> class.</summary>
    /// <param name="message">The message.</param>
    public InvalidAssetPathException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="InvalidAssetPathException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public InvalidAssetPathException(string message, Exception innerException)
        : base(message, innerException) { }
}
