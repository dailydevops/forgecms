namespace NetEvolve.ForgeCMS.Tests.Integration.Templates;

using System.Diagnostics;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Abstractions.Hosting;
using NetEvolve.ForgeCMS.Abstractions.Search;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Plugins.Comments.Giscus;
using NetEvolve.ForgeCMS.Tests.Integration.Audit;
using NetEvolve.ForgeCMS.Theming;

/// <summary>
/// The dotnet new templates, packed into a temporary feed: each one is instantiated, snapshotted, built against that feed and
/// nuget.org, and the site is started and requested. Slow (it packs five projects), therefore one workspace for all tests.
/// </summary>
[NotInParallel("templates")]
[Timeout(2_400_000)]
[ClassDataSource<TemplateWorkspace>(Shared = SharedType.PerTestSession)]
public sealed class TemplateBuildTests(TemplateWorkspace workspace)
{
    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task Template_Instantiates_FileTreeAndProjectMatchSnapshot(string shortName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var directory = await workspace.GenerateAsync(shortName, ct);
        var name = TemplateWorkspace.ProjectName(shortName);
        var project = await File.ReadAllTextAsync(Path.Combine(directory, name + ".csproj"), ct);

        var snapshot = TemplateWorkspace.Tree(directory) + "\n\n=== " + name + ".csproj\n" + workspace.Scrub(project);
        _ = await Verify(snapshot, "txt").UseTextForParameters(shortName);
    }

    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task ForgeCmsVersion_DefaultsToThePackVersion_AndCanBeSet(string shortName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var name = TemplateWorkspace.ProjectName(shortName);

        var defaulted = await File.ReadAllTextAsync(
            Path.Combine(await workspace.GenerateAsync(shortName, ct), name + ".csproj"),
            ct
        );
        var explicitDirectory = await workspace.GenerateAsync(shortName, "9.8.7", ct);
        var explicitProject = await File.ReadAllTextAsync(
            Path.Combine(explicitDirectory, "Explicit." + name + ".csproj"),
            ct
        );

        _ = await Assert.That(defaulted).Contains($"Version=\"{workspace.Version}\"");
        _ = await Assert.That(defaulted).DoesNotContain("0.0.0-forgecms").And.DoesNotContain("*");
        _ = await Assert.That(explicitProject).Contains("Version=\"9.8.7\"").And.DoesNotContain(workspace.Version);
    }

    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task Template_Builds_AgainstTheTemporaryFeed(string shortName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();

        var directory = await workspace.BuildAsync(shortName, ct);

        var name = TemplateWorkspace.ProjectName(shortName);
        _ = await Assert
            .That(File.Exists(Path.Combine(directory, "bin", "Release", "net11.0", name + ".dll")))
            .IsTrue();
    }

    [Test]
    [Arguments("forgecms-theme")]
    [Arguments("forgecms-site")]
    [Arguments("forgecms-plugin")]
    public async Task Template_WithAHyphenatedName_Builds(string shortName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();

        var directory = await workspace.BuildHyphenatedAsync(shortName, ct);

        var name = TemplateWorkspace.HyphenatedName(shortName);
        _ = await Assert
            .That(File.Exists(Path.Combine(directory, "bin", "Release", "net11.0", name + ".dll")))
            .IsTrue();
    }

    [Test]
    public async Task Theme_WithAHyphenatedName_ShowsTheDefaultThemeFeatures(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var directory = await workspace.BuildHyphenatedAsync("forgecms-theme", ct);
        var name = TemplateWorkspace.HyphenatedName("forgecms-theme");
        var assembly = Assembly.LoadFrom(Path.Combine(directory, "bin", "Release", "net11.0", name + ".dll"));
        var theme = assembly.GetExportedTypes().Single(t => t.Name == "SiteTheme");

        var services = new ServiceCollection().AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = typeof(ForgeThemeBuilderExtensions)
            .GetMethod(nameof(ForgeThemeBuilderExtensions.AddForgeCmsTheme))!
            .MakeGenericMethod(theme)
            .Invoke(null, [builder]);
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());

        Task<string> RenderAsync(Type slot, ForgeModel model) =>
            renderer.Dispatcher.InvokeAsync(async () =>
                (
                    await renderer.RenderComponentAsync<ForgeTemplate>(
                        ParameterView.FromDictionary(
                            new Dictionary<string, object?> { ["Slot"] = slot, ["Model"] = model }
                        )
                    )
                ).ToHtmlString()
            );

        var navigation = new NavigationModel([]);
        var layout = await RenderAsync(
            typeof(SiteLayout),
            new SiteLayoutModel(
                string.Empty,
                "Sample Site",
                "en",
                b => b.AddContent(0, "Hello"),
                new HeaderModel("Sample Site", navigation),
                new SidebarModel(navigation),
                new FooterModel("Sample Site", navigation)
            )
            {
                IsPreview = true,
                Head = new HeadModel
                {
                    CanonicalUrl = new Uri("https://example.org/start"),
                    Alternates = [new AlternateLink("de", new Uri("https://example.org/de/start"))],
                },
            }
        );
        var list = await RenderAsync(
            typeof(PostList),
            new PostListModel("Posts", [], 1, 1, Intro: b => b.AddMarkupContent(0, "<p>Section intro.</p>"))
        );
        var assets = await File.ReadAllTextAsync(
            Path.Combine(directory, "obj", "Release", "net11.0", "staticwebassets.build.json"),
            ct
        );

        _ = await Assert.That(layout).Contains("<title>Sample Site</title>");
        _ = await Assert.That(layout).Contains("this content is not published");
        _ = await Assert.That(layout).Contains("<link rel=\"canonical\" href=\"https://example.org/start\"");
        _ = await Assert.That(layout).Contains("hreflang=\"de\" href=\"https://example.org/de/start\"");
        _ = await Assert.That(layout).Contains($"href=\"/_content/{name}/theme.css\"");
        // The stylesheet link has to name the path the build publishes the asset under.
        _ = await Assert.That(assets).Contains($"_content/{name}");
        _ = await Assert.That(list).Contains("<p>Section intro.</p>");
    }

    [Test]
    public async Task Theme_ShowsConsentBannerLanguageSwitcherAndSearch_WhenConfigured(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var directory = await workspace.BuildHyphenatedAsync("forgecms-theme", ct);
        var name = TemplateWorkspace.HyphenatedName("forgecms-theme");
        var assembly = Assembly.LoadFrom(Path.Combine(directory, "bin", "Release", "net11.0", name + ".dll"));
        var theme = assembly.GetExportedTypes().Single(t => t.Name == "SiteTheme");
        var consent = new ConsentBannerConfiguration("Privacy", "We ask first.", "Accept", "Decline", "Settings")
        {
            Translations = new Dictionary<string, ConsentBannerConfiguration>
            {
                ["de"] = new("Datenschutz", "Wir fragen zuerst.", "Ja", "Nein", "Einstellungen"),
            },
        };
        var navigation = new NavigationModel([]);
        var layoutModel = new SiteLayoutModel(
            string.Empty,
            "Sample Site",
            "de",
            b => b.AddContent(0, "Hello"),
            new HeaderModel("Sample Site", navigation),
            new SidebarModel(navigation),
            new FooterModel("Sample Site", navigation)
        );
        var configured = layoutModel with
        {
            LanguageSwitcher = new LanguageSwitcherModel([
                new LanguageLink("en", "English", new Uri("/start", UriKind.Relative), false),
                new LanguageLink("de", "Deutsch", new Uri("/de/start", UriKind.Relative), true),
            ]),
            Search = new SearchFormModel("/search", "\"><script>"),
        };

        var bare = await RenderLayoutAsync(theme, null, layoutModel, ct);
        var layout = await RenderLayoutAsync(theme, consent, configured, ct);
        var assets = await File.ReadAllTextAsync(
            Path.Combine(directory, "obj", "Release", "net11.0", "staticwebassets.build.json"),
            ct
        );

        _ = await Assert.That(bare).DoesNotContain("data-forge-consent").And.DoesNotContain("consent.js");
        _ = await Assert.That(bare).DoesNotContain("role=\"search\"").And.DoesNotContain("hreflang");
        _ = await Assert.That(layout).Contains("data-forge-consent hidden").And.Contains("Datenschutz");
        _ = await Assert.That(layout).Contains("data-forge-consent-accept").And.Contains("data-forge-consent-decline");
        _ = await Assert.That(layout).Contains("data-forge-consent-open hidden>Einstellungen</button>");
        _ = await Assert.That(layout).Contains($"<script src=\"/_content/{name}/consent.js\" defer");
        _ = await Assert.That(assets).Contains("consent.js");
        _ = await Assert.That(layout).Contains("href=\"/start\"").And.Contains("aria-current=\"true\"");
        _ = await Assert.That(layout).Contains("action=\"/search\"").And.Contains("name=\"q\"");
        _ = await Assert.That(layout).DoesNotContain("\"><script>");

        var results = await RenderAsync(
            theme,
            null,
            typeof(SearchResults),
            new SearchResultsModel(
                "word",
                null,
                SearchIndexState.Ready,
                [
                    new SearchResultItem(
                        new Uri("javascript:alert(1)"),
                        "Hit",
                        [new SearchSnippetPart("word", true)],
                        null
                    ),
                ],
                1,
                1,
                1
            ),
            ct
        );
        _ = await Assert.That(results).Contains("<mark>word</mark>").And.DoesNotContain("javascript:");
    }

    [Test]
    public async Task Theme_RendersTheReadingAidsAuthorsAndTerms(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var directory = await workspace.BuildHyphenatedAsync("forgecms-theme", ct);
        var name = TemplateWorkspace.HyphenatedName("forgecms-theme");
        var assembly = Assembly.LoadFrom(Path.Combine(directory, "bin", "Release", "net11.0", name + ".dll"));
        var theme = assembly.GetExportedTypes().Single(t => t.Name == "SiteTheme");
        var unsafeUrl = new Uri("javascript:alert(1)");
        var date = new DateTimeOffset(2026, 3, 4, 0, 0, 0, TimeSpan.Zero);
        const string hostile = "<script>x</script>";
        var author = new AuthorProfile(
            hostile,
            unsafeUrl,
            "Bio " + hostile,
            new Uri("/media/avatar.png", UriKind.Relative),
            [new AuthorLink("Elsewhere", new Uri("https://example.org/me"))]
        );
        var toc = new PageTocModel([new TocEntry("\"><b>", "Outer " + hostile, 2), new TocEntry("inner", "Inner", 3)]);
        var bare = new PostModel("Title", null, b => b.AddContent(0, "Body"));
        var full = bare with
        {
            Authors = [author],
            Aids = new ReadingAidsModel
            {
                Toc = toc,
                ReadingTime = new ReadingTimeModel(7, 1400),
                Series = new SeriesNavigationModel(
                    "Series " + hostile,
                    [new SeriesEntry("Part one", unsafeUrl, false), new SeriesEntry("Part two", unsafeUrl, true)]
                ),
                Navigation = new PostNavigationModel(
                    new NavigationItem("Older " + hostile, unsafeUrl),
                    new NavigationItem("Newer", new Uri("/newer", UriKind.Relative))
                ),
                RelatedPosts = new RelatedPostsModel([new PostCardModel(unsafeUrl, "Related " + hostile, date, "")]),
            },
        };
        var posts = new PostListModel(
            "Posts",
            [new PostCardModel(new Uri("/a-post", UriKind.Relative), "A post", null, "")],
            2,
            3,
            new Uri("/authors/a", UriKind.Relative),
            new Uri("/authors/a/3", UriKind.Relative)
        );

        var without = await RenderAsync(theme, null, typeof(PostLayout), bare, ct);
        var post = await RenderAsync(theme, null, typeof(PostLayout), full, ct);
        var page = await RenderAsync(
            theme,
            null,
            typeof(PageLayout),
            new PageModel("Page", b => b.AddContent(0, "Body")) { Toc = toc },
            ct
        );
        var authorPage = await RenderAsync(theme, null, typeof(AuthorPage), new AuthorPageModel(author, posts), ct);
        var authors = await RenderAsync(
            theme,
            null,
            typeof(AuthorOverview),
            new AuthorOverviewModel("Authors", [new AuthorOverviewItem(hostile, unsafeUrl, 2)]),
            ct
        );
        var terms = await RenderAsync(
            theme,
            null,
            typeof(TermOverview),
            new TermOverviewModel("Tags", TermKind.Tag, [new TermItem(hostile, unsafeUrl, 3)]),
            ct
        );

        _ = await Assert.That(without).DoesNotContain("<nav").And.DoesNotContain("<aside");
        _ = await Assert.That(without).DoesNotContain("min read").And.DoesNotContain("Related posts");
        _ = await Assert.That(post).Contains("7 min read").And.Contains("aria-label=\"Series\"");
        _ = await Assert.That(post).Contains("aria-label=\"Table of contents\"").And.Contains("href=\"#inner\"");
        _ = await Assert.That(post).Contains("aria-label=\"Authors\"").And.Contains("src=\"/media/avatar.png\"");
        _ = await Assert.That(post).Contains("aria-label=\"Post navigation\"").And.Contains("href=\"/newer\"");
        _ = await Assert.That(post).Contains("Related posts").And.Contains("datetime=\"2026-03-04\"");
        _ = await Assert.That(post).Contains("aria-current=\"page\"");
        _ = await Assert.That(page).Contains("aria-label=\"Table of contents\"").And.Contains("href=\"#inner\"");
        _ = await Assert.That(authorPage).Contains("href=\"https://example.org/me\"").And.Contains("A post");
        _ = await Assert.That(authorPage).Contains("Page 2 of 3").And.Contains("rel=\"next\"");
        // The core has its own overviews, which carry forge- classes; those of the theme have none.
        _ = await Assert.That(authors).Contains("(2)").And.DoesNotContain("forge-");
        _ = await Assert.That(terms).Contains("(3)").And.DoesNotContain("forge-");
        foreach (var html in new[] { post, page, authorPage, authors, terms })
        {
            _ = await Assert.That(html).DoesNotContain("<script>").And.DoesNotContain("javascript:");
            _ = await Assert.That(html).DoesNotContain("\"><b>");
        }
    }

    [Test]
    public async Task Theme_RendersTheCommentsOfAPlugin(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var directory = await workspace.BuildHyphenatedAsync("forgecms-theme", ct);
        var name = TemplateWorkspace.HyphenatedName("forgecms-theme");
        var assembly = Assembly.LoadFrom(Path.Combine(directory, "bin", "Release", "net11.0", name + ".dll"));
        var theme = assembly.GetExportedTypes().Single(t => t.Name == "SiteTheme");
        var bare = new PostModel("Title", null, b => b.AddContent(0, "Body"));
        var commented = bare with
        {
            Comments = new CommentsModel(new Uri("https://example.org/posts/a"), "Title", "en\"><b>"),
        };

        static void AddComments(IForgeCmsBuilder builder) =>
            builder.AddGiscus(o =>
            {
                o.Repo = "example-org/example-repo";
                o.RepoId = "R_example";
                o.Category = "Announcements";
                o.CategoryId = "DIC_example";
            });

        var without = await RenderAsync(theme, null, typeof(PostLayout), bare, ct, AddComments);
        var post = await RenderAsync(theme, null, typeof(PostLayout), commented, ct, AddComments);

        _ = await Assert.That(without).DoesNotContain("data-giscus-load");
        _ = await Assert.That(post).Contains("data-giscus-load").And.Contains("example-org/example-repo");
        _ = await Assert.That(post).DoesNotContain("\"><b>");
    }

    private static Task<string> RenderLayoutAsync(
        Type theme,
        ConsentBannerConfiguration? consent,
        SiteLayoutModel model,
        CancellationToken ct
    ) => RenderAsync(theme, consent, typeof(SiteLayout), model, ct);

    private static async Task<string> RenderAsync(
        Type theme,
        ConsentBannerConfiguration? consent,
        Type slot,
        ForgeModel model,
        CancellationToken ct,
        Action<IForgeCmsBuilder>? configure = null
    )
    {
        ct.ThrowIfCancellationRequested();
        var services = new ServiceCollection().AddLogging();
        var builder = services.AddForgeCms().UseTempAuditDirectory();
        _ = typeof(ForgeThemeBuilderExtensions)
            .GetMethod(nameof(ForgeThemeBuilderExtensions.AddForgeCmsTheme))!
            .MakeGenericMethod(theme)
            .Invoke(null, [builder]);
        configure?.Invoke(builder);
        _ = services.AddSingleton<ISiteConfigurationProvider>(new FixedSiteConfiguration(consent));
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
            (
                await renderer.RenderComponentAsync<ForgeTemplate>(
                    ParameterView.FromDictionary(new Dictionary<string, object?> { ["Slot"] = slot, ["Model"] = model })
                )
            ).ToHtmlString()
        );
    }

    private sealed class FixedSiteConfiguration(ConsentBannerConfiguration? consent) : ISiteConfigurationProvider
    {
        public SiteConfiguration Current { get; } =
            new(
                "Sample Site",
                new Uri("https://example.org"),
                [],
                null,
                "en",
                [],
                MissingTranslationMode.Fallback,
                consentBanner: consent
            );
    }

    [Test]
    public async Task Site_Starts_AndServesPagesPostAndForm(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SkipWithoutNetwork();
        var directory = await workspace.BuildAsync("forgecms-site", ct);
        // A consent banner, so that the footer has to offer the button that reopens it.
        await File.AppendAllTextAsync(
            Path.Combine(directory, "content", "forgecms.yaml"),
            "\nconsent:\n  title: Privacy\n  text: We ask first.\n  acceptLabel: Accept\n  declineLabel: Decline\n"
                + "  settingsLabel: Privacy settings\n",
            ct
        );

        var dll = Path.Combine(
            directory,
            "bin",
            "Release",
            "net11.0",
            TemplateWorkspace.ProjectName("forgecms-site") + ".dll"
        );

        // Differs from the default of FooterSettings, so the assertions below cannot pass with the defaults alone.
        var configuration = Path.Combine(directory, "content", "forgecms.yaml");
        var yaml = (await File.ReadAllTextAsync(configuration, ct)).Replace(
            "note: Built with ForgeCMS.",
            "note: Synthetic footer note.",
            StringComparison.Ordinal
        );
        await File.WriteAllTextAsync(configuration, yaml, ct);

        using var process = TemplateWorkspace.Start(directory, [dll, "--urls", "http://127.0.0.1:0"]);
        var output = new StringBuilder();
        var listening = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null)
            {
                return;
            }

            lock (output)
            {
                _ = output.AppendLine(e.Data);
            }

            var match = TemplateWorkspace.Listening().Match(e.Data);
            if (match.Success)
            {
                _ = listening.TrySetResult(match.Groups["url"].Value);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (output)
                {
                    _ = output.AppendLine(e.Data);
                }
            }
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            using var start = CancellationTokenSource.CreateLinkedTokenSource(ct);
            start.CancelAfter(TimeSpan.FromMinutes(1));
            var exited = process.WaitForExitAsync(start.Token);
            var url =
                await Task.WhenAny(listening.Task, exited) == listening.Task
                    ? await listening.Task
                    : throw new InvalidOperationException("The site stopped before it listened:\n" + output);

            using var client = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(30) };
            var home = await client.GetAsync(new Uri("/", UriKind.Relative), ct);
            var homeBody = await home.Content.ReadAsStringAsync(ct);
            var post = await client.GetAsync(new Uri("/posts/hello", UriKind.Relative), ct);
            // A syntax error, then longer than the settings cache, then a page that was not rendered yet.
            await File.WriteAllTextAsync(configuration, yaml + "broken: [unclosed\n", ct);
            await Task.Delay(TimeSpan.FromSeconds(6), ct);
            var contact = await client.GetStringAsync(new Uri("/contact", UriKind.Relative), ct);

            _ = await Assert.That((int)home.StatusCode).IsEqualTo(200);
            _ = await Assert.That(homeBody).Contains("<h1>Welcome</h1>");
            // The footer note proves the settings section, the enricher and the replaced slot together.
            _ = await Assert.That(homeBody).Contains("Synthetic footer note.");
            _ = await Assert.That((int)post.StatusCode).IsEqualTo(200);
            _ = await Assert.That(homeBody).Contains("data-forge-consent-open");
            _ = await Assert.That(contact).Contains("id=\"form-contact\"").And.Contains("name=\"Email\"");
            _ = await Assert.That(contact).Contains("Synthetic footer note.");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private void SkipWithoutNetwork()
    {
        if (workspace.Unavailable is { } reason)
        {
            Skip.Test("The template packages are built against nuget.org for the transitive packages. " + reason);
        }
    }
}
