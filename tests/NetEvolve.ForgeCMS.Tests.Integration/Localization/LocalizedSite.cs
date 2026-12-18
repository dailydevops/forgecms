namespace NetEvolve.ForgeCMS.Tests.Integration.Localization;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Preview;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Contracts.Assets;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Tests.Integration.Taxonomy;

/// <summary>A synthetic site in English (default), German and French; both file layouts are used.</summary>
internal static class LocalizedSite
{
    internal static readonly IReadOnlyList<SiteLanguage> Languages =
    [
        new("en"),
        new("de", "Deutsch"),
        new("fr", "Français"),
    ];

    internal static IReadOnlyList<SeedPage> Pages(bool germanTeam = true) =>
        [
            new SeedPage("pages/index.md", "Welcome", "Start page"),
            new SeedPage("pages/about.md", "About us", "English about"),
            new SeedPage("pages/about.de.md", "Über uns", "Deutsch über"),
            new SeedPage("pages/contact.md", "Contact", "English contact"),
            new SeedPage("pages/team.md", "Team", "English team"),
            .. germanTeam
                ? (IReadOnlyList<SeedPage>)
                    [new SeedPage("pages/team.de.md", "Team DE", "Deutsch team", StandardSite.Meta(("draft", true)))]
                : [],
            new SeedPage("pages/jobs.md", "Jobs", "English jobs"),
            new SeedPage(
                "pages/jobs.de.md",
                "Stellen",
                "Deutsch stellen",
                StandardSite.Meta(("permalink", "/stellen"))
            ),
            new SeedPage(
                "pages/projects.md",
                "Projects",
                "English projects",
                StandardSite.Meta(("permalink", "/work"))
            ),
            new SeedPage("pages/projects.de.md", "Projekte", "Deutsch projekte"),
            new SeedPage("pages/secret.md", "Secret", "hidden", StandardSite.Meta(("draft", true))),
            new SeedPage("de/pages/impressum.md", "Impressum", "Deutsch impressum"),
            new SeedPage("pages/docs/guide/index.md", "Guide", "![pic](pic.png)"),
            new SeedPage("pages/docs/guide/pic.png", "pic"),
            new SeedPage("pages/docs/hidden/index.md", "Hidden", "x", StandardSite.Meta(("draft", true))),
            new SeedPage("pages/docs/hidden/file.png", "file"),
            .. Enumerable
                .Range(1, 3)
                .Select(n => new SeedPage(
                    $"posts/post-{n}.md",
                    $"Post {n}",
                    $"Body {n}",
                    StandardSite.Meta(("tags", "news"), ("summary", $"Summary {n}")),
                    StandardSite.Day.AddDays(n)
                )),
            .. Enumerable
                .Range(1, 3)
                .Select(n => new SeedPage(
                    $"de/posts/beitrag-{n}.md",
                    $"Beitrag {n}",
                    $"Text {n}",
                    StandardSite.Meta(("tags", "nachrichten"), ("summary", $"Zusammenfassung {n}")),
                    StandardSite.Day.AddDays(n)
                )),
            new SeedPage("posts/_index.md", "All posts", "Intro"),
            new SeedPage("de/posts/_index.md", "Alle Beiträge", "Einleitung"),
        ];

    internal static async Task<RoutingHost> StartAsync(
        CancellationToken ct,
        MissingTranslationMode missing = MissingTranslationMode.Fallback,
        IReadOnlyList<SeedPage>? pages = null,
        bool withPreview = false,
        Action<IServiceCollection>? services = null,
        Action<ForgeCmsOptions>? options = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var assets = new InMemoryAssetStore();
        foreach (var path in new[] { "pages/docs/guide/pic.png", "pages/docs/hidden/file.png" })
        {
            _ = await assets.SaveAsync(new AssetPath(path), new MemoryStream([1, 2, 3]), "image/png", null, ct);
        }

        return await RoutingHost.StartAsync(
            StandardSite.Collections(),
            pages ?? Pages(),
            options,
            s =>
            {
                _ = s.AddSingleton<IAssetStore>(assets);
                _ = s.Configure<ForgeTemplateOptions>(o =>
                    o.Registrations.Add(r => r.Use<TermOverview, CustomTermOverview>())
                );
                if (withPreview)
                {
                    _ = s.AddSingleton<IPreviewAuthorizer>(new TestPreviewAuthorizer());
                }

                services?.Invoke(s);
            },
            cancellationToken: ct,
            languages: Languages,
            missing: missing
        );
    }
}
