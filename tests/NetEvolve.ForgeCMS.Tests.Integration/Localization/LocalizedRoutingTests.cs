namespace NetEvolve.ForgeCMS.Tests.Integration.Localization;

using NetEvolve.ForgeCMS.Abstractions.Configuration;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class LocalizedRoutingTests
{
    private static readonly string[] Prefixes = ["/DE/about", "/xx/about", "/en/about", "/De/about", "/de-DE/about"];

    [Test]
    public async Task DefaultLanguage_WithoutPrefix_IsServed(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<html lang=\"en\">");
        _ = await Assert.That(response.Body).Contains("English about");
        _ = await Assert.That(response.Body).Contains("<link rel=\"canonical\" href=\"https://example.test/about\" />");
    }

    [Test]
    public async Task SuffixLayout_IsServedUnderThePrefix(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var response = await host.GetAsync("/de/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("<html lang=\"de\">");
        _ = await Assert.That(response.Body).Contains("Deutsch über");
        _ = await Assert
            .That(response.Body)
            .Contains("<link rel=\"canonical\" href=\"https://example.test/de/about\" />");
    }

    [Test]
    public async Task FolderLayout_IsServedUnderThePrefix(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var response = await host.GetAsync("/de/impressum", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("Deutsch impressum");
        _ = await Assert.That(response.Body).Contains("<html lang=\"de\">");
    }

    [Test]
    public async Task MissingTranslation_Fallback_ServesTheDefaultPageAtThePrefixedAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var response = await host.GetAsync("/de/contact", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(response.Body).Contains("English contact");
        _ = await Assert.That(response.Body).Contains("<html lang=\"en\">");
        _ = await Assert
            .That(response.Body)
            .Contains("<link rel=\"canonical\" href=\"https://example.test/contact\" />");
        _ = await Assert.That(response.Body).DoesNotContain("hreflang=\"de\"");
    }

    [Test]
    public async Task FallbackPage_SwitcherMarksTheDefaultLanguageAsCurrent_AndNamesPublishedLanguagesOnly(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var response = await host.GetAsync("/fr/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert
            .That(response.Body)
            .Contains("<a hreflang=\"en\" href=\"/about\" aria-current=\"true\">en</a>");
        _ = await Assert.That(response.Body).Contains("<a hreflang=\"de\" href=\"/de/about\">Deutsch</a>");
        _ = await Assert.That(response.Body).DoesNotContain("hreflang=\"fr\"");
        _ = await Assert
            .That(response.Body)
            .Contains("<link rel=\"alternate\" hreflang=\"en\" href=\"https://example.test/about\" />");
        _ = await Assert
            .That(response.Body)
            .Contains("<link rel=\"alternate\" hreflang=\"de\" href=\"https://example.test/de/about\" />");
        _ = await Assert
            .That(response.Body)
            .Contains("<link rel=\"alternate\" hreflang=\"x-default\" href=\"https://example.test/about\" />");
        _ = await Assert.That(response.Body).Contains("<link rel=\"canonical\" href=\"https://example.test/about\" />");
    }

    [Test]
    public async Task TranslatedPage_SwitcherAndHreflang_UseThePermalinkOfEachLanguage_AndLeaveOutDrafts(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var jobs = await host.GetAsync("/de/stellen", cancellationToken: ct);
        var team = await host.GetAsync("/team", cancellationToken: ct);

        _ = await Assert.That(jobs.Status).IsEqualTo(200);
        _ = await Assert.That(jobs.Body).Contains("<a hreflang=\"en\" href=\"/jobs\">en</a>");
        _ = await Assert
            .That(jobs.Body)
            .Contains("<a hreflang=\"de\" href=\"/de/stellen\" aria-current=\"true\">Deutsch</a>");
        // The draft translation of the team page is named nowhere: no switcher at all, no alternates.
        _ = await Assert.That(team.Body).DoesNotContain("class=\"switcher\"");
        _ = await Assert.That(team.Body).DoesNotContain("hreflang");
        _ = await Assert.That(team.Body).DoesNotContain("/de/team");
    }

    [Test]
    public async Task TranslationUnderAnotherAddress_MakesThePrefixedDefaultAddressAnswer404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        // The default page lives at /work, the German one at its derived address /de/projects: /de/work is no fallback.
        var response = await host.GetAsync("/de/work", cancellationToken: ct);
        var german = await host.GetAsync("/de/projects", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).DoesNotContain("English projects");
        _ = await Assert.That(german.Status).IsEqualTo(200);
        _ = await Assert.That(german.Body).Contains("Deutsch projekte");
    }

    [Test]
    public async Task TranslationWithPermalink_KeepsTheRedirectOfTheIndex_NotTheFallback(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var response = await host.GetAsync("/de/jobs", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo("/de/stellen");
    }

    [Test]
    public async Task NotFoundMode_AnswersMissingTranslationsWith404_AndStillServesTranslations(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct, MissingTranslationMode.NotFound);

        var missing = await host.GetAsync("/de/contact", cancellationToken: ct);
        var translated = await host.GetAsync("/de/about", cancellationToken: ct);
        var folder = await host.GetAsync("/de/impressum", cancellationToken: ct);
        var defaultPage = await host.GetAsync("/contact", cancellationToken: ct);

        _ = await Assert.That(missing.Status).IsEqualTo(404);
        _ = await Assert.That(translated.Status).IsEqualTo(200);
        _ = await Assert.That(folder.Status).IsEqualTo(200);
        _ = await Assert.That(defaultPage.Status).IsEqualTo(200);
    }

    [Test]
    public async Task DraftTranslation_LooksLikeAMissingOne_ForThePublic(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var withDraft = await LocalizedSite.StartAsync(ct);
        await using var without = await LocalizedSite.StartAsync(ct, pages: LocalizedSite.Pages(germanTeam: false));

        foreach (var path in new[] { "/de/team", "/de/team/" })
        {
            var draft = await withDraft.GetAsync(path, cancellationToken: ct);
            var missing = await without.GetAsync(path, cancellationToken: ct);

            _ = await Assert.That(draft.Status).IsEqualTo(missing.Status);
            _ = await Assert.That(draft.Body).IsEqualTo(missing.Body);
            _ = await Assert.That(Describe(draft)).IsEqualTo(Describe(missing));
            _ = await Assert.That(draft.Body).DoesNotContain("Team DE");
        }

        await using var strictDraft = await LocalizedSite.StartAsync(ct, MissingTranslationMode.NotFound);
        await using var strictMissing = await LocalizedSite.StartAsync(
            ct,
            MissingTranslationMode.NotFound,
            LocalizedSite.Pages(germanTeam: false)
        );
        var a = await strictDraft.GetAsync("/de/team", cancellationToken: ct);
        var b = await strictMissing.GetAsync("/de/team", cancellationToken: ct);
        _ = await Assert.That(a.Status).IsEqualTo(404);
        _ = await Assert.That(Describe(a)).IsEqualTo(Describe(b));
        _ = await Assert.That(a.Body).IsEqualTo(b.Body);
    }

    [Test]
    public async Task DraftTranslation_IsShownToAPermittedRequest_Only(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct, withPreview: true);

        var editor = await host.GetAsync("/de/team", headers: PreviewHost.Editor, cancellationToken: ct);
        var anonymous = await host.GetAsync("/de/team", cancellationToken: ct);

        _ = await Assert.That(editor.Status).IsEqualTo(200);
        _ = await Assert.That(editor.Body).Contains("Deutsch team");
        _ = await Assert.That(editor.Header("Cache-Control")).Contains("no-store");
        _ = await Assert.That(anonymous.Status).IsEqualTo(200);
        _ = await Assert.That(anonymous.Body).Contains("English team");
        _ = await Assert.That(anonymous.Body).DoesNotContain("Deutsch team");
    }

    [Test]
    public async Task DraftDefaultPage_IsNoFallback(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct, withPreview: true);

        var anonymous = await host.GetAsync("/de/secret", cancellationToken: ct);
        var editor = await host.GetAsync("/de/secret", headers: PreviewHost.Editor, cancellationToken: ct);

        _ = await Assert.That(anonymous.Status).IsEqualTo(404);
        _ = await Assert.That(editor.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Prefixes_MisspelledUnknownOrTheDefault_Answer404(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        foreach (var path in Prefixes)
        {
            _ = await Assert.That((await host.GetAsync(path, cancellationToken: ct)).Status).IsEqualTo(404);
        }
    }

    [Test]
    public async Task TrailingSlash_FollowsTheExistingRule_AlsoForFallbackPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var translated = await host.GetAsync("/de/about/", cancellationToken: ct);
        var fallback = await host.GetAsync("/de/contact/", cancellationToken: ct);
        var root = await host.GetAsync("/de", cancellationToken: ct);
        var folder = await host.GetAsync("/de/docs/guide", cancellationToken: ct);

        _ = await Assert.That(translated.Status).IsEqualTo(301);
        _ = await Assert.That(translated.Header("Location")).IsEqualTo("/de/about");
        _ = await Assert.That(fallback.Status).IsEqualTo(301);
        _ = await Assert.That(fallback.Header("Location")).IsEqualTo("/de/contact");
        _ = await Assert.That(root.Status).IsEqualTo(301);
        _ = await Assert.That(root.Header("Location")).IsEqualTo("/de/");
        _ = await Assert.That(folder.Status).IsEqualTo(301);
        _ = await Assert.That(folder.Header("Location")).IsEqualTo("/de/docs/guide/");
        _ = await Assert.That((await host.GetAsync("/de/", cancellationToken: ct)).Status).IsEqualTo(200);
        _ = await Assert.That((await host.GetAsync("/de/docs/guide/", cancellationToken: ct)).Status).IsEqualTo(200);
    }

    [Test]
    public async Task HostileLanguagePaths_NeverAnswer500(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);
        string[] paths =
        [
            "/de//about",
            "/de/..",
            "/de/../about",
            "/de/%2e%2e/about",
            "/de/\u0000",
            "/de/about\\x",
            "/DE/",
            "/de/ABOUT",
            "/de/" + new string('a', 3000),
            "/de/\u202Eabout",
            "/de-",
            "/-de/about",
            "/de/page/9999999999/",
            "/de/tags/page/2/",
            "/fr/tags/news/page/2/",
            "/de/posts/page/0",
        ];

        foreach (var path in paths)
        {
            var response = await host.GetAsync(path, cancellationToken: ct);
            _ = await Assert.That(response.Status).IsNotEqualTo(500);
        }
    }

    [Test]
    public async Task Overviews_ArePerLanguage_WithoutFallback(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var english = await host.GetAsync("/posts/", cancellationToken: ct);
        var german = await host.GetAsync("/de/posts/", cancellationToken: ct);
        var germanSecond = await host.GetAsync("/de/posts/page/2", cancellationToken: ct);
        var french = await host.GetAsync("/fr/posts/", cancellationToken: ct);

        _ = await Assert.That(english.Status).IsEqualTo(200);
        _ = await Assert.That(english.Body).Contains("Post 3");
        _ = await Assert.That(english.Body).DoesNotContain("Beitrag");
        _ = await Assert.That(german.Status).IsEqualTo(200);
        _ = await Assert.That(german.Body).Contains("Beitrag 3");
        _ = await Assert.That(german.Body).DoesNotContain("Post 3");
        _ = await Assert.That(german.Body).Contains("href=\"/de/posts/page/2\"");
        _ = await Assert.That(germanSecond.Status).IsEqualTo(200);
        _ = await Assert.That(germanSecond.Body).Contains("Beitrag 1");
        _ = await Assert.That(germanSecond.Body).Contains("href=\"/de/posts/\"");
        _ = await Assert.That(french.Status).IsEqualTo(404);
    }

    [Test]
    public async Task TermPages_ArePerLanguage_WithoutFallback(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var english = await host.GetAsync("/tags/news/", cancellationToken: ct);
        var germanOwn = await host.GetAsync("/de/tags/nachrichten/", cancellationToken: ct);
        var germanForeign = await host.GetAsync("/de/tags/news/", cancellationToken: ct);
        var french = await host.GetAsync("/fr/tags/news/", cancellationToken: ct);
        var germanPaged = await host.GetAsync("/de/tags/nachrichten/page/2/", cancellationToken: ct);
        var germanFirst = await host.GetAsync("/de/tags/nachrichten/page/1/", cancellationToken: ct);
        var overview = await host.GetAsync("/de/tags/", cancellationToken: ct);
        var frenchOverview = await host.GetAsync("/fr/tags/", cancellationToken: ct);

        _ = await Assert.That(english.Status).IsEqualTo(200);
        _ = await Assert.That(english.Body).Contains("Post 3");
        _ = await Assert.That(english.Body).DoesNotContain("Beitrag");
        _ = await Assert.That(germanOwn.Status).IsEqualTo(200);
        _ = await Assert.That(germanOwn.Body).Contains("Beitrag 3");
        _ = await Assert.That(germanPaged.Status).IsEqualTo(404);
        _ = await Assert.That(germanFirst.Status).IsEqualTo(301);
        _ = await Assert.That(germanFirst.Header("Location")).IsEqualTo("/de/tags/nachrichten/");
        _ = await Assert.That(germanForeign.Status).IsEqualTo(404);
        _ = await Assert.That(french.Status).IsEqualTo(404);
        _ = await Assert.That(overview.Body).Contains("custom overview of 1 terms");
        _ = await Assert.That(frenchOverview.Status).IsEqualTo(404);
    }

    [Test]
    public async Task Menus_FollowTheLanguageOfTheAddress_AndSkipEntriesThatServeNothing(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var english = await host.GetAsync("/about", cancellationToken: ct);
        var german = await host.GetAsync("/de/about", cancellationToken: ct);
        var frenchFallback = await host.GetAsync("/fr/about", cancellationToken: ct);
        var germanFallback = await host.GetAsync("/de/contact", cancellationToken: ct);
        var notFound = await host.GetAsync("/de/nothing-here", cancellationToken: ct);

        _ = await Assert.That(english.Body).Contains("<a href=\"/posts/\">All posts</a>");
        _ = await Assert.That(german.Body).Contains("<a href=\"/de/posts/\">Alle Beitr&#xE4;ge</a>");
        _ = await Assert.That(german.Body).DoesNotContain("<a href=\"/posts/\">");
        _ = await Assert.That(germanFallback.Body).Contains("<a href=\"/de/posts/\">Alle Beitr&#xE4;ge</a>");
        _ = await Assert.That(frenchFallback.Body).DoesNotContain("/posts/");
        _ = await Assert.That(notFound.Status).IsEqualTo(404);
        _ = await Assert.That(notFound.Body).Contains("<a href=\"/de/posts/\">Alle Beitr&#xE4;ge</a>");
    }

    [Test]
    public async Task PageLocalFiles_OfTheDefaultPage_AreServedUnderThePrefix_OnlyWhilePublic(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var plain = await host.GetAsync("/docs/guide/pic.png", cancellationToken: ct);
        var prefixed = await host.GetAsync("/de/docs/guide/pic.png", cancellationToken: ct);
        var page = await host.GetAsync("/de/docs/guide/", cancellationToken: ct);
        var hidden = await host.GetAsync("/de/docs/hidden/file.png", cancellationToken: ct);
        var unknown = await host.GetAsync("/de/docs/guide/none.png", cancellationToken: ct);
        var slash = await host.GetAsync("/de/docs/guide/pic.png/", cancellationToken: ct);

        _ = await Assert.That(plain.Status).IsEqualTo(200);
        _ = await Assert.That(prefixed.Status).IsEqualTo(200);
        _ = await Assert.That(prefixed.Header("Content-Type")).IsEqualTo("image/png");
        _ = await Assert.That(page.Body).Contains("src=\"pic.png\"");
        _ = await Assert.That(hidden.Status).IsEqualTo(404);
        _ = await Assert.That(unknown.Status).IsEqualTo(404);
        _ = await Assert.That(slash.Status).IsEqualTo(404);
    }

    [Test]
    public async Task PageLocalFiles_AreNotServedUnderThePrefix_InNotFoundMode(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct, MissingTranslationMode.NotFound);

        _ = await Assert
            .That((await host.GetAsync("/de/docs/guide/pic.png", cancellationToken: ct)).Status)
            .IsEqualTo(404);
        _ = await Assert
            .That((await host.GetAsync("/docs/guide/pic.png", cancellationToken: ct)).Status)
            .IsEqualTo(200);
    }

    [Test]
    public async Task PageCache_NeverServesAPageOfAnotherLanguageOrPrefix(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct);

        var plainFirst = await host.GetAsync("/contact", cancellationToken: ct);
        var germanFallback = await host.GetAsync("/de/contact", cancellationToken: ct);
        var frenchFallback = await host.GetAsync("/fr/contact", cancellationToken: ct);
        var misspelled = await host.GetAsync("/DE/contact", cancellationToken: ct);
        var encoded = await host.GetAsync("/de/%63ontact", cancellationToken: ct);
        var plainAgain = await host.GetAsync("/contact", cancellationToken: ct);
        var germanAgain = await host.GetAsync("/de/contact", cancellationToken: ct);

        _ = await Assert.That(plainFirst.Body).Contains("<a href=\"/posts/\">All posts</a>");
        _ = await Assert.That(germanFallback.Body).Contains("<a href=\"/de/posts/\">Alle Beitr&#xE4;ge</a>");
        _ = await Assert.That(frenchFallback.Body).DoesNotContain("/posts/");
        _ = await Assert.That(misspelled.Status).IsEqualTo(404);
        _ = await Assert.That(encoded.Status).IsEqualTo(404);
        _ = await Assert.That(plainAgain.Body).IsEqualTo(plainFirst.Body);
        _ = await Assert.That(germanAgain.Body).IsEqualTo(germanFallback.Body);
        _ = await Assert.That(plainAgain.Body).DoesNotContain("/de/posts/");
    }

    [Test]
    public async Task SingleLanguageSite_IgnoresLanguagesEntirely(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            [.. StandardSite.Pages(), new SeedPage("pages/about.de.md", "Über", "x")],
            cancellationToken: ct
        );

        var page = await host.GetAsync("/about", cancellationToken: ct);
        var prefixed = await host.GetAsync("/de/about", cancellationToken: ct);

        _ = await Assert.That(page.Status).IsEqualTo(200);
        _ = await Assert.That(page.Body).DoesNotContain("canonical");
        _ = await Assert.That(page.Body).DoesNotContain("hreflang");
        _ = await Assert.That(page.Body).DoesNotContain("switcher");
        _ = await Assert.That(prefixed.Status).IsEqualTo(404);
    }

    private static string Describe(RoutingResponse response) =>
        string.Join(
            "|",
            response.Status,
            response.Header("Cache-Control"),
            response.Header("Content-Type"),
            response.Header("ETag"),
            response.Header("Location")
        );
}
