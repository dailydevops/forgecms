namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Content;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>Starts routing test hosts with the test search slots and a filled search index.</summary>
internal static class SearchHost
{
    internal static void Register(IServiceCollection services) =>
        services.Configure<ForgeTemplateOptions>(o =>
            o.Registrations.Add(r => r.Use<SearchForm, TestSearchForm>().Use<SearchResults, TestSearchResults>())
        );

    /// <summary>Gets one document per published post, all containing the word "needle", plus two that must never be shown.</summary>
    internal static IReadOnlyList<SearchDocument> Documents(int posts = 5) =>
        [
            .. Enumerable
                .Range(1, posts)
                .Select(n => new SearchDocument
                {
                    Path = new ContentPath($"posts/post-{n}.md"),
                    Title = $"Post {n}",
                    Body = $"A needle in the body of post {n}",
                    Date = StandardSite.Day.AddDays(n),
                }),
            // A draft in the route index, and a path the route index does not know at all.
            new SearchDocument
            {
                Path = new ContentPath("pages/secret.md"),
                Title = "Secret",
                Body = "needle hidden",
            },
            new SearchDocument
            {
                Path = new ContentPath("pages/gone.md"),
                Title = "Gone",
                Body = "needle gone",
            },
        ];

    internal static async Task<RoutingHost> StartAsync(
        CancellationToken ct,
        Action<ForgeCmsOptions>? options = null,
        IReadOnlyList<SeedPage>? pages = null,
        bool slots = true,
        bool fill = true,
        IReadOnlyList<SiteLanguage>? languages = null,
        Action<IServiceCollection>? services = null,
        bool build = false,
        int posts = 5,
        bool silenceFramework = true
    )
    {
        ct.ThrowIfCancellationRequested();
        var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            pages ?? StandardSite.Pages(),
            options,
            s =>
            {
                if (slots)
                {
                    Register(s);
                }

                // The request log of ASP.NET Core itself names the URL; that is the host's logging, not the core's.
                if (silenceFramework)
                {
                    _ = s.Configure<Microsoft.Extensions.Logging.LoggerFilterOptions>(o =>
                        o.Rules.Add(
                            new Microsoft.Extensions.Logging.LoggerFilterRule(
                                null,
                                "Microsoft",
                                Microsoft.Extensions.Logging.LogLevel.None,
                                null
                            )
                        )
                    );
                }

                services?.Invoke(s);
            },
            languages: languages,
            cancellationToken: ct,
            searchIndexBuild: build
        );
        if (fill)
        {
            await host.Services.GetRequiredService<ISearchIndex>().ReplaceAllAsync(Documents(posts), ct);
        }

        return host;
    }
}
