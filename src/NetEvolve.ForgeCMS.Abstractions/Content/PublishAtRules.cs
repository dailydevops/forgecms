namespace NetEvolve.ForgeCMS.Abstractions.Content;

using System.Globalization;

/// <summary>
/// The rules of the front matter key <c>publishAt</c>, shared by the route indexes and the check before saving.
/// The format is ISO 8601: a date (<c>2027-03-01</c>, meaning 00:00 UTC), or a date and time with <c>T</c>
/// (<c>2027-03-01T09:30</c>, <c>2027-03-01T09:30:15</c>, with fractional seconds), each with an optional offset
/// (<c>Z</c> or <c>+02:00</c>). Without an offset the value is UTC. Everything else is invalid.
/// </summary>
public static class PublishAtRules
{
    /// <summary>The longest value that is looked at; longer values are invalid.</summary>
    public const int MaxLength = 64;

    private static readonly string[] Formats =
    [
        "yyyy-MM-dd",
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
    ];

    /// <summary>Parses a <c>publishAt</c> value.</summary>
    /// <param name="value">The text of the front matter value.</param>
    /// <param name="instant">The instant when the value is valid.</param>
    /// <returns><see langword="true"/> when the value is valid.</returns>
    public static bool TryParse(string? value, out DateTimeOffset instant)
    {
        instant = default;
        return value is { Length: > 0 and <= MaxLength }
            && DateTimeOffset.TryParseExact(
                value,
                Formats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out instant
            );
    }
}
