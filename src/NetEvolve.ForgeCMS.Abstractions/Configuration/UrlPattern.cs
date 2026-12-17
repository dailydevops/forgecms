namespace NetEvolve.ForgeCMS.Abstractions.Configuration;

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

/// <summary>
/// URL pattern of a collection. It starts with <c>/</c>, contains no backslash or space, no empty, <c>.</c> or
/// <c>..</c> segment, and exactly one placeholder, either <c>{path}</c> or <c>{slug}</c>.
/// </summary>
public readonly partial record struct UrlPattern
{
    /// <summary>Gets the pattern value.</summary>
    public string Value { get; }

    /// <summary>Initializes a new instance of the <see cref="UrlPattern"/> struct.</summary>
    /// <param name="value">The pattern value.</param>
    /// <exception cref="ArgumentException"><paramref name="value"/> is not a valid URL pattern.</exception>
    public UrlPattern(string value)
    {
        if (!IsValid(value))
        {
            throw new ArgumentException($"'{value}' is not a valid URL pattern.", nameof(value));
        }

        Value = value;
    }

    /// <summary>Tries to create a <see cref="UrlPattern"/> without throwing.</summary>
    /// <param name="value">The pattern value.</param>
    /// <param name="pattern">The created pattern, or the default value when invalid.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is valid.</returns>
    public static bool TryCreate([NotNullWhen(true)] string? value, out UrlPattern pattern)
    {
        if (IsValid(value))
        {
            pattern = new UrlPattern(value);
            return true;
        }

        pattern = default;
        return false;
    }

    /// <inheritdoc/>
    public override string ToString() => Value ?? string.Empty;

    private static bool IsValid([NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value) || value[0] != '/' || value.AsSpan().ContainsAny('\\', ' '))
        {
            return false;
        }

        foreach (var segment in value[1..].Split('/'))
        {
            if (segment.Length == 0 || segment is "." or "..")
            {
                return false;
            }
        }

        var matches = PlaceholderRegex().Matches(value);
        return matches.Count == 1
            && matches[0].Value is "{path}" or "{slug}"
            && !PlaceholderRegex().Replace(value, string.Empty).AsSpan().ContainsAny('{', '}');
    }

    [GeneratedRegex(@"\{[^{}]*\}")]
    private static partial Regex PlaceholderRegex();
}
