namespace NetEvolve.ForgeCMS.Feeds;

using System.Globalization;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Routing;

/// <summary>Builds the absolute addresses of feeds and sitemap. They come from the configured base address only, never from a request.</summary>
internal static class FeedAddresses
{
    /// <summary>Gets the absolute address of a site-relative address, or <see langword="null"/> when the address is not acceptable.</summary>
    internal static string? Absolute(SiteConfiguration site, string address)
    {
        try
        {
            return AbsoluteUrls.Resolve(site, address);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Reads the front matter key <c>updated</c>; <see langword="null"/> when it is missing or not a date.</summary>
    internal static DateTimeOffset? Updated(IReadOnlyDictionary<string, object?> metadata) =>
        metadata.TryGetValue("updated", out var value)
            ? value switch
            {
                DateTimeOffset offset => offset,
                DateTime time => new DateTimeOffset(
                    time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time
                ),
                DateOnly day => new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                string text
                    when DateTimeOffset.TryParse(
                        text,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AllowWhiteSpaces,
                        out var parsed
                    ) => parsed,
                _ => null,
            }
            : null;
}
