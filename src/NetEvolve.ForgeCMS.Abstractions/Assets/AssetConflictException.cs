namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Thrown when the expected version does not match the stored version.</summary>
public sealed class AssetConflictException : Exception
{
    /// <summary>Gets the path of the conflicting asset.</summary>
    public AssetPath Path { get; }

    /// <summary>Initializes a new instance of the <see cref="AssetConflictException"/> class.</summary>
    /// <param name="path">The path of the conflicting asset.</param>
    public AssetConflictException(AssetPath path)
        : base($"The asset '{path}' was modified since it was read.") => Path = path;

    /// <summary>Initializes a new instance of the <see cref="AssetConflictException"/> class.</summary>
    public AssetConflictException() { }

    /// <summary>Initializes a new instance of the <see cref="AssetConflictException"/> class.</summary>
    /// <param name="message">The message.</param>
    public AssetConflictException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="AssetConflictException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The inner exception.</param>
    public AssetConflictException(string message, Exception innerException)
        : base(message, innerException) { }
}
