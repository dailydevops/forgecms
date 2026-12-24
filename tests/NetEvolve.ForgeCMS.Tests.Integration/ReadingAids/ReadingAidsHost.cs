namespace NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Diagnostics;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The test host of the reading aids: a theme layer with all five aids, and a synthetic site.</summary>
internal static class ReadingAidsHost
{
    internal static readonly string[] Body =
    [
        "Intro with a few words.",
        "## First topic",
        "Some text.",
        "### Sub topic",
        "#### Deep topic",
        "##### Too deep",
        "## First topic",
        "::: note",
        "## In a note",
        ":::",
        "## Last <em>topic</em> & more",
    ];

    internal static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        StandardSite.Meta(values);

    internal static List<object?> L(params object?[] values) => [.. values];

    internal static SeedPage Post(string slug, string title, int day, string body, params (string, object?)[] meta) =>
        new($"posts/{slug}.md", title, body, Meta(meta), StandardSite.Day.AddDays(day));

    /// <summary>The posts of the main scenario; see the comments for what each one is for.</summary>
    internal static IReadOnlyList<SeedPage> Posts() =>
        [
            Post(
                "alpha",
                "Alpha",
                1,
                string.Join("\n\n", Body),
                ("tags", L("rust", "web")),
                ("series", "Learning Rust"),
                ("seriesOrder", 2),
                ("showToc", true)
            ),
            Post(
                "beta",
                "Beta",
                2,
                "Beta text.",
                ("tags", L("rust")),
                ("series", "learning rust  "),
                ("seriesOrder", 1)
            ),
            Post("gamma", "Gamma", 3, "Gamma text.", ("tags", L("web", "news"))),
            Post("delta", "Delta", 4, "Delta text.", ("tags", L("rust", "web", "news")), ("series", "LEARNING RUST")),
            // Never linked: a draft, a scheduled post, one in review.
            Post(
                "draft",
                "Hidden draft",
                5,
                "x",
                ("draft", true),
                ("tags", L("rust", "web", "news")),
                ("series", "Learning Rust"),
                ("seriesOrder", 0)
            ),
            Post(
                "future",
                "Hidden future",
                6,
                "x",
                ("publishAt", "2099-01-01T00:00:00Z"),
                ("tags", L("rust", "web")),
                ("series", "Learning Rust"),
                ("seriesOrder", 0)
            ),
            Post(
                "review",
                "Hidden review",
                7,
                "x",
                ("draft", true),
                ("status", "review"),
                ("tags", L("rust", "web")),
                ("series", "Learning Rust"),
                ("seriesOrder", 0)
            ),
            // A series value that is not valid: no series, a warning, and the post is still in previous/next.
            Post("broken", "Broken", 8, "Broken text.", ("tags", L("rust")), ("series", 5)),
            // Another collection with the same tags is never related.
            new SeedPage("pages/tagged.md", "Tagged page", "x", Meta(("tags", L("rust", "web")))),
        ];

    internal static Action<IServiceCollection> Components(Action<IForgeTemplateRegistry>? more = null) =>
        s =>
        {
            _ = s.AddSingleton<ModelSink>();
            _ = s.Configure<ForgeTemplateOptions>(o =>
                o.Registrations.Add(r =>
                {
                    _ = r.Use<PostLayout, AidsPostLayout>()
                        .Use<PageLayout, AidsPageLayout>()
                        .Use<PageToc, TestPageToc>()
                        .Use<ReadingTime, TestReadingTime>()
                        .Use<RelatedPosts, TestRelatedPosts>()
                        .Use<SeriesNavigation, TestSeriesNavigation>()
                        .Use<PostNavigation, TestPostNavigation>();
                    more?.Invoke(r);
                })
            );
        };

    internal static Task<RoutingHost> StartAsync(
        IReadOnlyList<SeedPage>? pages = null,
        IReadOnlyList<CollectionDefinition>? collections = null,
        IReadOnlyList<SiteLanguage>? languages = null,
        Action<IServiceCollection>? services = null,
        Action<IForgeTemplateRegistry>? more = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            collections ?? StandardSite.Collections(),
            pages ?? Posts(),
            null,
            s =>
            {
                Components(more)(s);
                services?.Invoke(s);
            },
            languages: languages,
            cancellationToken: ct
        );

    internal static Task<RoutingHost> StartWithPreviewAsync(IReadOnlyList<SeedPage> pages, CancellationToken ct) =>
        StartAsync(pages, services: s => s.AddSingleton<IPreviewAuthorizer>(new TestPreviewAuthorizer()), ct: ct);

    internal static ModelSink Sink(this RoutingHost host) => host.Services.GetRequiredService<ModelSink>();

    internal static IReadOnlyList<ContentDiagnosticEntry> Entries(this RoutingHost host, string path) =>
        host.Services.GetRequiredService<IContentDiagnostics>().GetEntries(path);
}
