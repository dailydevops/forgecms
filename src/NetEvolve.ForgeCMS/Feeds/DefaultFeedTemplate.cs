namespace NetEvolve.ForgeCMS.Feeds;

using System.Globalization;
using Microsoft.AspNetCore.Components.Rendering;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>
/// The core default of the <see cref="FeedTemplate"/> slot: Atom 1.0 or RSS 2.0, as the model says. It is a C# render-tree
/// component because the core project has no Razor SDK. Every value is added as a string, which the renderer encodes; the
/// only markup string is the fixed XML declaration.
/// </summary>
internal sealed class DefaultFeedTemplate : FeedTemplate
{
    private const string AtomNamespace = "http://www.w3.org/2005/Atom";

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.AddMarkupContent(0, "<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        if (Model.Format == FeedFormat.Atom)
        {
            Atom(builder);
        }
        else
        {
            Rss(builder);
        }
    }

    private static string Atom(DateTimeOffset value) =>
        value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Rss(DateTimeOffset value) =>
        value.UtcDateTime.ToString("ddd, dd MMM yyyy HH:mm:ss 'GMT'", CultureInfo.InvariantCulture);

    private static void Text(RenderTreeBuilder builder, string name, string value)
    {
        builder.OpenElement(0, name);
        builder.AddContent(1, value);
        builder.CloseElement();
    }

    private static void TypedText(RenderTreeBuilder builder, string name, string value)
    {
        builder.OpenElement(0, name);
        builder.AddAttribute(1, "type", "text");
        builder.AddContent(2, value);
        builder.CloseElement();
    }

    private static void Link(RenderTreeBuilder builder, string rel, string? type, string href)
    {
        builder.OpenElement(0, "link");
        builder.AddAttribute(1, "rel", rel);
        if (type is not null)
        {
            builder.AddAttribute(2, "type", type);
        }

        builder.AddAttribute(3, "href", href);
        builder.CloseElement();
    }

    private void Atom(RenderTreeBuilder builder)
    {
        builder.OpenElement(1, "feed");
        builder.AddAttribute(2, "xmlns", AtomNamespace);
        builder.AddAttribute(3, "xml:lang", Model.Language);
        TypedText(builder, "title", Model.Title);
        Link(builder, "self", "application/atom+xml", Model.FeedUrl.OriginalString);
        Link(builder, "alternate", "text/html", Model.SiteUrl.OriginalString);
        Text(builder, "id", Model.FeedUrl.OriginalString);
        Text(builder, "updated", Atom(Model.Updated));
        builder.OpenElement(4, "author");
        Text(builder, "name", Model.Title);
        builder.CloseElement();
        foreach (var entry in Model.Entries)
        {
            builder.OpenElement(5, "entry");
            TypedText(builder, "title", entry.Title);
            Link(builder, "alternate", "text/html", entry.Url.OriginalString);
            Text(builder, "id", entry.Url.OriginalString);
            Text(builder, "published", Atom(entry.Published));
            Text(builder, "updated", Atom(entry.Published));
            if (entry.Summary.Length > 0)
            {
                TypedText(builder, "summary", entry.Summary);
            }

            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private void Rss(RenderTreeBuilder builder)
    {
        builder.OpenElement(1, "rss");
        builder.AddAttribute(2, "version", "2.0");
        builder.AddAttribute(3, "xmlns:atom", AtomNamespace);
        builder.OpenElement(4, "channel");
        Text(builder, "title", Model.Title);
        Text(builder, "link", Model.SiteUrl.OriginalString);
        Text(builder, "description", Model.Title);
        Text(builder, "language", Model.Language);
        Text(builder, "lastBuildDate", Rss(Model.Updated));
        builder.OpenElement(5, "atom:link");
        builder.AddAttribute(6, "rel", "self");
        builder.AddAttribute(7, "type", "application/rss+xml");
        builder.AddAttribute(8, "href", Model.FeedUrl.OriginalString);
        builder.CloseElement();
        foreach (var entry in Model.Entries)
        {
            builder.OpenElement(9, "item");
            Text(builder, "title", entry.Title);
            Text(builder, "link", entry.Url.OriginalString);
            builder.OpenElement(10, "guid");
            builder.AddAttribute(11, "isPermaLink", "true");
            builder.AddContent(12, entry.Url.OriginalString);
            builder.CloseElement();
            Text(builder, "pubDate", Rss(entry.Published));
            if (entry.Summary.Length > 0)
            {
                Text(builder, "description", entry.Summary);
            }

            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }
}
