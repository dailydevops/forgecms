namespace NetEvolve.ForgeCMS.Abstractions.Migration;

/// <summary>Describes a store an operator registered for migration. It carries no store instance.</summary>
public sealed record MigrationStoreDescriptor
{
    /// <summary>The maximum length of <see cref="Name"/>.</summary>
    public const int MaxNameLength = 64;

    /// <summary>Gets the name; unique per <see cref="Kind"/>, compared ordinally.</summary>
    public string Name { get; }

    /// <summary>Gets what the store holds.</summary>
    public MigrationStoreKind Kind { get; }

    /// <summary>Gets a short text for the operator, or <see langword="null"/>.</summary>
    public string? Description { get; }

    /// <summary>Initializes a new instance of the <see cref="MigrationStoreDescriptor"/> class.</summary>
    /// <param name="name">The name: not empty, no leading or trailing white space, no control characters, at most <see cref="MaxNameLength"/> characters.</param>
    /// <param name="kind">What the store holds.</param>
    /// <param name="description">An optional short text.</param>
    /// <exception cref="ArgumentException">The name is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not defined.</exception>
    public MigrationStoreDescriptor(string name, MigrationStoreKind kind, string? description = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > MaxNameLength || name.Trim().Length != name.Length || name.Any(char.IsControl))
        {
            throw new ArgumentException(
                $"The name must have at most {MaxNameLength} characters, no leading or trailing white space and no control characters.",
                nameof(name)
            );
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind.");
        }

        Name = name;
        Kind = kind;
        Description = description;
    }
}
