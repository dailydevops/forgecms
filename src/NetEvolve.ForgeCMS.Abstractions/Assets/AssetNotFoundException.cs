namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Thrown when a write targets an asset that does not exist.</summary>
public sealed class AssetNotFoundException : Exception
{
    /// <summary>Gets the path of the missing asset.</summary>
    public AssetPath Path { get; }

    /// <summary>Initializes a new instance of the <see cref="AssetNotFoundException"/> class.</summary>
    /// <param name="path">The path of the missing asset.</param>
    public AssetNotFoundException(AssetPath path)
        : base($"The asset '{path}' does not exist.") => Path = path;

    /// <summary>Initializes a new instance of the <see cref="AssetNotFoundException"/> class.</summary>
    public AssetNotFoundException() { }

    /// <summary>Initializes a new instance of the <see cref="AssetNotFoundException"/> class.</summary>
    /// <param name="message">The message.</param>
    public AssetNotFoundException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="AssetNotFoundException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public AssetNotFoundException(string message, Exception innerException)
        : base(message, innerException) { }
}
