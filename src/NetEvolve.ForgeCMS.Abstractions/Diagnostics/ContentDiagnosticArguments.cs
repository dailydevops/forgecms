namespace NetEvolve.ForgeCMS.Abstractions.Diagnostics;

using System.Collections.Frozen;

/// <summary>
/// The named values of a diagnostic entry, from which a consumer builds a localized text. Bounded, plain data:
/// at most <see cref="MaxCount"/> arguments, names of 1 to <see cref="MaxNameLength"/> ASCII letters and digits
/// starting with a letter, values cleaned by <see cref="ContentDiagnosticText"/> and cut at <see cref="MaxValueLength"/>.
/// Two instances with the same names and values are equal.
/// </summary>
public sealed class ContentDiagnosticArguments : IEquatable<ContentDiagnosticArguments>
{
    /// <summary>The maximum number of arguments of one entry.</summary>
    public const int MaxCount = 6;

    /// <summary>The maximum length of an argument name.</summary>
    public const int MaxNameLength = 32;

    /// <summary>The maximum length of an argument value.</summary>
    public const int MaxValueLength = 200;

    private readonly FrozenDictionary<string, string> _values;

    private ContentDiagnosticArguments(FrozenDictionary<string, string> values) => _values = values;

    /// <summary>Gets the instance without arguments.</summary>
    public static ContentDiagnosticArguments Empty { get; } = new(FrozenDictionary<string, string>.Empty);

    /// <summary>Creates arguments; invalid names are left out, values are cleaned and cut, more than <see cref="MaxCount"/> are ignored.</summary>
    /// <param name="values">The name and value pairs, or <see langword="null"/>.</param>
    /// <returns>The bounded arguments.</returns>
    public static ContentDiagnosticArguments Create(IEnumerable<KeyValuePair<string, string>>? values)
    {
        if (values is null)
        {
            return Empty;
        }

        var kept = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in values)
        {
            if (kept.Count >= MaxCount)
            {
                break;
            }

            if (IsValidName(name) && !kept.ContainsKey(name))
            {
                kept[name] = Cut(ContentDiagnosticText.Clean(value));
            }
        }

        return kept.Count == 0 ? Empty : new(kept.ToFrozenDictionary(StringComparer.Ordinal));
    }

    /// <summary>Creates arguments from pairs.</summary>
    /// <param name="values">The name and value pairs.</param>
    /// <returns>The bounded arguments.</returns>
    public static ContentDiagnosticArguments Of(params (string Name, string Value)[] values) =>
        Create(values.Select(v => KeyValuePair.Create(v.Name, v.Value)));

    /// <summary>Gets the arguments as a read-only dictionary (ordinal names).</summary>
    public IReadOnlyDictionary<string, string> Values => _values;

    /// <inheritdoc/>
    public bool Equals(ContentDiagnosticArguments? other) =>
        other is not null
        && _values.Count == other._values.Count
        && _values.All(p =>
            other._values.TryGetValue(p.Key, out var v) && string.Equals(v, p.Value, StringComparison.Ordinal)
        );

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as ContentDiagnosticArguments);

    /// <inheritdoc/>
    public override int GetHashCode() => _values.Aggregate(0, (h, p) => h ^ HashCode.Combine(p.Key, p.Value));

    private static bool IsValidName(string? name) =>
        name is { Length: > 0 and <= MaxNameLength }
        && char.IsAsciiLetter(name[0])
        && name.All(char.IsAsciiLetterOrDigit);

    private static string Cut(string value) =>
        value.Length <= MaxValueLength ? value : value[..(MaxValueLength - 3)] + "...";
}
