namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;

/// <summary>The synthetic site most routing tests run against.</summary>
internal static class StandardSite
{
    internal static readonly DateTimeOffset Day = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Gets the collections: <c>pages</c> at <c>/{path}</c> and <c>posts</c> at <c>/posts/{slug}</c>, two per page.</summary>
    internal static IReadOnlyList<CollectionDefinition> Collections(
        PagingStyle style = PagingStyle.Path,
        ListingPlaces posts = ListingPlaces.Header | ListingPlaces.Sidebar
    ) =>
        [
            new CollectionDefinition(
                "pages",
                "pages",
                new UrlPattern("/{path}"),
                null,
                "PageLayout",
                ListingPlaces.Footer
            ),
            new CollectionDefinition(
                "posts",
                "posts",
                new UrlPattern("/posts/{slug}"),
                new ContentSort(ContentSortField.Date, SortDirection.Descending),
                "PostLayout",
                posts,
                2,
                style,
                "page"
            ),
        ];

    internal static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        values.ToDictionary(v => v.Key, v => v.Value);

    internal static IReadOnlyList<SeedPage> Pages(int posts = 5) =>
        [
            new SeedPage("pages/about.md", "About us", "Hello **world**.\n\n:::note{kind=\"warning\"}\nCareful\n:::"),
            new SeedPage("pages/index.md", "Welcome", "Start page body"),
            new SeedPage("pages/secret.md", "Secret", "hidden", Meta(("draft", true))),
            .. Enumerable
                .Range(1, posts)
                .Select(n => new SeedPage(
                    $"posts/post-{n}.md",
                    $"Post {n}",
                    $"Body of post {n}",
                    Meta(("summary", $"Summary {n}")),
                    Day.AddDays(n)
                )),
            new SeedPage("posts/_index.md", "All posts", "Intro **text**"),
        ];
}
