namespace NetEvolve.ForgeCMS.Abstractions.Assets;

using System.Diagnostics.CodeAnalysis;

/// <summary>
/// Relative, forward-slash separated path of an asset. Rejects empty values, a leading slash,
/// backslashes, empty segments and the <c>.</c> and <c>..</c> segments. Equality is ordinal and case-sensitive.
/// </summary>
public readonly record struct AssetPath
{
    /// <summary>Gets the path value.</summary>
    public string Value { get; }

    /// <summary>Initializes a new instance of the <see cref="AssetPath"/> struct.</summary>
    /// <param name="value">The path value.</param>
    /// <exception cref="InvalidAssetPathException"><paramref name="value"/> is not a valid asset path.</exception>
    public AssetPath(string value)
    {
        if (!IsValid(value))
        {
            throw new InvalidAssetPathException(value);
        }

        Value = value;
    }

    /// <summary>Tries to create a <see cref="AssetPath"/> without throwing.</summary>
    /// <param name="value">The path value.</param>
    /// <param name="path">The created path, or the default value when invalid.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is valid.</returns>
    public static bool TryCreate([NotNullWhen(true)] string? value, out AssetPath path)
    {
        if (IsValid(value))
        {
            path = new AssetPath(value);
            return true;
        }

        path = default;
        return false;
    }

    /// <inheritdoc/>
    public override string ToString() => Value ?? string.Empty;

    private static bool IsValid([NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Contains('\\', StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var segment in value.Split('/'))
        {
            if (segment.Length == 0 || segment is "." or "..")
            {
                return false;
            }
        }

        return true;
    }
}
