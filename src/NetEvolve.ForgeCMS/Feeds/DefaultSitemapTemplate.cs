namespace NetEvolve.ForgeCMS.Feeds;

using System.Globalization;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The core default of the <see cref="SitemapTemplate"/> slot: a <c>urlset</c> of the sitemap protocol; dates are written in UTC. Every address and
/// date is added as a string, which the renderer encodes; the only markup string is the fixed XML declaration.
/// </summary>
internal sealed class DefaultSitemapTemplate : SitemapTemplate
{
    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddMarkupContent(0, "<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        builder.OpenElement(1, "urlset");
        builder.AddAttribute(2, "xmlns", "http://www.sitemaps.org/schemas/sitemap/0.9");
        foreach (var entry in Model.Entries)
        {
            builder.OpenElement(3, "url");
            builder.OpenElement(4, "loc");
            builder.AddContent(5, entry.Url.OriginalString);
            builder.CloseElement();
            if (entry.LastModified is { } modified)
            {
                builder.OpenElement(6, "lastmod");
                builder.AddContent(
                    7,
                    modified.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)
                );
                builder.CloseElement();
            }

            builder.CloseElement();
        }

        builder.CloseElement();
    }
}
