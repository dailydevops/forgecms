namespace NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>The exception thrown when a migration names a store that is not registered.</summary>
public sealed class UnknownMigrationStoreException : ArgumentException
{
    /// <summary>Gets the unknown name.</summary>
    public string StoreName { get; } = string.Empty;

    /// <summary>Gets the kind that was looked up.</summary>
    public MigrationStoreKind Kind { get; }

    /// <summary>Initializes a new instance of the <see cref="UnknownMigrationStoreException"/> class.</summary>
    public UnknownMigrationStoreException() { }

    /// <summary>Initializes a new instance of the <see cref="UnknownMigrationStoreException"/> class.</summary>
    /// <param name="message">The message.</param>
    public UnknownMigrationStoreException(string message)
        : base(message) { }

    /// <summary>Initializes a new instance of the <see cref="UnknownMigrationStoreException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="innerException">The cause.</param>
    public UnknownMigrationStoreException(string message, Exception innerException)
        : base(message, innerException) { }

    /// <summary>Initializes a new instance of the <see cref="UnknownMigrationStoreException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="paramName">The parameter that carried the name.</param>
    public UnknownMigrationStoreException(string message, string? paramName)
        : base(message, paramName) { }

    /// <summary>Initializes a new instance of the <see cref="UnknownMigrationStoreException"/> class.</summary>
    /// <param name="message">The message.</param>
    /// <param name="paramName">The parameter that carried the name.</param>
    /// <param name="innerException">The cause.</param>
    public UnknownMigrationStoreException(string message, string? paramName, Exception innerException)
        : base(message, paramName, innerException) { }

    /// <summary>Initializes a new instance of the <see cref="UnknownMigrationStoreException"/> class.</summary>
    /// <param name="storeName">The unknown name.</param>
    /// <param name="kind">The kind that was looked up.</param>
    /// <param name="parameterName">The parameter that carried the name.</param>
    public UnknownMigrationStoreException(string storeName, MigrationStoreKind kind, string parameterName)
        : base($"No {kind} store is registered for migration under the name '{storeName}'.", parameterName)
    {
        StoreName = storeName;
        Kind = kind;
    }
}
