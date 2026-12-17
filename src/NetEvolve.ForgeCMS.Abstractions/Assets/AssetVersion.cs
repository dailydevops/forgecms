namespace NetEvolve.ForgeCMS.Abstractions.Assets;

/// <summary>Opaque, non-empty version token of an asset. The contract fixes no format.</summary>
public readonly record struct AssetVersion
{
    /// <summary>Gets the token value.</summary>
    public string Value { get; }

    /// <summary>Initializes a new instance of the <see cref="AssetVersion"/> struct.</summary>
    /// <param name="value">The token; must not be null, empty or whitespace.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is null, empty or whitespace.</exception>
    public AssetVersion(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value;
    }

    /// <inheritdoc/>
    public override string ToString() => Value ?? string.Empty;
}
