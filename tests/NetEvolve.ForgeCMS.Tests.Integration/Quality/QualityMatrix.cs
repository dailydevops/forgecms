namespace NetEvolve.ForgeCMS.Tests.Integration.Quality;

/// <summary>The pages, color schemes and viewports every quality run covers (owner decision on issue #63).</summary>
internal static class QualityMatrix
{
    private static readonly (string Name, string Path)[] PublicPages =
    [
        ("home", "/"),
        ("page", "/about/"),
        ("post-with-code", "/posts/code-post/"),
        ("post-list", "/posts/"),
        ("term", "/tags/dotnet/"),
        ("author", "/authors/jane-doe/"),
        ("search-with-results", "/search?q=welcome"),
        ("search-without-results", "/search?q=nothingmatchesthis"),
        ("not-found", "/no-such-page/"),
    ];

    private static readonly (string Name, string Path)[] AdminPages =
    [
        ("shell", "/cms/"),
        ("content-list", "/cms/content/pages"),
        ("editor", "/cms/content/pages/edit/pages/about.md"),
        ("files", "/cms/assets"),
        ("diagnostics", "/cms/diagnostics"),
    ];

    private static readonly (string Scheme, int Width, int Height)[] Views =
    [
        ("light", 390, 844),
        ("light", 1280, 800),
        ("dark", 390, 844),
        ("dark", 1280, 800),
    ];

    /// <summary>Test arguments: name, path, color scheme, width, height.</summary>
    public static IEnumerable<(string Name, string Path, string Scheme, int Width, int Height)> Public() =>
        Combine(PublicPages);

    /// <summary>Test arguments of the admin base pages.</summary>
    public static IEnumerable<(string Name, string Path, string Scheme, int Width, int Height)> Admin() =>
        Combine(AdminPages);

    private static IEnumerable<(string Name, string Path, string Scheme, int Width, int Height)> Combine(
        (string Name, string Path)[] pages
    ) => from page in pages from view in Views select (page.Name, page.Path, view.Scheme, view.Width, view.Height);
}
