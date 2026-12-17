namespace NetEvolve.ForgeCMS.Tests.Integration.Routing;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Logging;
using NetEvolve.ForgeCMS.Abstractions.Assets;
using NetEvolve.ForgeCMS.Abstractions.Routing;

public class RequestSecurityTests
{
    private static Task<RoutingHost> StartAsync(
        Action<ForgeCmsOptions>? options = null,
        Action<WebApplication>? endpoints = null,
        CancellationToken ct = default
    ) =>
        RoutingHost.StartAsync(
            StandardSite.Collections(),
            StandardSite.Pages(),
            options,
            endpoints: endpoints,
            cancellationToken: ct
        );

    private static async Task AssertUntouchedAsync(RoutingHost host)
    {
        _ = await Assert.That(host.Parts.CountingIndex.Calls).IsEqualTo(0);
        _ = await Assert.That(host.Parts.CountingStore.Reads).IsEqualTo(0);
        _ = await Assert.That(host.Parts.Counter.Renders).IsEqualTo(0);
    }

    [Test]
    [Arguments("POST")]
    [Arguments("PUT")]
    [Arguments("DELETE")]
    [Arguments("PATCH")]
    [Arguments("OPTIONS")]
    [Arguments("TRACE")]
    public async Task Method_NotGetOrHead_Answers405WithAllowAndRendersNothing(string method, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(method);
        await using var host = await StartAsync(ct: ct);

        var known = await host.SendAsync(method, "/about", cancellationToken: ct);
        var unknown = await host.SendAsync(method, "/nothing", cancellationToken: ct);

        foreach (var response in new[] { known, unknown })
        {
            _ = await Assert.That(response.Status).IsEqualTo(405);
            _ = await Assert.That(response.Header("Allow")).IsEqualTo("GET, HEAD");
            _ = await Assert.That(response.Body).IsEmpty();
        }

        await AssertUntouchedAsync(host);
    }

    [Test]
    public async Task Head_AnswersTheHeadersOfGetWithoutBody(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var get = await host.GetAsync("/about", cancellationToken: ct);
        var head = await host.SendAsync("HEAD", "/about", cancellationToken: ct);
        var missing = await host.SendAsync("HEAD", "/nothing", cancellationToken: ct);

        _ = await Assert.That(head.Status).IsEqualTo(200);
        _ = await Assert.That(head.Body).IsEmpty();
        _ = await Assert.That(head.Header("ETag")).IsEqualTo(get.Header("ETag"));
        _ = await Assert.That(head.Header("Content-Length")).IsEqualTo(get.Header("Content-Length"));
        _ = await Assert.That(missing.Status).IsEqualTo(404);
        _ = await Assert.That(missing.Body).IsEmpty();
    }

    [Test]
    public async Task Fallback_LosesAgainstEveryOtherEndpoint(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(
            endpoints: app =>
            {
                _ = app.MapGet("/about", () => "host endpoint");
                _ = app.MapPost("/hook", () => "hook");
            },
            ct: ct
        );

        var own = await host.GetAsync("/about", cancellationToken: ct);
        var hook = await host.SendAsync("POST", "/hook", cancellationToken: ct);
        var other = await host.GetAsync("/about/team", cancellationToken: ct);

        _ = await Assert.That(own.Body).IsEqualTo("host endpoint");
        _ = await Assert.That(hook.Body).IsEqualTo("hook");
        _ = await Assert.That(other.Status).IsEqualTo(404);
        _ = await Assert.That(other.Body).Contains("<h1>Not found</h1>");
    }

    [Test]
    [Arguments("/a\u0001b")]
    [Arguments("/a\tb")]
    [Arguments("/a\nb")]
    [Arguments("/a\u007fb")]
    [Arguments("/a\\b")]
    [Arguments("/\\evil.example")]
    [Arguments("//evil.example")]
    [Arguments("//evil.example/")]
    [Arguments("///")]
    public async Task Path_Invalid_Answers404WithoutIndexOrCacheAccess(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Location")).IsEmpty();
        _ = await Assert.That(response.Body).IsEmpty();
        await AssertUntouchedAsync(host);
    }

    [Test]
    public async Task Path_LongerThan2048_Answers404WithoutIndexAccessAndTheLimitStillWorks(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var tooLong = await host.GetAsync("/" + new string('a', 2048), cancellationToken: ct);
        var untouched = host.Parts.CountingIndex.Calls;
        var atLimit = await host.GetAsync("/" + new string('a', 2047), cancellationToken: ct);

        _ = await Assert.That(tooLong.Status).IsEqualTo(404);
        _ = await Assert.That(tooLong.Body).IsEmpty();
        _ = await Assert.That(untouched).IsEqualTo(0);
        _ = await Assert.That(atLimit.Status).IsEqualTo(404);
        _ = await Assert.That(atLimit.Body).Contains("<h1>Not found</h1>");
    }

    [Test]
    [Arguments("/media")]
    [Arguments("/media/logo.png")]
    [Arguments("/MEDIA/logo.png")]
    [Arguments("/_framework/blazor.web.js")]
    [Arguments("/_content/Some.Package/app.css")]
    [Arguments("/_blazor/negotiate")]
    [Arguments("/api")]
    [Arguments("/Api/orders/1")]
    [Arguments("/api/v1/orders")]
    public async Task Path_Reserved_IsNeverRendered(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(o => o.ReservedPrefixes.Add("/api"), ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Body).IsEmpty();
        await AssertUntouchedAsync(host);
    }

    [Test]
    public async Task Path_BesideAReservedPrefix_IsNotReserved(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(o => o.ReservedPrefixes.Add("/api"), ct: ct);

        var response = await host.GetAsync("/apix", cancellationToken: ct);
        var media = await host.GetAsync("/mediathek", cancellationToken: ct);

        _ = await Assert.That(response.Body).Contains("<h1>Not found</h1>");
        _ = await Assert.That(media.Body).Contains("<h1>Not found</h1>");
    }

    [Test]
    [Arguments("")]
    [Arguments("/")]
    [Arguments("api")]
    [Arguments("/api/")]
    [Arguments("//api")]
    public async Task ReservedPrefixes_InvalidEntry_IsIgnoredWithAWarning(string entry, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(entry);
        await using var host = await StartAsync(o => o.ReservedPrefixes.Add(entry), ct: ct);

        var response = await host.GetAsync("/about", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(200);
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("reserved prefix", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    [Arguments("/About")]
    [Arguments("/ABOUT")]
    [Arguments("/Posts/post-1")]
    public async Task Path_IsCaseSensitive(string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    [Test]
    [Arguments("/about/", "", "/about")]
    [Arguments("/about//", "", "/about")]
    [Arguments("/posts", "", "/posts/")]
    [Arguments("/about/", "?a=b%20c&d=%26&e", "/about?a=b%20c&d=%26&e=")]
    [Arguments("/posts/page/2/", "?x=1", "/posts/page/2?x=1")]
    public async Task TrailingSlash_RedirectsToTheSameSitePathKeepingTheQuery(
        string path,
        string query,
        string location,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(path, query, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo(location);
        _ = await Assert.That(response.Body).IsEmpty();
    }

    [Test]
    public async Task TrailingSlash_QueryWithMarkup_IsReEncodedInTheLocation(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(
            "/about/",
            "?next=//evil.example&x=%0d%0aSet-Cookie:%20a=b&y=<b>",
            cancellationToken: ct
        );

        var location = response.Header("Location");
        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(location).StartsWith("/about?");
        _ = await Assert.That(location).DoesNotContain("\r").And.DoesNotContain("\n").And.DoesNotContain("<");
        _ = await Assert.That(location).Contains("%0D%0A");
    }

    [Test]
    [Arguments("/nothing/")]
    [Arguments("/secret/")]
    public async Task TrailingSlash_WhereNothingIsServed_Answers404InsteadOfRedirecting(
        string path,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(path);
        await using var host = await StartAsync(ct: ct);

        var response = await host.GetAsync(path, cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Location")).IsEmpty();
    }

    [Test]
    public async Task Redirect_FromTheIndex_Answers301ToTheValidatedTargetKeepingTheQuery(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        host.Parts.CountingIndex.Override("/old", new RouteRedirect("/new/place", false));

        var response = await host.GetAsync("/old", "?a=1", cancellationToken: ct);
        var slash = await host.GetAsync("/old/", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo("/new/place?a=1");
        _ = await Assert.That(slash.Header("Location")).IsEqualTo("/new/place");
    }

    [Test]
    [Arguments("//evil.example")]
    [Arguments("/\\evil.example")]
    [Arguments("https://evil.example/")]
    [Arguments("evil")]
    [Arguments("")]
    [Arguments("/media/x.png")]
    [Arguments("/_framework/x")]
    [Arguments("/api/v1")]
    [Arguments("/old")]
    [Arguments("/new//")]
    [Arguments("/a\u0001b")]
    public async Task Redirect_TargetNotValidOnTheSite_Answers404AndWarns(string target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(target);
        await using var host = await StartAsync(o => o.ReservedPrefixes.Add("/api"), ct: ct);
        host.Parts.CountingIndex.Override("/old", new RouteRedirect(target, false));

        var response = await host.GetAsync("/old", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
        _ = await Assert.That(response.Header("Location")).IsEmpty();
        _ = await Assert
            .That(
                host.Parts.Logs.Entries.Count(e =>
                    e.Level == LogLevel.Warning
                    && e.Message.Contains("not a valid site address", StringComparison.Ordinal)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    public async Task Redirect_TargetOfAFolder_KeepsItsOneTrailingSlash(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        host.Parts.CountingIndex.Override("/old", new RouteRedirect("/new/", false));
        host.Parts.CountingIndex.Override("/old/", new RouteRedirect("/new/", false));

        var plain = await host.GetAsync("/old", "?a=1", cancellationToken: ct);
        var slash = await host.GetAsync("/old/", cancellationToken: ct);

        _ = await Assert.That(plain.Status).IsEqualTo(301);
        _ = await Assert.That(plain.Header("Location")).IsEqualTo("/new/?a=1");
        _ = await Assert.That(slash.Header("Location")).IsEqualTo("/new/");
    }

    [Test]
    public async Task Redirect_TargetOfTheRoot_IsAccepted(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        host.Parts.CountingIndex.Override("/old", new RouteRedirect("/", false));

        var response = await host.GetAsync("/old", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(301);
        _ = await Assert.That(response.Header("Location")).IsEqualTo("/");
    }

    [Test]
    public async Task Redirect_TargetWithSpecialCharacters_IsPercentEncoded(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        host.Parts.CountingIndex.Override("/old", new RouteRedirect("/caf\u00e9 menu/a?b#c", false));

        var response = await host.GetAsync("/old", cancellationToken: ct);

        _ = await Assert.That(response.Header("Location")).IsEqualTo("/caf%C3%A9%20menu/a%3Fb%23c");
    }

    [Test]
    public async Task Draft_PageAssetAndRedirect_AnswerTheSame404AsAnUnknownAddress(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        host.Parts.CountingIndex.Override(
            "/secret/file.png",
            new PageAssetRoute(new AssetPath("pages/secret/file.png"), true)
        );
        host.Parts.CountingIndex.Override("/old-secret", new RouteRedirect("/hidden-permalink", true));
        var unknown = await Probe(host, "/zzzzzzzzzz1", ct);

        var page = await Probe(host, "/secret", ct);
        var asset = await Probe(host, "/secret/file.png", ct);
        var redirect = await Probe(host, "/old-secret", ct);

        foreach (var draft in new[] { page, asset, redirect })
        {
            _ = await Assert.That(draft.Response.Status).IsEqualTo(404);
            _ = await Assert.That(draft.Headers).IsEqualTo(unknown.Headers);
            _ = await Assert
                .That(draft.Response.Body.Replace(draft.Path, "{path}", StringComparison.Ordinal))
                .IsEqualTo(unknown.Response.Body.Replace(unknown.Path, "{path}", StringComparison.Ordinal));
            _ = await Assert.That(draft.Response.Header("Location")).IsEmpty();
            _ = await Assert.That(draft.IndexCalls).IsEqualTo(unknown.IndexCalls);
            _ = await Assert.That(draft.StoreReads).IsEqualTo(unknown.StoreReads);
        }

        _ = await Assert.That(redirect.Response.Body).DoesNotContain("hidden-permalink");
        _ = await Assert.That(page.Response.Body).DoesNotContain("hidden");
    }

    [Test]
    public async Task Asset_Published_IsNotServedByThePageEndpoint(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var host = await StartAsync(ct: ct);
        host.Parts.CountingIndex.Override(
            "/about/team.png",
            new PageAssetRoute(new AssetPath("pages/about/team.png"), false)
        );

        var response = await host.GetAsync("/about/team.png", cancellationToken: ct);

        _ = await Assert.That(response.Status).IsEqualTo(404);
    }

    private static async Task<(
        string Path,
        RoutingResponse Response,
        string Headers,
        int IndexCalls,
        int StoreReads
    )> Probe(RoutingHost host, string path, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var index = host.Parts.CountingIndex.Calls;
        var store = host.Parts.CountingStore.Reads;
        var response = await host.GetAsync(path, cancellationToken: ct);
        var headers = string.Join(
            '|',
            response
                .Headers.Where(h => h.Key != "Content-Length")
                .OrderBy(h => h.Key, StringComparer.Ordinal)
                .Select(h => $"{h.Key}={h.Value}")
        );
        return (
            path,
            response,
            headers,
            host.Parts.CountingIndex.Calls - index,
            host.Parts.CountingStore.Reads - store
        );
    }
}
