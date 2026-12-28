namespace NetEvolve.ForgeCMS.Tests.Integration.Comments;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Preview;
using NetEvolve.ForgeCMS.Tests.Integration.ReadingAids;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;
using NetEvolve.ForgeCMS.Theme.Standard;

public class CommentsTests
{
    private const string Base = "https://example.test";

    private static void Recording(IServiceCollection s)
    {
        _ = s.AddSingleton<ModelSink>();
        _ = s.Configure<ForgeTemplateOptions>(o => o.Registrations.Add(r => r.Use<PostLayout, CommentsPostLayout>()));
    }

    private static SeedPage[] Pages() =>
        [
            ReadingAidsHost.Post("one", "One", 1, "Text."),
            ReadingAidsHost.Post("wip", "Work in progress", 2, "x", ("draft", true)),
            new SeedPage("pages/about.md", "About", "About text."),
        ];

    private static Task<RoutingHost> Start(CancellationToken ct, bool preview = false) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            Pages(),
            null,
            s =>
            {
                Recording(s);
                if (preview)
                {
                    _ = s.AddSingleton<NetEvolve.ForgeCMS.Abstractions.Preview.IPreviewAuthorizer>(
                        new TestPreviewAuthorizer()
                    );
                }
            },
            cancellationToken: ct
        );

    [Test]
    public async Task PublishedPost_GetsTheAbsoluteCanonicalAddress_Title_AndSiteLanguage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await Start(ct);

        _ = await host.GetAsync("/posts/one", cancellationToken: ct);

        var comments = host.Sink().Post("One").Comments;
        _ = await Assert.That(comments).IsNotNull();
        _ = await Assert.That(comments!.PageUrl.AbsoluteUri).IsEqualTo($"{Base}/posts/one");
        _ = await Assert.That(comments.Title).IsEqualTo("One");
        _ = await Assert.That(comments.Language).IsEqualTo("en-US");
    }

    [Test]
    public async Task Preview_HasNoComments(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await Start(ct, preview: true);

        var response = await host.GetAsync(
            "/posts/wip",
            headers: h => h[TestPreviewAuthorizer.Header] = "1",
            cancellationToken: ct
        );

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert.That(host.Sink().Post("Work in progress").Comments).IsNull();
    }

    [Test]
    public async Task MultilingualSite_UsesTheServedAddressAndLanguage_AlsoForAFallbackPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await LocalizedSite.StartAsync(ct, services: Recording);

        _ = await host.GetAsync("/posts/post-1", cancellationToken: ct);
        _ = await host.GetAsync("/de/posts/beitrag-1", cancellationToken: ct);
        _ = await host.GetAsync("/de/posts/post-2", cancellationToken: ct);

        var english = host.Sink().Post("Post 1").Comments!;
        _ = await Assert.That(english.PageUrl.AbsoluteUri).IsEqualTo($"{Base}/posts/post-1");
        _ = await Assert.That(english.Language).IsEqualTo("en");
        var german = host.Sink().Post("Beitrag 1").Comments!;
        _ = await Assert.That(german.PageUrl.AbsoluteUri).IsEqualTo($"{Base}/de/posts/beitrag-1");
        _ = await Assert.That(german.Language).IsEqualTo("de");
        var fallback = host.Sink().Post("Post 2").Comments!;
        _ = await Assert.That(fallback.PageUrl.AbsoluteUri).IsEqualTo($"{Base}/de/posts/post-2");
        _ = await Assert.That(fallback.Language).IsEqualTo("en");
    }

    [Test]
    public async Task DefaultTheme_RendersTheRegisteredComponent_ForPosts_NotForPages(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await RoutingHost.StartAsync(
            StandardSite.Collections(),
            Pages(),
            null,
            s =>
                _ = s.Configure<ForgeTemplateOptions>(o =>
                {
                    o.Registrations.Add(new DefaultTheme().Configure);
                    o.Registrations.Add(r =>
                        r.Use<NetEvolve.ForgeCMS.Abstractions.Templates.Comments, CommentsMarker>()
                    );
                }),
            cancellationToken: ct
        );

        var post = await host.GetAsync("/posts/one", cancellationToken: ct);
        var page = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(post.Status).IsEqualTo(200);
        _ = await Assert.That(post.Body).Contains($"One|{Base}/posts/one|en-US</aside>");
        _ = await Assert
            .That(post.Body.IndexOf("test-comments", StringComparison.Ordinal))
            .IsLessThan(post.Body.IndexOf("</article>", StringComparison.Ordinal));
        _ = await Assert.That(page.Status).IsEqualTo(200);
        _ = await Assert.That(page.Body).DoesNotContain("test-comments");
    }
}
