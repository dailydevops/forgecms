namespace NetEvolve.ForgeCMS.Tests.Integration.Search;

using Microsoft.Extensions.DependencyInjection;
using NetEvolve.ForgeCMS.Rendering;
using NetEvolve.ForgeCMS.Tests.Integration.Localization;
using NetEvolve.ForgeCMS.Tests.Integration.Routing;

public class SearchFormTests
{
    [Test]
    [Arguments("/about")]
    [Arguments("/posts/post-1")]
    [Arguments("/posts/")]
    [Arguments("/no-such-page")]
    public async Task Form_IsOnNormalPagesAndOnTheNotFoundPage_Empty(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("<form class=\"search-form\" action=\"/search\">");
        _ = await Assert.That(response.Body).Contains("<input name=\"q\" value=\"\" />");
    }

    [Test]
    public async Task Form_OnTheSearchPage_IsPrefilledWithTheNormalizedQuery(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var response = await host.GetAsync("/search", "q=Hello,+World", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("<input name=\"q\" value=\"HELLO WORLD\" />");
    }

    [Test]
    public async Task NoForm_WhenTheSearchIsOff(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct, o => o.Search.Enabled = false);

        var page = await host.GetAsync("/about", cancellationToken: ct);
        var notFound = await host.GetAsync("/no-such-page", cancellationToken: ct);

        _ = await Assert.That(page.Body).DoesNotContain("search-form");
        _ = await Assert.That(notFound.Body).DoesNotContain("search-form");
    }

    [Test]
    public async Task NoForm_AndNoSearchPage_WithoutASearchResultsComponent(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct, slots: false);

        var page = await host.GetAsync("/about", cancellationToken: ct);
        var search = await host.GetAsync("/search", "q=needle", cancellationToken: ct);

        _ = await Assert.That(page.Body).DoesNotContain("search-form");
        _ = await Assert.That(search.Status).IsEqualTo(404);
    }

    [Test]
    public async Task NoForm_InTheExport_NotOnPagesAndNotOnTheNotFoundPage(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);
        using var scope = host.Services.CreateScope();
        var renderer = scope.ServiceProvider.GetRequiredService<IPageRenderer>();
        var route = (NetEvolve.ForgeCMS.Abstractions.Routing.PageRoute)
            await host.Parts.Index.ResolveAsync("/about", ct);

        var live = System.Text.Encoding.UTF8.GetString(await renderer.RenderAsync(new ContentTarget(route, false), ct));
        var plain = System.Text.Encoding.UTF8.GetString(
            await renderer.RenderPlainAsync(new ContentTarget(route, false), ct)
        );
        var plainNotFound = System.Text.Encoding.UTF8.GetString(
            await renderer.RenderPlainAsync(new NotFoundTarget("/x"), ct)
        );

        _ = await Assert.That(live).Contains("search-form");
        _ = await Assert.That(plain).DoesNotContain("search-form");
        _ = await Assert.That(plainNotFound).DoesNotContain("search-form");
    }

    [Test]
    public async Task Multilingual_TheFormEverywherePostsToTheDefaultLanguageAddress_AndThePrefixedAddressIs404(
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(
            ct,
            pages: LocalizedSite.Pages(),
            languages: LocalizedSite.Languages
        );

        var german = await host.GetAsync("/de/about", cancellationToken: ct);
        var prefixed = await host.GetAsync("/de/search", "q=needle", cancellationToken: ct);
        var prefixedForm = await host.GetAsync("/de/search", cancellationToken: ct);
        var plain = await host.GetAsync("/search", "q=needle", cancellationToken: ct);
        var form = await host.GetAsync("/search", cancellationToken: ct);

        _ = await Assert.That(german.Body).Contains("<form class=\"search-form\" action=\"/search\">");
        _ = await Assert.That(prefixed.Status).IsEqualTo(404);
        _ = await Assert.That(prefixedForm.Status).IsEqualTo(404);
        _ = await Assert.That(prefixed.Body).Contains("action=\"/search\"");
        _ = await Assert.That(plain.Status).IsEqualTo(200);
        _ = await Assert.That(form.Status).IsEqualTo(200);
    }

    [Test]
    public async Task ACachedPage_ShowsTheFormFromTheFirstRequest(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await SearchHost.StartAsync(ct);

        var first = await host.GetAsync("/about", cancellationToken: ct);
        var second = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(second.Body).IsEqualTo(first.Body);
        _ = await Assert.That(second.Body).Contains("search-form");
    }
}
