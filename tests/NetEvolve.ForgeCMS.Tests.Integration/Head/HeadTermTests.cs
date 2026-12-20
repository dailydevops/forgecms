namespace NetEvolve.ForgeCMS.Tests.Integration.Head;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Abstractions.Templates;
using NetEvolve.ForgeCMS.Templates;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

/// <summary>The term kind of the head model and the author overview slot (WP-121d).</summary>
public class HeadTermTests
{
    private static Task<RoutingHost> StartAsync(CancellationToken ct, params Type[] extra) =>
        HeadSite.StartAsync(ct, services: s =>
            s.Configure<ForgeTemplateOptions>(o =>
                o.Registrations.Add(r =>
                {
                    _ = r.Use<SiteLayout, TermProbeSiteLayout>();
                    if (extra.Contains(typeof(ProbeAuthorOverview)))
                    {
                        _ = r.Use<AuthorOverview, ProbeAuthorOverview>();
                    }
                })
            )
        );

    [Test]
    [Arguments("/tags/", "Tag")]
    [Arguments("/categories/", "Category")]
    [Arguments("/tags/news/", "Tag")]
    [Arguments("/categories/general/", "Category")]
    [Arguments("/about", "none")]
    [Arguments("/authors/", "none")]
    [Arguments("/authors/jane/", "none")]
    [Arguments("/posts/", "none")]
    public async Task HeadTerm_IsFilledOnlyForTermPagesAndTermOverviews(
        string path,
        string expected,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains($"<pre id=\"term\">{expected}</pre>");
    }

    [Test]
    public async Task AuthorOverview_RendersThroughTheSlot_WithTheModel(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct, typeof(ProbeAuthorOverview));

        var response = await host.GetAsync("/authors/", cancellationToken: ct);

        _ = await Assert
            .That(response.Body)
            .Contains("<p id=\"probe\">Authors|2|Jane Doe|/authors/jane/|1</p>")
            .And.DoesNotContain("forge-author-overview");
    }
}
