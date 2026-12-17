namespace NetEvolve.ForgeCMS.Routing;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

/// <summary>Turns validated paths and the request query into URL text. Everything is percent-encoded.</summary>
internal static class AddressEncoder
{
    /// <summary>Encodes every segment of a site-relative path; the result keeps its single leading <c>/</c>.</summary>
    internal static string Path(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    /// <summary>Re-encodes the query, optionally without the parameter <paramref name="without"/> (ignoring case).</summary>
    internal static string Query(IQueryCollection query, string? without = null) =>
        QueryString
            .Create(
                query
                    .Where(p => without is null || !string.Equals(p.Key, without, StringComparison.OrdinalIgnoreCase))
                    .Select(p => new KeyValuePair<string, StringValues>(p.Key, p.Value))
            )
            .ToUriComponent();
}
