namespace NetEvolve.ForgeCMS.Plugins.Seo;

using System.Globalization;
using System.Text.Json.Nodes;
using NetEvolve.ForgeCMS.Abstractions.Templates;

/// <summary>Builds the JSON-LD documents of a page. Serialization is by <see cref="JsonNode"/> with the default encoder: <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, quotes and every non-ASCII character are escaped, so no value can close the script element.</summary>
internal static class SeoJsonLd
{
    internal static string Date(DateTimeOffset value) =>
        value.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

    internal static IReadOnlyList<string> Build(HeadModel model, Uri? image)
    {
        List<string> documents = [];
        if (model.Kind == HeadPageKind.Article)
        {
            var article = Root("Article");
            article["headline"] = model.Title;
            if (image is not null)
            {
                article["image"] = image.AbsoluteUri;
            }

            if (model.Published is { } published)
            {
                article["datePublished"] = Date(published);
            }

            if (model.Modified is { } modified)
            {
                article["dateModified"] = Date(modified);
            }

            if (model.Authors.Count > 0)
            {
                article["author"] = new JsonArray([
                    .. model.Authors.Select(a =>
                    {
                        var person = new JsonObject { ["@type"] = "Person", ["name"] = a };
                        return (JsonNode)person;
                    }),
                ]);
            }

            documents.Add(article.ToJsonString());
        }

        if (model.Breadcrumbs.Count >= 2)
        {
            var list = Root("BreadcrumbList");
            list["itemListElement"] = new JsonArray([
                .. model.Breadcrumbs.Select(
                    (c, i) =>
                        (JsonNode)
                            new JsonObject
                            {
                                ["@type"] = "ListItem",
                                ["position"] = i + 1,
                                ["name"] = c.Title,
                                ["item"] = c.Url.AbsoluteUri,
                            }
                ),
            ]);
            documents.Add(list.ToJsonString());
        }

        if (model.Kind == HeadPageKind.Home && (model.Url ?? model.CanonicalUrl) is { } address)
        {
            var site = Root("WebSite");
            site["name"] = model.SiteName.Length > 0 ? model.SiteName : model.Title;
            site["url"] = address.AbsoluteUri;
            documents.Add(site.ToJsonString());
        }

        return documents;
    }

    private static JsonObject Root(string type) => new() { ["@context"] = "https://schema.org", ["@type"] = type };
}
