namespace NetEvolve.ForgeCMS.Caching;

using System.Security.Cryptography;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Authors;
using NetEvolve.ForgeCMS.Rendering;

/// <summary>
/// Cache keys and tags of rendered pages. The key is built only from the route the index confirmed and the validated page
/// number; it never contains the raw URL, the query or a header.
/// </summary>
internal static class PageCacheKeys
{
    /// <summary>The tag of every page: changed configuration and assets clear everything.</summary>
    internal const string All = "forge:all";

    /// <summary>The tag of every document: any content change clears the documents (feeds, sitemap).</summary>
    internal const string Documents = "forge:documents";

    /// <summary>The tag of every term page and term overview: any content change clears them all at once.</summary>
    internal const string Terms = "forge:terms";

    /// <summary>The tag of every content page with terms, which shows their counts: cleared when a count changes.</summary>
    internal const string TermCounts = "forge:term-counts";

    /// <summary>The tag of every author page and the author overview: any content change clears them all at once.</summary>
    internal const string Authors = "forge:authors";

    internal static string Content(ContentId id) => $"forge:content:{id}";

    internal static string Collection(string name) => $"forge:collection:{Uri.EscapeDataString(name)}";

    internal static string Section(string contentPath) => $"forge:section:{Uri.EscapeDataString(contentPath)}";

    /// <summary>
    /// Gets the key of a target, or <see langword="null"/> when the target is never cached. The environment name is part of
    /// the key, so HTML rendered in one environment (for example <c>Development</c>) is never served in another.
    /// </summary>
    internal static string? KeyOf(RenderTarget target, string? environment = null)
    {
        var identity = target switch
        {
            ContentTarget { IsPreview: true } => null,
            ContentTarget c =>
                $"content\0{c.Route.Path.Value}{Language(c)}{(c.IsFallback ? "\0fallback" : string.Empty)}",
            // Only the registered address: never a value of the request.
            DocumentTarget d => $"document\0{d.Document.Address}",
            OverviewTarget o => $"overview\0{o.Route.Collection}\0{o.Route.Folder.Value}\0{o.Page}{Language(o)}",
            TermTarget t => $"term\0{t.Route.Kind}\0{t.Route.Slug}\0{t.Page}{Language(t)}",
            TermOverviewTarget t => $"termoverview\0{t.Route.Kind}{Language(t)}",
            AuthorTarget t => $"author\0{t.Route.Id}\0{t.Page}{Language(t)}",
            AuthorOverviewTarget t => $"authoroverview{Language(t)}",
            // Only the empty form page has a key; a query never becomes part of one.
            SearchTarget { IsForm: true } t => $"search{Language(t)}",
            _ => null,
        };
        return identity is null
            ? null
            : "forge:page:"
                + Convert.ToHexString(
                    SHA256.HashData(
                        Encoding.UTF8.GetBytes(environment is null ? identity : $"{environment}\0{identity}")
                    )
                );
    }

    // The language is part of the identity only on a multilingual site (the target carries none otherwise), so the keys of a
    // single-language site stay as they were. It is the configured tag the resolver set, never a value of the request; a fallback
    // page (the default page at the prefixed address) differs from every real page by its marker.
    private static string Language(RenderTarget target) =>
        target.Language is null ? string.Empty : $"\0lang\0{target.Language}";

    /// <summary>
    /// Gets the tags of a target: the page itself, the collections it shows in its menus, its own collection
    /// and the section files whose front matter cascades into it.
    /// </summary>
    internal static IReadOnlyList<string> TagsOf(RenderTarget target, SiteConfiguration site)
    {
        // A document shows no menu: it depends on every content change (the documents tag) and on the configuration.
        if (target is DocumentTarget)
        {
            return [All, Documents];
        }

        var tags = new List<string> { All };
        tags.AddRange(site.Collections.Where(c => c.Listed != ListingPlaces.None).Select(c => Collection(c.Name)));
        switch (target)
        {
            case ContentTarget c:
                tags.Add(Content(c.Route.Id));
                // Every page depends on the content of its collection: the switcher, the alternates and a fallback page, the
                // related posts, the series and previous/next of a post, the breadcrumb (an overview that becomes a page) and
                // the feed links (a page that takes a feed address).
                tags.Add(Collection(c.Route.Collection));
                tags.AddRange(SectionFiles(c.Route.Path.Value).Select(Section));
                // A post shows the number of items of each of its terms, over all collections. The route metadata is the
                // front matter plus the cascaded values, so it names every term the item itself carries.
                if (c.Route.Metadata.ContainsKey("tags") || c.Route.Metadata.ContainsKey("categories"))
                {
                    tags.Add(TermCounts);
                }

                break;
            case OverviewTarget o:
                tags.Add(Collection(o.Route.Collection));
                break;
            case TermTarget or TermOverviewTarget:
                tags.Add(Terms);
                break;
            case AuthorTarget or AuthorOverviewTarget:
                tags.Add(Authors);
                break;
            default:
                break;
        }

        return [.. tags.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Gets the paths of every <c>_index.md</c> that can cascade into a file, from its own folder up to the root.</summary>
    internal static IEnumerable<string> SectionFiles(string contentPath)
    {
        var end = contentPath.LastIndexOf('/', StringComparison.Ordinal);
        while (end > 0)
        {
            yield return contentPath[..end] + "/_index.md";
            end = contentPath.LastIndexOf('/', end - 1, StringComparison.Ordinal);
        }

        yield return "_index.md";
    }
}
