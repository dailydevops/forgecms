namespace NetEvolve.ForgeCMS.Caching;

using System.Security.Cryptography;
using System.Text;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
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
            ContentTarget c => $"content\0{c.Route.Path.Value}",
            // Only the registered address: never a value of the request.
            DocumentTarget d => $"document\0{d.Document.Address}",
            OverviewTarget o => $"overview\0{o.Route.Collection}\0{o.Route.Folder.Value}\0{o.Page}",
            TermTarget t => $"term\0{t.Route.Kind}\0{t.Route.Slug}\0{t.Page}",
            TermOverviewTarget t => $"termoverview\0{t.Route.Kind}",
            AuthorTarget t => $"author\0{t.Route.Language}\0{t.Route.Id}\0{t.Page}",
            AuthorOverviewTarget t => $"authoroverview\0{t.Route.Language}",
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

    /// <summary>
    /// Gets the tags of a target: the page itself, the collections it shows in its menus, its own collection (overviews)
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
                tags.AddRange(SectionFiles(c.Route.Path.Value).Select(Section));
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
