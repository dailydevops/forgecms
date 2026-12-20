namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>A synthetic site whose layout dumps the head model, and the helpers to read the dump back.</summary>
internal static partial class HeadSite
{
    internal static Dictionary<string, object?> Meta(params (string Key, object? Value)[] values) =>
        StandardSite.Meta(values);

    internal static List<object?> L(params object?[] values) => [.. values];

    internal static IReadOnlyList<SeedPage> Pages() =>
        [
            new("pages/index.md", "Welcome", "Start", Meta(("description", "Start description"))),
            new(
                "pages/about.md",
                "About us",
                "About body",
                Meta(
                    ("description", "  A  description\twith\nbreaks\u0001 inside  "),
                    ("image", "/img/about.png"),
                    ("updated", "2026-04-01T10:00:00Z"),
                    ("summary", "Not used, the description wins")
                ),
                StandardSite.Day
            ),
            new("pages/summary.md", "Summary only", "x", Meta(("summary", "From the summary"))),
            new("pages/blank.md", "Blank description", "x", Meta(("description", "   "), ("summary", "Fallback"))),
            new("pages/plain.md", "Plain", "x"),
            new("pages/docs/_index.md", "Docs home", "Docs intro", Meta(("description", "About the docs"))),
            new("pages/docs/guide/intro.md", "Intro", "x"),
            new("pages/draft.md", "Draft page", "x", Meta(("draft", true), ("description", "Draft description"))),
            new(
                "posts/first.md",
                "First post",
                "x",
                Meta(
                    ("authors", L("jane", "joe")),
                    ("tags", "news"),
                    ("categories", "general"),
                    ("summary", "Post summary"),
                    ("image", "https://cdn.example.org/pic.png"),
                    ("updated", "2026-05-01")
                ),
                StandardSite.Day.AddDays(1)
            ),
            new("posts/second.md", "Second post", "x", Meta(("tags", "news")), StandardSite.Day.AddDays(2)),
            new("posts/third.md", "Third post", "x", Meta(("tags", "news")), StandardSite.Day.AddDays(3)),
            new("posts/_index.md", "All posts", "Intro", Meta(("description", "Posts description"))),
            new("authors/jane.md", "jane", "x", Meta(("name", "Jane Doe"), ("avatar", "/img/jane.png"))),
            new("authors/joe.md", "joe", "x", Meta(("name", "Joe Roe"))),
        ];

    internal static Task<RoutingHost> StartAsync(
        CancellationToken ct,
        IReadOnlyList<SeedPage>? pages = null,
        IReadOnlyList<SiteLanguage>? languages = null,
        Action<ForgeCmsOptions>? options = null,
        Action<IServiceCollection>? services = null,
        bool preview = false,
        IReadOnlyList<NetEvolve.ForgeCMS.Abstractions.Configuration.CollectionDefinition>? collections = null
    ) =>
        RoutingHost.StartAsync(
            collections ?? StandardSite.Collections(),
            pages ?? Pages(),
            o =>
            {
                o.TermPageSize = 2;
                options?.Invoke(o);
            },
            s =>
            {
                _ = s.Configure<ForgeTemplateOptions>(o =>
                    o.Registrations.Add(r => r.Use<SiteLayout, HeadDumpSiteLayout>())
                );
                if (preview)
                {
                    _ = s.AddSingleton<IPreviewAuthorizer>(new TestPreviewAuthorizer());
                }

                services?.Invoke(s);
            },
            languages: languages,
            cancellationToken: ct
        );

    internal static Task<RoutingHost> StartLocalizedAsync(CancellationToken ct, bool preview = false) =>
        LocalizedSite.StartAsync(ct, withPreview: preview, services: s =>
            s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<SiteLayout, HeadDumpSiteLayout>()))
        );

    /// <summary>Requests a path and returns the dumped head; the status must be 200 or 404 (the not-found page has a head too).</summary>
    internal static async Task<string> HeadAsync(
        RoutingHost host,
        string path,
        string query = "",
        Action<Microsoft.AspNetCore.Http.IHeaderDictionary>? headers = null,
        CancellationToken ct = default
    )
    {
        ct.ThrowIfCancellationRequested();
        var response = await host.GetAsync(path, query, headers, ct);
        return Dump(response.Body);
    }

    internal static string Dump(string body)
    {
        var match = DumpPattern().Match(body);
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : $"NO HEAD IN: {body}";
    }

    /// <summary>Gets one line of a dump by its name.</summary>
    internal static string Line(string dump, string name) =>
        dump.Split('\n').First(l => l.StartsWith(name + "=", StringComparison.Ordinal))[(name.Length + 1)..];

    [GeneratedRegex("<pre id=\"head\">(.*?)</pre>", RegexOptions.Singleline)]
    private static partial Regex DumpPattern();
}
